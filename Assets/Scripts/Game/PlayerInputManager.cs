using GameFramework;
using GameFramework.Runner;
using LOP.Event.LOPRunner.Update;

namespace LOP
{
    public class PlayerInputManager : ITickSystem, LOP.UI.IBowInput
    {
        private const int RedundancyWindow = 3;  // 패킷당 최근 N틱 입력(현재 포함) — sliding-window redundancy

        private long sequenceNumber;
        private float heldHorizontal;   // 연속 이동 — 입력 소스가 매 프레임 갱신(뗄 때 0), 틱마다 샘플
        private float heldVertical;
        private bool pendingJump;        // 이산 액션 — 소비 후 리셋
        private bool pendingDash;        // 이산 액션 — 소비 후 리셋
        private int pendingAbilityId;
        private float heldPosture;   // 연속 — 슬라이더가 매 프레임 갱신(떼면 0=낙하), 틱마다 샘플
        private bool heldGlide;      // 연속 — 슬라이더가 문턱을 넘고 있는 동안 참
        private bool heldPosing;     // 연속 — 자세 슬라이더를 잡고 있는 동안 참
        private float heldAimYaw;     // 연속 — 카메라가 매 프레임 갱신, 틱마다 샘플
        private float heldAimPitch;
        private bool heldDrawing;     // 연속 — 손가락을 대고 있는 동안 참
        private float heldDrawRatio;  // 연속 — 얼마나 끌었나(0~1)
        private long heldViewTick;  // 지금 화면이 보는 틱 — 서버 래그 보상 근거
        private bool pendingRelease;  // 이산 — 소비 후 리셋
        private bool pendingFire;     // 이산 — 소비 후 리셋
        private bool pendingGrab;     // 이산 — 소비 후 리셋(카드 잡기)
        private bool pendingSuper;    // 이산 — 소비 후 리셋(넉백 필살기)
        private long lastTaggedTick = long.MinValue;   // 마지막으로 명령을 단 틱
        private IRunner runner;
        private IPlayerContext playerContext;
        private AbilityActivator abilityActivator;
        private GameFramework.World.EntityRegistry entityRegistry;
        private InputBufferSystem inputBufferSystem;
        private GameFramework.Netcode.SequenceBuffer<InputCommand> inputHistory;

        public PlayerInputManager(IRunner runner, IPlayerContext playerContext, AbilityActivator abilityActivator,
            GameFramework.World.EntityRegistry entityRegistry, InputBufferSystem inputBufferSystem,
            GameFramework.Netcode.SequenceBuffer<InputCommand> inputHistory)
        {
            this.runner = runner;
            this.playerContext = playerContext;
            this.abilityActivator = abilityActivator;
            this.entityRegistry = entityRegistry;
            this.inputBufferSystem = inputBufferSystem;
            this.inputHistory = inputHistory;

            this.runner.RegisterSystem<ProcessInput>(this);
        }

        public long GenerateSequenceNumber()
        {
            return sequenceNumber++;
        }

        public void SetSequenceNumber(long sequenceNumber)
        {
            this.sequenceNumber = sequenceNumber;
        }

        /// <summary>
        /// 다음 입력 명령이 달고 갈 틱. 화면이 "지금 누르면 판정될 틱"의 상태를 그릴 때 쓴다(카드 러시의 카드 색) —
        /// 보간 틱으로 그리면 경계에서 본 색과 판정 색이 한 틱 어긋난다.
        /// 러너는 틱을 돌린 뒤 tick을 하나 올리므로 틱 사이엔 러너의 tick이 곧 다음 틱이다. 이번 틱 명령을 이미 단 뒤
        /// (러너가 아직 안 올린 틱 안)에 물으면 그 다음 틱을 준다.
        /// </summary>
        public long NextInputTick
        {
            get
            {
                long runnerTick = runner.tickUpdater?.tick ?? 0;
                return runnerTick == lastTaggedTick ? runnerTick + 1 : runnerTick;
            }
        }

