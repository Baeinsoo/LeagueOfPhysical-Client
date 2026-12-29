using System.Collections.Generic;
using UnityEngine;

namespace LOP.UI
{
    /// <summary>Knockback 조작 — 이동 스틱과 발사 버튼. 스틱·화면 방향은 카메라 기준 월드 방향으로 돌려 입력 매니저로 넘긴다.</summary>
    public class KnockbackPadViewModel : System.IDisposable
    {
        public enum TapOrDrag { Tap, Drag }

        /// <summary>
        /// 끌기로 치는 최소 거리(버튼 반경 대비 0~1). 이보다 안쪽에서 떼면 취소(끈 적이 있을 때) 또는 톡이다.
        /// 브롤스타즈를 폰에서 재 보니 화면 높이의 약 4.8%(1080 기준 52px) — 반경 147에서 0.35.
        /// </summary>
        public const float DragThreshold = 0.35f;
        /// <summary>
        /// 자동 조준이 "사거리 안"으로 치는 거리: 이번에 쏠 탄이 그 대상에 닿는, 대상 가운데까지의 거리.
        /// 탄은 몸 앞 <see cref="KnockbackFireSystem.MuzzleOffset"/>에서 출발해 사거리만큼 가고, 거기에 직접 맞음(대상 반지름 + 탄 반지름)과
        /// 사거리 끝 터짐(<paramref name="blastReach"/>, 폭탄만 — 보통 탄은 0) 중 먼 쪽을 더한다.
        /// 서버 판정(<c>KnockbackHits</c>, 폭탄 터짐)과 같은 거리라야 쏘는 종류와 상관없이 닿는 대상만 고른다.
        /// </summary>
        public static float AutoAimReach(float shotRange, float targetRadius, float shotRadius, float blastReach = 0f)
            => KnockbackFireSystem.MuzzleOffset + shotRange + Mathf.Max(targetRadius + shotRadius, blastReach);

        private readonly PlayerInputManager input;
        private readonly CameraController cameraController;
        private readonly ActorRegistry actors;
        private readonly IPlayerContext playerContext;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly KnockbackClientState state;
        private readonly KnockbackConfig config;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly KnockbackAimState aimState;
        private readonly IHaptics haptics;
        private readonly KnockbackWorld world;
        // 직전 프레임에 "지금 놓으면"의 결과. 취소 구간에 막 들어간 순간을 알아내려고 든다.
        private ReleaseOutcome previousOutcome = ReleaseOutcome.Nothing;
        // 겨눌 것이 없을 때 쏘는 쪽. 몸의 회전은 맞아 날아간 쪽도 따라가서, 내가 마지막으로 민 이동 방향을 따로 기억한다.
        private float? lastMoveYaw;

        private readonly List<Vector2> bodyScratch = new List<Vector2>();
        private readonly List<int> teamScratch = new List<int>();
        private readonly List<Vector2> capsuleScratch = new List<Vector2>();
        private readonly List<(int id, Vector2 pos)> aliveCapsuleScratch = new List<(int, Vector2)>();

        private readonly IKnockbackSound sound;

        public KnockbackPadViewModel(PlayerInputManager input, CameraController cameraController,
                                     ActorRegistry actors, IPlayerContext playerContext,
                                     GameFramework.World.EntityRegistry entityRegistry,
                                     KnockbackClientState state, KnockbackConfig config,
                                     GameFramework.Runner.IRunner runner, KnockbackAimState aimState, IHaptics haptics,
                                     KnockbackWorld world, IKnockbackSound sound)
        {
            this.sound = sound;
            this.world = world;
            this.haptics = haptics;
            this.aimState = aimState;
            this.input = input;
            this.cameraController = cameraController;
            this.actors = actors;
            this.playerContext = playerContext;
            this.entityRegistry = entityRegistry;
            this.state = state;
            this.config = config;
            this.runner = runner;
        }

        public int AmmoMax => config.AmmoMaxFor(MyLoadout());

        /// <summary>들고 있는 스킬.</summary>
        public KnockbackSkill Skill => MyGun()?.Skill ?? KnockbackSkill.None;

        /// <summary>다음 탄이 충격파 폭탄인가.</summary>
        public bool HasBomb => Skill == KnockbackSkill.Bomb;