        public void Tick(long tick, float deltaTime)
        {
            if (playerContext.entityId == null)
            {
                return;
            }

            var worldEntity = entityRegistry.Get(playerContext.entityId);
            var buffer = worldEntity.Get<InputBuffer>();
            if (buffer == null)
            {
                return;   // 입력 비조종(판치기 등) — 버퍼 없음
            }

            // 무입력도 값이 0인 입력이지 입력의 부재가 아니다 — 틱마다 프레임을 하나씩 보낸다(표준
            // command-frame). 안 보내면 서버가 보는 "빈칸"이 *안 눌렀다*와 *유실됐다* 두 뜻이 되고,
            // 그러면 유실을 제동으로 오해한다. 빈칸을 없애야 그게 곧 유실 신호가 된다.
            var command = new InputCommand
            {
                Horizontal = heldHorizontal,
                Vertical = heldVertical,
                Jump = pendingJump,
                AbilityId = pendingAbilityId,
                Posture = heldPosture,
                Glide = heldGlide,
                Posing = heldPosing,
                Dash = pendingDash,
                AimYaw = heldAimYaw,
                AimPitch = heldAimPitch,
                Drawing = heldDrawing,
                DrawRatio = heldDrawRatio,
                ViewTick = heldViewTick,
                Release = pendingRelease,
                Fire = pendingFire,
                Grab = pendingGrab,
                Super = pendingSuper,
            };

            // 대시 등 조작 불가 상태에선 이동 입력을 무시한다(전송·예측 모두 0 → 보정 간섭 방지).
            if (AbilitySystem.HasActiveMotionEffect(worldEntity))
            {
                command.Horizontal = 0f;
                command.Vertical = 0f;
            }
            command.SequenceNumber = GenerateSequenceNumber();

            // 스트림에 저장(redundancy 윈도우) + 이번 틱 예측 확정(world.Tick의 MovementSystem이 읽음).
            inputBufferSystem.Enqueue(buffer, tick, command);
            inputBufferSystem.SetCurrent(buffer, command);
            inputBufferSystem.TrimToWindow(buffer, RedundancyWindow);

            //  기록을 보내기 앞에 둔다 — 보낼 때 이력 비트(이번 틱 포함)를 이 기록에서 만든다. 같은 틱 안이라 재생에는 영향이 없다.
            inputHistory.Record(tick, command);
            SendToServer(buffer, tick);
            lastTaggedTick = tick;

            // 이산 액션만 소비 — held 이동은 다음 틱까지 유지(연속).
            pendingJump = false;
            pendingDash = false;
            pendingAbilityId = 0;
            pendingRelease = false;
            pendingFire = false;
            pendingGrab = false;
            pendingSuper = false;
        }

        // 와이어(proto) 변환은 여기(송신 어댑터)부터 — 도메인은 InputCommand만 다룬다.
        //
        // 이번 틱 커맨드는 아래 RecentInputs 윈도우에 이미 들어 있다(항상 그 첫/마지막 원소).
        // proto의 input_command·entity_transform 필드는 서버가 읽지 않으므로 채우지 않는다 —
        // entity_transform은 클라가 보고한 위치라 애초에 서버가 쓰면 안 되는 값이다(치팅).
        // 필드 정의 자체를 지우는 건 proto 정리 슬라이스에서.
        private void SendToServer(InputBuffer buffer, long tick)
        {
            InputCommandToS inputCommandToS = new InputCommandToS();
            inputCommandToS.Tick = tick;

            // sliding-window redundancy: 스트림의 최근 N틱을 함께 실어 패킷 유실에 대비.
            foreach (var pair in buffer.Commands)
            {
                inputCommandToS.RecentInputs.Add(new InputCommandEntry
                {
                    Tick = pair.Key,
                    InputCommand = ToProto(pair.Value),
                });
            }

            // 날갯짓·대시는 한 번만 실리는 입력이라 위 3틱 겹쳐 보내기로는 유실이 길면 사라진다 — 최근 32틱을 비트로 더 싣는다.
            inputCommandToS.JumpHistory = OneShotHistory.Bits(inputHistory, tick, c => c.Jump);
            inputCommandToS.DashHistory = OneShotHistory.Bits(inputHistory, tick, c => c.Dash);

            if (buffer.LateFireWindow > 0)
            {
                inputCommandToS.LateFire = true;
                for (long t = tick - LateOneShotSystem.HistoryTicks + 1; t <= tick; t++)
                {
                    if (inputHistory.TryGet(t, out var past) && past != null && past.Fire)
                    {
                        inputCommandToS.RecentFires.Add(new FirePress { Tick = t, AimYaw = past.AimYaw });
                    }
                }
            }

            // unreliable — 시간민감 입력. 유실은 redundancy로 복구, head-of-line blocking 회피.
            playerContext.session.Send(inputCommandToS, reliable: false);
        }