        /// <summary>폭탄을 든 동안 발사 버튼이 빛나는 정도(0~1). 1.6초 주기로 천천히 깜박인다. 없으면 0.</summary>
        public static float FireGlow01(bool hasBomb, float seconds)
            => hasBomb ? 0.5f + 0.5f * Mathf.Sin(seconds * Mathf.PI * 2f / 1.6f) : 0f;

        /// <summary>필살기 버튼을 보일 맵인가(아이템 맵만).</summary>
        public bool SuperVisible => config.ItemsEnabled;

        /// <summary>필살기 게이지 0~1. 100이면 가득.</summary>
        public float SuperFill01 => SuperFill01Of(MyLoadout()?.SuperGauge ?? 0);

        /// <summary>게이지가 가득 차 있고 날려지는 중·떨어지는 중이 아니라 지금 눌러 볼 만한가.</summary>
        public bool SuperReady => CanPressSuper(MyLoadout()?.SuperGauge ?? 0, IsStunned);

        public static float SuperFill01Of(int gauge) => Mathf.Clamp01(gauge / (float)KnockbackLoadout.MaxSuperGauge);

        public static bool CanPressSuper(int gauge, bool stunned) => gauge >= KnockbackLoadout.MaxSuperGauge && !stunned;

        /// <summary>필살기 버튼. 준비됐을 때만 입력을 한 번 보낸다(터짐 판정은 서버·월드 몫).</summary>
        public bool PressSuper()
        {
            if (!SuperReady)
            {
                return false;
            }
            input.SetSuper();
            var me = string.IsNullOrEmpty(playerContext.entityId) ? null : entityRegistry.Get(playerContext.entityId);
            var p = me?.Get<GameFramework.World.Transform>()?.Position;
            if (p.HasValue && runner?.tickUpdater != null)
            {
                state.PredictOwnSuper(playerContext.entityId, runner.tickUpdater.tick, config.SuperWindupTicks, new Vector2(p.Value.X, p.Value.Z));
            }
            return true;
        }

        /// <summary>데스크톱 E 키.</summary>
        public void PollSuperKey()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null && keyboard.eKey.wasPressedThisFrame)
            {
                PressSuper();
            }
        }

        /// <summary>지금 쏠 수 있는 탄 수.</summary>
        public int Ammo => MyGun()?.Ammo ?? 0;

        /// <summary>다음 탄이 차기까지 0~1. 가득 차 있으면 0.</summary>
        public float ReloadProgress01
        {
            get
            {
                var gun = MyGun();
                if (gun == null || runner?.tickUpdater == null)
                {
                    return 0f;
                }
                return ReloadProgress01Of(gun.Ammo, AmmoMax, gun.NextReloadTick, runner.tickUpdater.tick, ReloadTicksOf(gun, config));
            }
        }

        /// <summary>지금 차는 칸이 처음부터 다 차기까지 걸리는 틱. 속사 중에 시작한 칸은 짧다.</summary>
        public static int ReloadTicksOf(KnockbackGun gun, KnockbackConfig config)
            => config.ReloadTicksAt(gun, gun.NextReloadTick - config.Ticks(config.RapidReloadSeconds));

        /// <summary>탄 칸 하나의 찬 정도: 가진 탄은 가득, 바로 다음 칸은 충전 진행만큼, 나머지는 빈 칸.</summary>
        public static float PipFill(int index, int ammo, float reload01)
            => index < ammo ? 1f : index == ammo ? Mathf.Clamp01(reload01) : 0f;

        /// <summary>다음 탄이 차기까지 0~1. 가득 찼거나 충전 중이 아니면 0. 최대는 탄 +1을 반영한 값이다.</summary>
        public static float ReloadProgress01Of(int ammo, int ammoMax, long nextReloadTick, long tick, float totalTicks)
        {
            if (ammo >= ammoMax || nextReloadTick == long.MaxValue)
            {
                return 0f;
            }
            float left = nextReloadTick - tick;
            return Mathf.Clamp01(1f - left / Mathf.Max(1f, totalTicks));
        }

        /// <summary>내 몸이 맞아서 날아가는 중이거나 바닥에 서 있지 않은가. 이동·발사 입력은 월드가 버리니 화면도 쏜 것처럼 보이지 않게 한다.</summary>
        public bool IsStunned
        {
            get
            {
                var entity = string.IsNullOrEmpty(playerContext.entityId) ? null : entityRegistry.Get(playerContext.entityId);
                var body = entity?.Get<KnockbackBody>();
                if (body == null || runner?.tickUpdater == null)
                {
                    return false;
                }
                var ground = entity.Get<GameFramework.World.GroundState>();
                return CannotAct(runner.tickUpdater.tick, body.KnockbackEndTick, ground == null || ground.IsGrounded);
            }
        }

        /// <summary>날려지는 중이거나 떨어지는 중이면 행동 불가 — 월드의 발사 가드와 같은 기준.</summary>
        public static bool CannotAct(long tick, long knockbackEndTick, bool grounded)
            => IsStunnedAt(tick, knockbackEndTick) || !grounded;

        /// <summary>날림 끝 틱 전이면 true(끝나는 그 틱부터는 다시 쏠 수 있다 — 월드와 같은 기준).</summary>
        public static bool IsStunnedAt(long tick, long knockbackEndTick) => tick < knockbackEndTick;

        /// <summary>방향 스틱. −1~1로 정규화된 값이 들어온다. 0을 넘겨야 몸이 선다(held 모델).</summary>
        public void Move(Vector2 stick)
        {
            var world = DodgePadViewModel.CameraRelative(stick, cameraController.MainCamera);
            input.SetMovement(world.x, world.y);
            if (world.sqrMagnitude > 0.01f)
            {
                lastMoveYaw = YawOf(world);
            }
        }

        /// <summary>데스크톱용 WASD. 안 누르면 0을 밀어 선다.</summary>
        public void MoveByKeyboard()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            bool w = false, a = false, s = false, d = false;
            if (keyboard != null)
            {
                w = keyboard.wKey.isPressed;
                a = keyboard.aKey.isPressed;
                s = keyboard.sKey.isPressed;
                d = keyboard.dKey.isPressed;
            }
            Move(Combine(w, a, s, d));
        }

        /// <summary>화면 기준으로 끈 방향(위 = 화면 위쪽, y는 이미 뒤집음)으로 쏜다.</summary>
        public void FireTowardScreenDirection(Vector2 drag)
        {
            float? yaw = ScreenAimYaw(drag);
            if (yaw.HasValue && !IsStunned)
            {
                Fire(yaw.Value);
            }
        }

        private void Fire(float yaw) => Fire(yaw, MyGun() != null ? Ammo : -1, input.SetFire, sound);

        /// <summary>
        /// 쏘기를 넘긴다. 탄이 0이면 내 귀에만 딸깍(시안 L512). 발사 입력은 그대로 보낸다 — 쏠지 말지는 월드가 정한다.
        /// <paramref name="ammo"/>가 음수면 총이 아직 없다(소리 없음).
        /// </summary>
        internal static void Fire(float yaw, int ammo, System.Action<float> setFire, IKnockbackSound sound)
        {
            if (ammo == 0) sound?.Play(KnockbackSfx.Empty);
            setFire(yaw);
        }

        /// <summary>
        /// 화면 끌기 → 월드 방향. 발사와 조준선이 같은 방향을 쓰도록 이 함수 하나만 거친다.
        /// 식은 <see cref="DodgePadViewModel.CameraRelative"/>와 같다(카메라의 좌우 회전만 본다).
        /// </summary>
        public static Vector2 AimDirection(Vector2 drag, float cameraYawDegrees)
        {
            if (drag == Vector2.zero)
            {
                return Vector2.zero;
            }
            Vector3 world = Quaternion.Euler(0f, cameraYawDegrees, 0f) * new Vector3(drag.x, 0f, drag.y);
            return new Vector2(world.x, world.z);
        }

        /// <summary>떼기 직전 이만큼의 움직임은 버린다 — 손을 떼며 닿은 면이 줄어 좌표가 몇 px 미끄러진다.</summary>
        public const float ReleaseSettleSeconds = 0.06f;

        /// <summary>그 사이 이보다 크게 움직였으면(끌기 반경 대비) 미끄러짐이 아니라 다시 겨눈 것으로 본다 — 반경 147에서 약 13px.</summary>
        public const float ReleaseSlipMax = 0.09f;

        /// <summary>
        /// 놓을 때 쓸 끌기. 떼기 <see cref="ReleaseSettleSeconds"/> 전까지의 마지막 끌기(조준선에 보이던 방향)를 쓴다.
        /// 그 전 기록이 없거나(끌자마자 튕김), 그때 아직 조준이 아니었거나, 그 뒤로 크게 옮겼으면 지금 끌기를 그대로 쓴다.
        /// </summary>
        public static Vector2 SettledDrag(IReadOnlyList<(float time, Vector2 drag)> samples, float releaseTime, Vector2 current)
        {
            for (int i = samples.Count - 1; i >= 0; i--)
            {
                if (samples[i].time <= releaseTime - ReleaseSettleSeconds)
                {
                    var settled = samples[i].drag;
                    //  그때 아직 조준이 아니었거나(가운데 근처), 마지막에 크게 옮겼으면(다시 겨눔) 지금 끌기를 쓴다.
                    bool wasAiming = settled.magnitude >= DragThreshold;
                    bool onlySlipped = (current - settled).magnitude <= ReleaseSlipMax;
                    return wasAiming && onlySlipped ? settled : current;
                }
            }
            return current;
        }

        /// <summary>
        /// 화면 끌기 → 바닥 방향(길이 1). 화면에서 내 발밑부터 끈 방향으로 그은 선을 바닥에 비춰 얻는다 —
        /// 비스듬한 카메라라도 대각선이 "화면에 보이는 각도 그대로" 나간다. 카메라가 없으면 좌우 회전만 본 옛 식.
        /// </summary>
        public static Vector2 ProjectedAimDirection(Camera camera, Vector3 me, Vector2 drag)
        {
            if (drag.sqrMagnitude <= 1e-8f)
            {
                return Vector2.zero;
            }
            if (camera != null)
            {
                Vector3 from = camera.WorldToScreenPoint(me);
                if (from.z > 0f)
                {
                    // 화면 위에서 짧게(화면 높이의 5%) 뻗은 점 — 원근이 있어도 바닥의 직선은 화면에서도 직선이라 길이는 상관없다.
                    Vector3 to = from + (Vector3)(drag.normalized * (camera.pixelHeight * 0.05f));
                    var ray = camera.ScreenPointToRay(to);
                    if (new Plane(Vector3.up, me).Raycast(ray, out float distance))
                    {
                        Vector3 hit = ray.GetPoint(distance);
                        var dir = new Vector2(hit.x - me.x, hit.z - me.z);
                        if (dir.sqrMagnitude > 1e-8f) return dir.normalized;
                    }
                }
            }
            return AimDirection(drag, camera != null ? camera.transform.eulerAngles.y : 0f).normalized;
        }

        // 발사와 조준선이 같은 방향을 쓰도록 이 함수 하나만 거친다.
        private float? ScreenAimYaw(Vector2 drag)
        {
            var camera = cameraController.MainCamera;
            //  바닥 높이는 0(넉백 원판). 내 자리를 모르면 좌우 회전만 본 옛 식.
            var dir = TryGetMyPosition(out var xz)
                ? ProjectedAimDirection(camera, new Vector3(xz.x, 0f, xz.y), drag)
                : AimDirection(drag, camera != null ? camera.transform.eulerAngles.y : 0f);
            return dir.sqrMagnitude > 1e-6f ? YawOf(dir) : (float?)null;
        }

        /// <summary>끈 방향의 yaw. 방향이 없으면 null.</summary>
        public static float? AimYaw(Vector2 drag, float cameraYawDegrees)
        {
            var dir = AimDirection(drag, cameraYawDegrees);
            return dir.sqrMagnitude > 1e-6f ? YawOf(dir) : (float?)null;
        }

        /// <summary>
        /// 가장 가까운 살아 있는 적의 그려진 자리로 쏜다(사거리 밖이어도). 적이 없으면 사거리 안의 캡슐, 그것도 없으면
        /// 바라보는 쪽으로 쏜다 — 브롤스타즈처럼 톡은 언제나 나간다.
        /// </summary>
        public bool FireAuto()
        {
            if (IsStunned)
            {
                return false;
            }
            if (TryFindAutoTarget(out var me, out var target))
            {
                Fire(YawOf(target - me));
                return true;
            }
            if (!TryGetMyFacingYaw(out var facing))
            {
                return false;
            }
            Fire(facing);
            return true;
        }

        private bool TryGetMyFacingYaw(out float yaw)
        {
            if (lastMoveYaw.HasValue)
            {
                yaw = lastMoveYaw.Value;
                return true;
            }
            yaw = 0f;
            var body = string.IsNullOrEmpty(playerContext.entityId) ? null : entityRegistry.Get(playerContext.entityId);
            var t = body?.Get<GameFramework.World.Transform>();
            if (t == null)
            {
                return false;
            }
            var forward = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitZ, t.Rotation);
            var dir = new Vector2(forward.X, forward.Z);
            yaw = dir.sqrMagnitude > 1e-6f ? YawOf(dir) : 0f;
            return true;
        }

        // FireAuto와 조준 표시가 같은 대상을 고르도록 한 곳에서만 찾는다.
        private bool TryFindAutoTarget(out Vector2 me, out Vector2 target)
        {
            target = default;
            if (!TryGetMyPosition(out me))
            {
                return false;
            }
            bodyScratch.Clear();
            teamScratch.Clear();
            int myTeam = state.TeamCount >= 2 ? state.MyTeamOf(playerContext.entityId) : 0;
            foreach (var actor in actors.All)
            {
                if (actor.entityId == playerContext.entityId || state.IsEliminated(actor.entityId) || actor.visualGameObject == null)
                {
                    continue;
                }
                var p = actor.visualGameObject.transform.position;
                bodyScratch.Add(new Vector2(p.x, p.z));
                teamScratch.Add(state.TeamOf(actor.entityId));
            }
            capsuleScratch.Clear();
            if (world != null && runner?.tickUpdater != null)
            {
                world.Capsules.CollectAlive(runner.tickUpdater.tick, aliveCapsuleScratch);
                for (int i = 0; i < aliveCapsuleScratch.Count; i++) capsuleScratch.Add(aliveCapsuleScratch[i].pos);
            }
            float shotRange = MyShotRange();
            bool bomb = HasBomb;
            float shotRadius = config.ShotRadius * MyShotSizeScale();
            var offset = AutoAimTarget(me, bodyScratch, teamScratch, myTeam, capsuleScratch,
                                       AutoAimReach(shotRange, config.HitRadius, shotRadius, bomb ? config.BlastRadius : 0f),
                                       AutoAimReach(shotRange, config.CapsuleRadius, shotRadius, bomb ? config.BlastRadius + config.CapsuleRadius : 0f));
            if (!offset.HasValue)
            {
                return false;
            }
            target = me + offset.Value;
            return true;
        }

        /// <summary>
        /// 발사 버튼을 잡고 있는 동안 매 프레임 불러 조준 표시 상태를 갱신한다. 손을 떼면 held=false로 불러 끈다.
        /// 표시는 "지금 놓으면 무슨 일이 일어나나"(<see cref="OutcomeOnRelease"/>)를 그대로 보여 준다.
        /// </summary>
        public void UpdateAim(bool held, float maxDrag01, Vector2 drag)
        {
            var camera = cameraController.MainCamera;
            aimState.HasBomb = HasBomb;
            aimState.HasSpread = Skill == KnockbackSkill.Spread;
            aimState.Range = MyShotRange();
            aimState.SizeScale = MyShotSizeScale();
            if (!held || camera == null || IsStunned)
            {
                previousOutcome = ReleaseOutcome.Nothing;
                aimState.Clear();
                return;
            }
            var outcome = OutcomeOnRelease(maxDrag01, drag.magnitude);
            if (ShouldPulseOnCancelEntry(previousOutcome, outcome))
            {
                haptics.Play(HapticPulse.Light);
            }
            previousOutcome = outcome;
            bool hasTarget = TryFindAutoTarget(out var me, out var target);
            float? yaw = ScreenAimYaw(drag);
            var kind = AimIndicatorState(maxDrag01, drag.magnitude, hasTarget);
            // 방향이 없으면(끌기 0) 조준선을 그릴 수 없다.
            if (kind == AimKind.Aim && !yaw.HasValue)
            {
                kind = AimKind.None;
            }
            // 취소 자리에 딱 맞춰 돌아오면(끌기 0) 방향이 없다 — 회색 선을 마지막으로 겨눈 쪽에 남긴다.
            if (kind == AimKind.Cancel && !yaw.HasValue)
            {
                yaw = aimState.AimYaw;
            }
            // 톡 표시를 실제로 나갈 탄과 맞춘다: 사거리 밖 적은 고리 대신 그쪽 조준선(탄은 사거리에서 멈춘다),
            //  겨눌 것이 없으면 바라보는 쪽 조준선.
            if (kind == AimKind.AutoTarget && (target - me).sqrMagnitude > aimState.Range * aimState.Range)
            {
                kind = AimKind.Aim;
                yaw = YawOf(target - me);
            }
            else if (kind == AimKind.None && outcome == ReleaseOutcome.Auto && !hasTarget && TryGetMyFacingYaw(out var facing))
            {
                kind = AimKind.Aim;
                yaw = facing;
            }
            aimState.Kind = kind;
            aimState.AimYaw = yaw ?? 0f;
            aimState.TargetXZ = target;
        }

        public enum AimKind { None, Cancel, Aim, AutoTarget }

        public enum ReleaseOutcome { Nothing, Auto, Fire, Cancel }

        /// <summary>
        /// 지금 손을 떼면 일어날 일. 놓는 처리(OnFireUp)와 조준 표시가 같은 함수를 쓴다.
        /// 끌기(최대 끌기가 임계 이상)면 현재 끌기가 임계 이상일 때만 발사, 아니면 취소.
        /// 안 끌었으면 누른 시간과 상관없이 자동 조준 발사(브롤스타즈와 같다).
        /// </summary>
        public static ReleaseOutcome OutcomeOnRelease(float maxDrag01, float currentDrag01)
        {
            if (Classify(maxDrag01) == TapOrDrag.Tap)
            {
                return ReleaseOutcome.Auto;
            }
            return currentDrag01 >= DragThreshold ? ReleaseOutcome.Fire : ReleaseOutcome.Cancel;
        }

        /// <summary>발사 스틱 가운데 원(취소 구간)의 반지름(px). 취소 경계(<see cref="DragThreshold"/>)를 그대로 옮긴 값이다.</summary>
        public static float CenterDotRadius(float dragRadiusPx) => DragThreshold * dragRadiusPx;

        /// <summary>오른쪽 절반의 누름이 무엇을 하는가.</summary>
        public enum RightPress { Fire, Super }

        /// <summary>
        /// 브롤스타즈(아이폰 17 Pro, 12-13 측정): 오른쪽 절반 어디를 눌러도 공격이고, 필살기 중심에서 바깥 원 안이면서
        /// 게이지가 찼을 때만 필살기다. 안 찬 필살기 자리를 누르면 공격으로 넘어간다.
        /// </summary>
        public static RightPress ClassifyRightPress(Vector2 press, Vector2 superCenter, float superReach, bool superShown, bool superReady)
            => superShown && superReady && (press - superCenter).sqrMagnitude <= superReach * superReach ? RightPress.Super : RightPress.Fire;

        /// <summary>
        /// 가른 누름을 지금 할 일로. 공격 스틱을 잡은 채 다른 손가락으로 필살기는 누를 수 있고(브롤스타즈),
        /// 공격 중의 다른 공격 누름은 버린다(null).
        /// </summary>
        public static RightPress? ResolveRightPress(RightPress press, bool fireHeld)
            => press == RightPress.Super || !fireHeld ? press : (RightPress?)null;

        /// <summary>
        /// 손을 뗀 이동 스틱이 쉬는 자리(패널 좌표). 브롤스타즈처럼 늘 보여서 엄지가 돌아갈 자리를 알려 준다.
        /// 값은 브롤스타즈를 아이폰 17 Pro에서 잰 것(12-13): 왼쪽에서 너비 14%, 위에서 높이 77%.
        /// </summary>
        public static Vector2 MoveStickRest(Vector2 panelSize) => MoveStickLook.RestCenter(panelSize);

        /// <summary>
        /// 가운데 원은 손잡이가 비켜나 가장자리가 드러날 때만 보인다(브롤스타즈). 손잡이가 반투명이라
        /// 숨기지 않으면 가만히 있을 때도 손잡이 너머로 어둡게 비친다.
        /// </summary>
        public static bool CenterDotVisible(float handleOffsetPx, float handleRadiusPx, float dotRadiusPx)
            => MoveStickLook.CenterDotVisible(handleOffsetPx, handleRadiusPx, dotRadiusPx);

        /// <summary>
        /// 발사 → 취소로 막 바뀐 순간에만 true. 취소 구간에 들어갔다고 손끝으로 알려 주려는 것이다.
        /// 취소 구간에 머무는 동안이나 나올 때는 울리지 않고, 나갔다 다시 들어가면 또 울린다.
        /// </summary>
        public static bool ShouldPulseOnCancelEntry(ReleaseOutcome previous, ReleaseOutcome current)
            => previous == ReleaseOutcome.Fire && current == ReleaseOutcome.Cancel;

        /// <summary>
        /// 이동·발사 영역이 받는 포인터인가. 마우스는 PC 클릭 발사 경로(<see cref="DesktopClickFires"/>)가 따로 처리해서 거르지만,
        /// <paramref name="mouseActsAsTouch"/>(에디터)면 마우스도 손가락처럼 받아 폰 조작을 PC에서 그대로 해 볼 수 있다.
        /// </summary>
        public static bool AcceptsPadPointer(string pointerType, bool mouseActsAsTouch)
            => pointerType != "mouse" || mouseActsAsTouch;

        /// <summary>
        /// 빌드 PC에서 이 마우스 클릭이 바닥 쪽으로 쏘는가. 이동은 WASD라 패드 위(이동·발사 영역)나 빈 화면이면 어디든 쏜다.
        /// 필살기 버튼과 다른 UI(나가기·모달·결과 버튼)를 누른 클릭은 그 UI 몫이라 쏘지 않는다.
        /// </summary>
        /// <param name="hitNothing">클릭 자리에 받는 UI가 없다.</param>
        /// <param name="hitPad">클릭을 받은 UI가 이 패드 안의 것이다.</param>
        /// <param name="hitSuper">클릭을 받은 UI가 필살기 버튼(또는 그 안)이다.</param>
        public static bool DesktopClickFires(bool hitNothing, bool hitPad, bool hitSuper)
            => (hitNothing || hitPad) && !hitSuper;

        /// <summary>조준 표시 종류. 놓았을 때의 결과(<see cref="OutcomeOnRelease"/>)를 표시로 옮긴 것.</summary>
        public static AimKind AimIndicatorState(float maxDrag01, float currentDrag01, bool hasTarget)
        {
            switch (OutcomeOnRelease(maxDrag01, currentDrag01))
            {
                case ReleaseOutcome.Fire: return AimKind.Aim;
                case ReleaseOutcome.Cancel: return AimKind.Cancel;
                case ReleaseOutcome.Auto: return hasTarget ? AimKind.AutoTarget : AimKind.None;
                default: return AimKind.None;
            }
        }

        /// <summary>마우스가 가리키는 바닥점 쪽으로 쏜다(PC).</summary>
        public void FireAtGroundPoint(Vector2 screenPosition)
        {
            var camera = cameraController.MainCamera;
            if (camera == null || IsStunned || !TryGetMyPosition(out var me))
            {
                return;
            }
            var ray = camera.ScreenPointToRay(screenPosition);
            if (Mathf.Abs(ray.direction.y) < 1e-4f)
            {
                return;
            }
            float t = -ray.origin.y / ray.direction.y;
            if (t <= 0f)
            {
                return;
            }
            var hit = ray.origin + ray.direction * t;
            var dir = new Vector2(hit.x - me.x, hit.z - me.y);
            if (dir.sqrMagnitude > 1e-6f)
            {
                Fire(YawOf(dir));
            }
        }

        private bool TryGetMyPosition(out Vector2 position)
        {
            position = default;
            string id = playerContext.entityId;
            if (string.IsNullOrEmpty(id))
            {
                return false;
            }
            // 탄은 서버가 재는 자리(시뮬 위치)에서 나가야 하므로 그려진 몸이 아니라 월드 값을 쓴다.
            // 보정 직후 0.1초 동안은 그려진 몸과 조금 떨어져 있을 수 있다(소스 엔진도 같다).
            var body = entityRegistry.Get(id);
            if (body == null)
            {
                return false;
            }
            var p = GameFramework.World.EntityMotionExtensions.GetPosition(body);
            position = new Vector2(p.x, p.z);
            return true;
        }

        private KnockbackLoadout MyLoadout()
            => string.IsNullOrEmpty(playerContext.entityId) ? null : entityRegistry.Get(playerContext.entityId)?.Get<KnockbackLoadout>();

        /// <summary>내 탄이 날아가는 거리(사거리 아이템 반영).</summary>
        /// <summary>다음 탄의 크기 배수. 왕주먹은 보통 탄에만 붙는다(폭탄·산탄은 1).</summary>
        private float MyShotSizeScale()
            => HasBomb || Skill == KnockbackSkill.Spread ? 1f : config.GloveSizeScale(MyLoadout()?.GloveLevel ?? 0);

        public float MyShotRange() => config.ShotRangeFor(MyLoadout());

        private KnockbackGun MyGun()
            => string.IsNullOrEmpty(playerContext.entityId) ? null : entityRegistry.Get(playerContext.entityId)?.Get<KnockbackGun>();

        /// <summary>yaw 0 = +z, 90 = +x (도).</summary>
        public static float YawOf(Vector2 dir) => Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;

        /// <summary>사거리 안에서 가장 가까운 적 쪽의 yaw. 없으면 null. 같은 자리의 적은 방향이 없어 거른다.</summary>
        public static float? AutoAimYaw(Vector2 me, IReadOnlyList<Vector2> enemies, float maxRange)
            => AutoAimYaw(me, enemies, null, 0, maxRange);

        /// <summary>
        /// 위와 같되 내 팀(myTeam)과 같은 팀인 몸은 건너뛴다. teams는 bodies와 같은 순서(null = 모두 적).
        /// </summary>
        public static Vector2? AutoAimOffset(Vector2 me, IReadOnlyList<Vector2> bodies, IReadOnlyList<int> teams, int myTeam, float maxRange)
        {
            float best = maxRange * maxRange;
            Vector2? target = null;
            for (int i = 0; i < bodies.Count; i++)
            {
                if (teams != null && KnockbackTeams.SameTeam(myTeam, teams[i]))
                {
                    continue;
                }
                var d = bodies[i] - me;
                float sq = d.sqrMagnitude;
                if (sq < 1e-6f || sq > best)
                {
                    continue;
                }
                best = sq;
                target = d;
            }
            return target;
        }

        /// <summary>
        /// 자동 조준 대상까지의 차이. 고르는 순서: 탄이 닿는(<paramref name="enemyReach"/>) 가장 가까운 적 →
        /// 탄이 닿는(<paramref name="capsuleReach"/>) 가장 가까운 캡슐 → 거리와 상관없이 가장 가까운 적(브롤스타즈처럼 직선거리만 본다).
        /// 브롤스타즈도 쇼다운에서 적을 상자보다 먼저 노리되, 사거리 안에 적이 없을 때는 상자를 쏜다.
        /// </summary>
        public static Vector2? AutoAimTarget(Vector2 me, IReadOnlyList<Vector2> bodies, IReadOnlyList<int> teams, int myTeam,
                                             IReadOnlyList<Vector2> capsules, float enemyReach, float capsuleReach)
        {
            return AutoAimOffset(me, bodies, teams, myTeam, enemyReach)
                ?? AutoAimOffset(me, capsules, null, 0, capsuleReach)
                ?? AutoAimOffset(me, bodies, teams, myTeam, float.PositiveInfinity);
        }

        public static float? AutoAimYaw(Vector2 me, IReadOnlyList<Vector2> bodies, IReadOnlyList<int> teams, int myTeam, float maxRange)
        {
            var offset = AutoAimOffset(me, bodies, teams, myTeam, maxRange);
            return offset.HasValue ? YawOf(offset.Value) : (float?)null;
        }

        /// <summary>
        /// 버튼에서 뗀 순간의 분류. 한 번이라도 끌었으면 끌기, 아니면 톡 — 오래 눌렀다 떼도 톡이다(브롤스타즈에서 2초 눌렀다 떼도 쏜다).
        /// </summary>
        public static TapOrDrag Classify(float maxDrag01)
            => maxDrag01 >= DragThreshold ? TapOrDrag.Drag : TapOrDrag.Tap;

        /// <summary>
        /// 탄 막대의 왼쪽 위 자리(패널 좌표). 발사 버튼 위 <paramref name="gap"/>만큼 떨어진 가운데에 두고,
        /// 버튼을 화면 끝에서 누르면 막대가 화면 밖으로 잘리지 않게 위·왼쪽은 0, 오른쪽은 패널 끝에서 멈춘다.
        /// </summary>
        public static Vector2 AmmoBarTopLeft(Rect button, Vector2 barSize, float gap, float panelWidth)
        {
            float x = Mathf.Clamp(button.center.x - barSize.x * 0.5f, 0f, Mathf.Max(0f, panelWidth - barSize.x));
            return new Vector2(x, Mathf.Max(0f, button.yMin - gap - barSize.y));
        }

        /// <summary>누른 키들을 한 방향으로. 대각선도 길이 1이라 빨라지지 않는다.</summary>
        internal static Vector2 Combine(bool w, bool a, bool s, bool d)
        {
            var dir = Vector2.zero;
            if (w) dir.y += 1f;
            if (s) dir.y -= 1f;
            if (d) dir.x += 1f;
            if (a) dir.x -= 1f;
            return dir == Vector2.zero ? Vector2.zero : dir.normalized;
        }

        public void Dispose()
        {
            aimState.Clear();
        }
    }
}