        private static global::InputCommand ToProto(InputCommand command)
        {
            return new global::InputCommand
            {
                SequenceNumber = command.SequenceNumber,
                Horizontal = command.Horizontal,
                Vertical = command.Vertical,
                Jump = command.Jump,
                AbilityId = command.AbilityId,
                Posture = command.Posture,
                Glide = command.Glide,
                Posing = command.Posing,
                Dash = command.Dash,
                AimYaw = command.AimYaw,
                AimPitch = command.AimPitch,
                Drawing = command.Drawing,
                Release = command.Release,
                Fire = command.Fire,
                Grab = command.Grab,
                Super = command.Super,
                DrawRatio = command.DrawRatio,
                ViewTick = command.ViewTick,
            };
        }

        /// <summary>held 이동 갱신 — 입력 소스가 매 프레임 호출(뗄 때 0). 틱마다 샘플된다.</summary>
        public void SetMovement(float horizontal, float vertical)
        {
            heldHorizontal = horizontal;
            heldVertical = vertical;
        }

        public void SetJump(bool jump)
        {
            pendingJump = jump;
        }

        /// <summary>대시. 게이지가 가득 찼는지는 시뮬이 판정하므로 여기서 막지 않는다.</summary>
        public void SetDash(bool dash)
        {
            pendingDash = dash;
        }

        /// <summary>자세 축(0=낙하, 1=다이브). 슬라이더가 매 프레임 갱신한다.</summary>
        public void SetPosture(float axis)
        {
            heldPosture = axis < 0f ? 0f : (axis > 1f ? 1f : axis);
        }

        /// <summary>패러세일을 펴고 있나. 슬라이더가 문턱을 넘고 있는 동안 참.</summary>
        public void SetPosing(bool posing)
        {
            heldPosing = posing;
        }

        public void SetGlide(bool glide)
        {
            heldGlide = glide;
        }

        /// <summary>조준 각도 — 카메라가 보는 방향을 매 프레임 넣는다. 틱마다 샘플된다.</summary>
        public void SetAim(float yaw, float pitch)
        {
            heldAimYaw = yaw;
            heldAimPitch = pitch;
        }

        /// <summary>활을 당기고 있나. 손가락을 대고 있는 동안 참.</summary>
        public void SetDrawing(bool drawing)
        {
            heldDrawing = drawing;
            if (drawing == false)
            {
                heldDrawRatio = 0f;
            }
        }

        /// <summary>얼마나 당겼나(0~1). 끈 거리를 화면 크기로 정규화한 값이라 기기가 달라도 같다.</summary>
        public void SetDrawRatio(float ratio)
        {
            heldDrawRatio = UnityEngine.Mathf.Clamp01(ratio);
        }

        /// <summary>지금 화면이 보는 틱. 매 프레임 갱신하면 틱마다 샘플돼 입력에 실린다.</summary>
        public void SetViewTick(long tick)
        {
            heldViewTick = tick;
        }

        /// <summary>손을 뗀 순간 한 번 부른다. 다음 틱 커맨드에 실려 나간다.</summary>
        public void SetRelease()
        {
            pendingRelease = true;
        }

        /// <summary>쏜 순간 한 번 부른다. 방향(yaw, 도)을 조준 각도에 실어 다음 틱 커맨드로 보낸다.</summary>
        public void SetFire(float yaw)
        {
            pendingFire = true;
            heldAimYaw = yaw;
        }

        /// <summary>카드를 잡은 순간 한 번 부른다(카드 러시). 다음 틱 커맨드에 한 번만 실린다 — 맞았나는 시뮬이 판정한다.</summary>
        public void SetGrab()
        {
            pendingGrab = true;
        }

        /// <summary>필살기를 누른 순간 한 번 부른다. 다음 틱 커맨드에 한 번만 실린다 — 게이지가 찼는지는 시뮬이 판정한다.</summary>
        public void SetSuper()
        {
            pendingSuper = true;
        }

        /// <summary>슬롯으로 어빌리티 입력을 예약한다. 슬롯을 내 부여 기록으로 풀어 id를 와이어에 싣는다
        /// (서버도 같은 로드아웃을 부여했으므로 같은 id로 해소된다 — 예측 정합).</summary>
        public void SetAbilitySlot(int slot)
        {
            if (abilityActivator.TryGetAbilityIdBySlot(playerContext.entityId, slot, out int abilityId))
            {
                pendingAbilityId = abilityId;
            }
        }
    }
}
