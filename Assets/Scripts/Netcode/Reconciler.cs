using System.Collections.Generic;
using GameFramework;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 서버 스냅 한 틱 배치 전체(예측 대상 엔티티들)를 롤백 재조정하는 호스트 서비스. 서버 스냅이 도착하면
    /// 그 틱 상태로 하드 복원하고, 저장된 입력을 되먹이며 현재 직전 틱까지
    /// <see cref="GameFramework.World.IWorld.Tick"/>를 재생해 예측 오차를 보정한다 —
    /// 재생이 곧 라이브와 같은 단일 진입점(수기 시퀀스 복제 없음). 무엇을 되돌릴지는 월드가 알고,
    /// 스냅 중 게임마다 다른 부분은 <see cref="IServerCorrectionHandler"/>가 맡는다.
    /// </summary>
    public class Reconciler
    {
        // 이 이하 오차는 롤백 스킵. 문턱은 "스냅이냐 점진이냐"가 아니라 "고치느냐 마느냐"를 가르므로
        // 그 아래는 영원히 안 고쳐진다 — 잡음을 거를 만큼만 작게 잡는다.
        // 6cm였을 때, 입력 한 틱 누락이 만든 4cm 오차가 정지 중에도 45틱 넘게 그대로 남는 것이 관측됐다.
        // 클·서가 같은 코드를 돌아 정상 구간 오차는 정확히 0이므로 거를 잡음 자체가 거의 없다.
        private const float Threshold = 0.01f;
        //  몸싸움이 보정을 키우는지 가리려면 "옆에 사람이 있었나"를 같이 기록해야 한다.
        //  3m는 몸 지름 0.8m의 약 4배 — 이 안에 있으면 다음 몇 틱 안에 부딪힐 수 있다.
        private const float NearRadius = 3f;
        private const float NearRadiusSquared = NearRadius * NearRadius;
        private const float SpikeLogThreshold = 0.02f;   // [진단용 임시] 이 이상 어긋나면 정황을 로그로 남긴다
        private const long MaxReplayTicks = 128;   // 격차가 이보다 크면 텔레포트 폴백(재생 생략)
        // 렌더 보정 임계(minCorrection/noSmoothDistance)는 RenderCorrectionSmoother가 소유 — 여기선 seed만 한다.

        private readonly IPlayerContext playerContext;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly GameFramework.World.WorldEventBuffer worldEventBuffer;
        private readonly GameFramework.Netcode.SequenceBuffer<InputCommand> inputHistory;
        private readonly GameFramework.World.IWorld world;   // 재생 = 라이브와 같은 단일 진입점 world.Tick
        private readonly GameFramework.World.IMotionBridge motionBridge;
        private readonly ReconciliationStats reconciliationStats;
        private readonly InputTimingStats inputTimingStats;   // [진단용 임시] 스파이크 순간의 입력 도착 상태
        private readonly ActorRegistry actorRegistry;
        private readonly IServerCorrectionHandler correction;
        private readonly RemoteInputSystem remoteInput;
        //  늦은 날갯짓(spec 2026-12-14 §9): 서버와 같은 결론 규칙을 재생 동안만 쓴다. 상태는 버퍼 장부에 두고 되감기마다 새로 채운다.
        private readonly LateOneShotSystem lateOneShots = new LateOneShotSystem();

        // 가장 새 틱의 스냅 배치(엔티티 id → 스냅). 서버가 한 틱 분을 한 메시지로 보내므로
        // 틱이 올라가면 앞 배치는 이미 처리됐거나 낡은 것이다.
        // 전제: 서버가 한 틱의 스냅을 EntitySnapsToC 한 메시지로 함께 보낸다. 엔티티마다 다른 틱으로
        // 온다면 이 전제가 깨져 오래된 스냅이 버려지므로, 그때는 틱별 큐로 바꿔야 한다.
        private readonly Dictionary<string, EntitySnap> pendingSnaps = new Dictionary<string, EntitySnap>();
        private long pendingTick = long.MinValue;

        // 이미 처리(Reconcile 완료)한 가장 최신 틱. unreliable 중복 등으로 같은 틱 스냅이 한 번 더 오면
        // 그때 다시 쌓인 배치는 원래 있어야 할 다른 엔티티 없이 반쪽짜리라, 그걸로 또 롤백하면 그 엔티티들이
        // 보정 전 값으로 되돌아간다 — 그래서 이미 처리한 틱은 애초에 pendingSnaps에 넣지 않는다.
        private long lastReconciledTick = long.MinValue;

        // Reconcile마다 새로 만들지 않고 재사용(매 틱 도는 경로의 할당을 줄인다 — 실측상 약 44%의 틱에서 열린다).
        private readonly Dictionary<string, System.Numerics.Vector3> preCorrectionPositions = new Dictionary<string, System.Numerics.Vector3>();

        // 카운터가 바뀐 엔티티를 추적해 텔레포트를 판별한다(거리 기반 errorGate로는 짧은 텔레포트를 못 잡음).
        private readonly GameFramework.Netcode.TeleportTracker teleportTracker
            = new GameFramework.Netcode.TeleportTracker();
        private readonly HashSet<string> teleportedThisBatch = new HashSet<string>();

        public Reconciler(
            IPlayerContext playerContext,
            GameFramework.World.EntityRegistry entityRegistry,
            GameFramework.World.WorldEventBuffer worldEventBuffer,
            GameFramework.Netcode.SequenceBuffer<InputCommand> inputHistory,
            GameFramework.World.IWorld world,
            GameFramework.World.IMotionBridge motionBridge,
            ReconciliationStats reconciliationStats,
            InputTimingStats inputTimingStats,
            ActorRegistry actorRegistry,
            IServerCorrectionHandler correction,
            RemoteInputSystem remoteInput)
        {
            this.playerContext = playerContext;
            this.entityRegistry = entityRegistry;
            this.worldEventBuffer = worldEventBuffer;
            this.inputHistory = inputHistory;
            this.world = world;
            this.motionBridge = motionBridge;
            this.reconciliationStats = reconciliationStats;
            this.inputTimingStats = inputTimingStats;
            this.actorRegistry = actorRegistry;
            this.correction = correction;
            this.remoteInput = remoteInput;
        }

        // 서버 스냅 없이 "이 틱 상태로 되감아 다시 계산하라"는 요청 중 가장 이른 틱. 없으면 null.
        // 늦게 안 사실(남의 탄이 이미 지나간 틱에 내 몸을 맞혔어야 함)을 같은 되감기·재생으로 반영한다.
        private long? pendingReplayFrom;

        /// <summary>
        /// 다음 <see cref="Reconcile"/>에서 그 틱 상태로 되감아 지금까지 다시 계산하게 한다(서버 스냅 되감기와 같은 재생).
        /// 같은 때 서버 스냅으로 되감으면 그쪽이 맡는다. 서버가 이미 확정한 틱(<see cref="ConfirmedTick"/>)보다 이른 요청은
        /// 버린다 — 그 구간은 서버 값이 이미 담고 있고, 그 앞 저장본은 보정 전 예측값이라 되감으면 서버 확정을 지운다.
        /// </summary>
        public void RequestReplayFrom(long tick)
        {
            pendingReplayFrom = pendingReplayFrom is long existing ? System.Math.Min(existing, tick) : tick;
        }

        /// <summary>서버 스냅으로 확정 처리한 가장 최신 틱. 이 틱의 저장본은 서버 값(또는 서버와 맞은 예측)이다.</summary>
        public long ConfirmedTick => lastReconciledTick;

        /// <summary>서버 스냅 수신(예측 대상 전부). 가장 새 틱의 배치만 남긴다.</summary>
        public void AddServerSnap(EntitySnap snap)
        {
            if (snap.tick <= lastReconciledTick)
            {
                return;
            }
            if (snap.tick < pendingTick)
            {
                return;
            }
            if (snap.tick > pendingTick)
            {
                pendingSnaps.Clear();
                pendingTick = snap.tick;
            }
            pendingSnaps[snap.entityId] = snap;
        }

        /// <summary>틱 앞에서 호출. 대기 스냅 배치가 있고 예측이 어긋났으면 복원+재생.</summary>
        public void Reconcile(long currentTick, float deltaTime)
        {
            long? replayFrom = pendingReplayFrom;
            pendingReplayFrom = null;
            if (pendingSnaps.Count == 0)
            {
                if (replayFrom is long from)
                {
                    ReplayOnly(from, currentTick, deltaTime);
                }
                return;
            }
            long anchorTick = pendingTick;

            string entityId = playerContext.entityId;
            if (entityId == null)
            {
                pendingSnaps.Clear();
                return;
            }
            GameFramework.World.Entity worldEntity = entityRegistry.Get(entityId);
            if (worldEntity == null)
            {
                pendingSnaps.Clear();
                return;
            }

            // 보정 전 예측 위치를 엔티티마다 기억해 둔다(렌더 보정 통지가 "전→후" 차이를 알아야 한다).
            preCorrectionPositions.Clear();

            // 텔레포트 관측은 아래 errorGate보다 먼저다. 게이트는 "예측이 서버와 얼마나 먼가"로
            // 판단하는데, 짧은 텔레포트는 그 문턱 아래라 게이트가 닫히고 스냅을 적용하는 루프가
            // 통째로 안 돈다 — 그러면 신호가 사라진다.
            teleportedThisBatch.Clear();
            foreach (var pair in pendingSnaps)
            {
                if (teleportTracker.Observe(pair.Key, pair.Value.teleportCount))
                {
                    teleportedThisBatch.Add(pair.Key);
                }
            }

            // errorGate: 배치의 모든 엔티티가 서버와 충분히 가까우면 아무것도 안 함(아무도 어긋나지 않은 틱은
            // 여전히 건너뛴다). 그 전에 내 엔티티의 예측-서버 거리를 항상 기록해 Recon HUD가 계속 갱신되게 한다.
            bool allClose = true;
            foreach (var pair in pendingSnaps)
            {
                if (!world.TryGetSavedMotion(anchorTick, pair.Key, out var predicted))
                {
                    allClose = false;   // 기록이 없으면 비교할 수 없다 — 되돌린다
                    continue;
                }
                var authoritative = pair.Value.position.ToNumerics();
                float error = System.Numerics.Vector3.Distance(predicted.Position, authoritative);

                if (pair.Key != entityId)
                {
                    RemoteSyncProbe.RemoteError(error);   // [진단용 임시]
                }

                if (pair.Key == entityId)
                {
                    EntitySnap snap = pair.Value;
                    // HUD가 읽는 값은 내 엔티티 하나뿐이지만, 아래 RecordCorrection()은 배치 전체 기준(엔티티
                    // 하나라도 어긋나면 카운트)이라 같은 HUD 줄의 "평균 오차"와 "보정 횟수"가 서로 다른 대상을 센다.
                    reconciliationStats.Record(error, IsNearOtherCharacter(anchorTick, entityId, predicted.Position));

                    // [진단용 임시] 예측이 크게 어긋난 순간의 정황을 통째로 남긴다.
                    // 얼마나 어긋났는지(통계)만으로는 원인을 못 가른다 — 그 틱의 입력·속도·접지가 필요하다.
                    if (error > SpikeLogThreshold)
                    {
                        // 무엇이 실렸는지는 커맨드가 스스로 찍는다 — 여기서 필드를 나열하면 넷코드가 게임 내용을 알게 된다.
                        string inputText = inputHistory.TryGet(anchorTick, out var spikeInput) && spikeInput != null
                            ? spikeInput.ToString()
                            : "(없음)";
                        var delta = authoritative - predicted.Position;
                        Debug.LogWarning(
                            $"[ReconSpike] tick={anchorTick} cur={currentTick} err={error:F3}" +
                            $" delta=({delta.X:F3},{delta.Y:F3},{delta.Z:F3})" +
                            $" predPos=({predicted.Position.X:F2},{predicted.Position.Y:F2},{predicted.Position.Z:F2})" +
                            $" srvPos=({authoritative.X:F2},{authoritative.Y:F2},{authoritative.Z:F2})" +
                            $" predVel=({predicted.Velocity.X:F2},{predicted.Velocity.Y:F2},{predicted.Velocity.Z:F2})" +
                            $" srvVel=({snap.velocity.x:F2},{snap.velocity.y:F2},{snap.velocity.z:F2})" +
                            $" srvGrounded={snap.grounded} input[{inputText}]" +
                            // 입력이 서버에 늦게 닿았는지 — d가 음수면 미리 도착(정상), 0 이상이면 아슬아슬하거나 지각.
                            // 서버 피드백이 아직 한 번도 안 왔을 때 0을 실제 값으로 오해하지 않도록 구분해 찍는다.
                            (inputTimingStats.HasData
                                ? $" timing[dAvg={inputTimingStats.AvgD:F1} dMax={inputTimingStats.MaxD}" +
                                  $" prune={inputTimingStats.PruneCount} seqGap={inputTimingStats.SeqGapCount}]"
                                : " timing[아직 서버 피드백 없음]") +
                            // 스냅이 얼마나 뒤처져 왔는지. 이 값이 계속 커지면 서버가 밀리는 중이라 비교 자체가 무의미하다.
                            $" snapAge={currentTick - anchorTick}");
                    }
                }

                if (GameFramework.Netcode.ReconcileGate.ShouldReconcile(predicted.Position, authoritative, Threshold))
                {
                    allClose = false;
                }
            }

            // 위치가 다 가까워도 게임 고유 상태가 다르면 되돌린다(무엇을 보는지는 게임이 안다).
            // 내 엔티티 스냅이 배치에 없으면 비교할 수 없으니 안전한 쪽(되돌림)으로 간다.
            //
            // 여기서 보는 건 내 엔티티 하나뿐이다 — 남의 게임 고유 상태를 잘못 예측해도 이 문은
            // 그것만으로는 열리지 않는다. 그런데도 남이 제때 고쳐지는 이유는 Flappy에서 그 상태
            // (스턴)가 곧 몸의 움직임이기 때문이다: 서버는 멈춘 새의 속도를 0으로 고정하는데 내
            // 예측은 그 새를 전속 전진시키므로, 위치 차이가 한 틱 만에 위 문턱(1cm)을 넘어 위치
            // 게이트가 대신 열린다.
            // 그러니 이건 이 게임에서만 성립하는 우연한 안전망이다. 몸을 안 움직이는 게임 고유
            // 상태(예: 자원·쿨다운만 바뀌는 것)를 가진 게임이 오면, 그 게임의 남의 새는 조용히
            // 안 고쳐진다 — 그때는 배치 전체를 correction.Matches에 물어야 한다.
            bool statusMatches = pendingSnaps.TryGetValue(entityId, out var mySnap) && correction.Matches(anchorTick, mySnap);
            //  남의 몸은 좁게(MatchesRemote) 묻는다 — 몸을 안 움직이는 상태(Skydive 이동 상태)는 위 위치 문이
            //  대신 열어 주지 않아서, 여기서 안 물으면 남의 몸이 조용히 안 고쳐진다.
            foreach (var pair in pendingSnaps)
            {
                if (statusMatches == false)
                {
                    break;
                }
                if (pair.Key != entityId && correction.MatchesRemote(anchorTick, pair.Value) == false)
                {
                    statusMatches = false;
                }
            }
            //  텔레포트는 정의상 이어지지 않는 이동이라, 거리가 작아도 그대로 채택해야 한다.
            if (allClose && statusMatches && teleportedThisBatch.Count == 0)
            {
                lastReconciledTick = anchorTick;
                pendingSnaps.Clear();
                if (replayFrom is long from)
                {
                    ReplayOnly(from, currentTick, deltaTime);
                }
                return;
            }

            // 게이트를 통과했다 = 실제로 되돌린다. 여기서 세야 "스킵"과 "보정"이 정확히 갈린다.
            reconciliationStats.RecordCorrection();
            // 이 배치(anchorTick)는 여기서부터 끝까지 확정 처리된다(아래에서 무조건 권위 값을 덮음) —
            // 이후 같은 틱 스냅이 중복 도착해도 AddServerSnap이 걸러낸다.
            lastReconciledTick = anchorTick;

            foreach (var pair in pendingSnaps)
            {
                var target = entityRegistry.Get(pair.Key);
                if (target == null)
                {
                    continue;
                }
                preCorrectionPositions[pair.Key] =
                    GameFramework.World.EntityMotionExtensions.GetPosition(target).ToNumerics();
            }

            // 예측 상태로 되돌린다(위치·속도·게임 상태 전부). 기록이 없는 두 경우를 가른다:
            //  · 앵커가 내 첫 기록보다 과거 = 내가 아직 매치에 없던 틱. 되돌릴 게 없을 뿐 재생은 정상으로 한다.
            //  · 그 외 = 살았던 틱인데 밀려남. 그때 상태를 알 수 없어 재생은 생략한다(권위 위치는 아래서 적용).
            bool restored = world.LoadState(anchorTick);
            bool tooOld = !restored
                && (world.FirstSavedTick is not long first || anchorTick >= first);

            // 권위 값을 배치의 각 엔티티에 덮는다 — 서버가 진실인 축(위치·회전·속도·외력·게임 고유분).
            foreach (var pair in pendingSnaps)
            {
                var target = entityRegistry.Get(pair.Key);
                if (target == null)
                {
                    continue;
                }
                EntitySnap snap = pair.Value;
                AuthoritativeSnap.ApplyMotion(target, snap);

                var motionContributions = target.Get<MotionContributions>();
                if (motionContributions != null)
                {
                    motionContributions.Items.Clear();
                    motionContributions.Items.AddRange(snap.contributions);
                }

                correction.ApplyAuthoritative(target, snap, deltaTime);

                // World에 쓴 포즈를 MotionBridge가 rb에 밀고, PhysX가 새 포즈를 보도록 수동
                // SyncTransforms(autoSyncTransforms=false).
                motionBridge.PushMotion(target);
            }
            Physics.SyncTransforms();

            // 앵커 틱 저장본도 서버 값으로 바꿔 둔다 — 뒤에 이 틱부터 되감는 요청이 보정 전 예측값을 불러오지 않게.
            if (restored)
            {
                world.SaveState(anchorTick);
            }

            if (tooOld || currentTick - anchorTick > MaxReplayTicks)
            {
                NotifyRenderCorrections(entityId, deltaTime);
                pendingSnaps.Clear();
                return;
            }

            // 재생: 이미 예측했던 과거 틱(anchor+1 ~ currentTick-1)을 이동+물리로 재구성.
            // 내 입력은 inputHistory에서, 남의 입력은 서버가 되뿌려 준 것에서 꺼내 매 틱 다시
            // 먹인다 — 라이브와 재생이 같은 입력을 봐야 같은 답이 나온다. 남의 입력이 늦게
            // 도착하면 바로 이 재생이 그 구간을 정확한 궤적으로 고쳐 준다.
            var inputBuffer = worldEntity.Get<InputBuffer>();   // 입력 버퍼 (WorldEventBuffer 아님 — 이름 구분)
            if (inputBuffer == null)
            {
                NotifyRenderCorrections(entityId, deltaTime);
                pendingSnaps.Clear();
                return;
            }
            pendingSnaps.TryGetValue(entityId, out var settledBy);
            Replay(anchorTick, currentTick, deltaTime, inputBuffer, settledBy);

            NotifyRenderCorrections(entityId, deltaTime);
            pendingSnaps.Clear();
        }

        // 하드 보정으로 시뮬 위치가 튄 것을 렌더 스무더에 알린다. 스무더가 보이는 위치를
        // (보정 전 예측 → 보정 후 권위)만큼 부드럽게 흡수한다(시뮬 무영향). 크기별 스냅/무시는 스무더가 판단.
        // 권위 값을 덮은 뒤 빠져나가는 길은 재생을 하든 말든 전부 이걸 부른다 — 안 부르면 화면이 순간이동한다.
        private void NotifyRenderCorrections(string entityId, float deltaTime)
        {
            foreach (var pair in preCorrectionPositions)
            {
                if (actorRegistry.TryGet(pair.Key, out var actor) == false)
                {
                    continue;
                }
                var target = entityRegistry.Get(pair.Key);
                if (target == null)
                {
                    continue;
                }
                var after = GameFramework.World.EntityMotionExtensions.GetPosition(target).ToNumerics();
                if (pair.Key == entityId)
                {
                    // [진단용 임시] 보정이 지금 화면의 내 새를 얼마나 옮겼나 = 눈에 보이는 튐(spec 2026-12-14 §9 측정).
                    // [ReconSpike]는 앵커 틱의 예측 오차라, 그 틱에 서버가 아직 모르는 날갯짓이 있으면 2단계에서도 크게 찍힌다.
                    float moved = System.Numerics.Vector3.Distance(pair.Value, after);
                    if (moved > 0.02f)
                    {
                        Debug.LogWarning($"[ReconMove] moved={moved:F3} dy={after.Y - pair.Value.Y:F3}");
                    }
                }
                if (pair.Key != entityId)
                {
                    // [진단용 임시] 되감기 재생이 "지금 화면 자리"를 얼마나 옮겼나 = 눈에 보이는 튐.
                    // 앵커 틱의 오차와는 다른 값이다 — 거긴 입력이 다 도착해 늘 0에 가깝다.
                    RemoteSyncProbe.Corrected(pair.Key, System.Numerics.Vector3.Distance(pair.Value, after));
                }
                actor.GetComponent<PredictedEntityInterpolator>()?.OnCorrection(
                    pair.Value, after,
                    GameFramework.World.EntityMotionExtensions.GetVelocity(target).ToNumerics(),
                    deltaTime,
                    teleportedThisBatch.Contains(pair.Key));
            }
        }

        // 이미 예측했던 과거 틱(anchor+1 ~ currentTick-1)을 이동+물리로 재구성.
        // 내 입력은 inputHistory에서, 남의 입력은 서버가 되뿌려 준 것에서 꺼내 매 틱 다시
        // 먹인다 — 라이브와 재생이 같은 입력을 봐야 같은 답이 나온다.
        //
        // settledBy = 이 되감기의 근거인 내 서버 스냅. 거기 "결론 안 남"으로 나온 내 날갯짓·대시는 서버가 아직 모르는 것이라
        // 곧 늦게라도 받아 준다 — 앵커 앞에 눌렀어도 빼지 않고, 서버와 같은 규칙(가장 이른 틱·허용 틱 수·대체·무효)으로 다시 넣는다.
        // 스냅 없이 되감을 때(null)는 넣지 않는다 — 앞서 되감을 때 이미 넣어 저장본에 들어 있다.
        private void Replay(long anchorTick, long currentTick, float deltaTime, InputBuffer inputBuffer, EntitySnap settledBy = null)
        {
            //  비트를 실었다는 표시가 없는 스냅(옛 서버·창 꺼짐)은 0이 "아직 모름"이 아니다 — 넣지 않는다(1단계 동작).
            bool late = settledBy != null && settledBy.lateAcks && inputBuffer.LateOneShotWindow > 0
                && lateOneShots.NoteUnsettled(inputBuffer, anchorTick,
                OneShotHistory.Bits(inputHistory, anchorTick, c => c.Jump), settledBy.jumpSettledBits,
                OneShotHistory.Bits(inputHistory, anchorTick, c => c.Dash), settledBy.dashSettledBits);
            var readiness = late ? inputBuffer.Owner?.Get<OneShotReadiness>() : null;

            // 재생이 만든 연출 이벤트(cue 등)는 이미 라이브 때 방출됐으므로 버린다.
            using (worldEventBuffer.Suppress())
            {
                for (long t = anchorTick + 1; t < currentTick; t++)
                {
                    inputBuffer.Current = inputHistory.TryGet(t, out var recorded) ? recorded : null;
                    if (late)
                    {
                        ResolveLateOneShots(inputBuffer, t, readiness);
                    }
                    remoteInput.ApplyAll(t);

                    // 재생 = 라이브와 같은 단일 진입점. 입력에 실린 발동도 월드가 알아서 한다.
                    world.Tick(t, deltaTime);

                    // 보정값으로 다시 보관한다(다음 비교·재생이 낡은 값을 안 보도록).
                    world.SaveState(t);
                }
            }
        }

        // 입력 기록이 없는 틱도 결론은 내야 한다(서버는 그 틱을 메운 커맨드로 결론 낸다). 빈 커맨드로 내고, 누르지 않았으면 원래대로 비운다.
        // 누를 때는 사본을 켠다 — 입력 기록의 커맨드는 고치지 않는다.
        private void ResolveLateOneShots(InputBuffer inputBuffer, long tick, OneShotReadiness readiness)
        {
            InputCommand blank = null;
            if (inputBuffer.Current == null)
            {
                blank = new InputCommand();
                inputBuffer.Current = blank;
            }
            lateOneShots.Resolve(inputBuffer, tick, readiness);
            if (blank != null && ReferenceEquals(inputBuffer.Current, blank))
            {
                inputBuffer.Current = null;
            }
        }

        // 서버 스냅 없이 내 예측 상태로 되감아 다시 계산한다(서버가 아니라 늦게 안 사실 때문이라 보정 횟수로 세지 않는다).
        // 되감을 상태가 없거나 너무 멀면 하지 않는다 — 서버 결과가 고친다.
        private void ReplayOnly(long anchorTick, long currentTick, float deltaTime)
        {
            string entityId = playerContext.entityId;
            var worldEntity = entityId != null ? entityRegistry.Get(entityId) : null;
            var inputBuffer = worldEntity?.Get<InputBuffer>();
            if (inputBuffer == null || anchorTick < lastReconciledTick
                || anchorTick >= currentTick - 1 || currentTick - anchorTick > MaxReplayTicks)
            {
                return;
            }

            preCorrectionPositions.Clear();
            foreach (var entity in entityRegistry.All)
            {
                if (entity.Has<GameFramework.World.Simulated>())
                {
                    preCorrectionPositions[entity.Id] = GameFramework.World.EntityMotionExtensions.GetPosition(entity).ToNumerics();
                }
            }

            if (world.LoadState(anchorTick) == false)
            {
                return;
            }
            foreach (var entity in entityRegistry.All)
            {
                if (entity.Has<GameFramework.World.Simulated>())
                {
                    motionBridge.PushMotion(entity);
                }
            }
            Physics.SyncTransforms();

            teleportedThisBatch.Clear();
            Replay(anchorTick, currentTick, deltaTime, inputBuffer);
            NotifyRenderCorrections(entityId, deltaTime);
        }

        /// <summary>주어진 위치 반경 <see cref="NearRadius"/> 안에 나 말고 캐릭터가 있나(몸싸움 근접도).</summary>
        private bool IsNearOtherCharacter(long anchorTick, string selfId, System.Numerics.Vector3 selfPosition)
        {
            // selfPosition은 anchorTick 시점의 예측 위치다 — 상대도 같은 틱 위치로 봐야 "그때 옆에
            // 있었나"가 맞다. 상대를 "지금" 위치로 보면, 오차가 가장 크게 벌어지는(=이 지표가 정작
            // 설명해야 할) 렉 스파이크 구간일수록 그 사이 상대가 멀리 움직여 근접 라벨이 틀어진다.
            foreach (var other in entityRegistry.All)
            {
                if (other.Id == selfId)
                {
                    continue;
                }
                if (other.Get<EntityKind>()?.Kind != EntityType.Character)
                {
                    continue;
                }
                // anchorTick 기록이 없으면(막 스폰됐거나 보관 창을 벗어난 오래된 앵커) 지금 위치로
                // 대신한다 — 라벨을 아예 안 매기는 것보다, 어긋난 순간을 표시라도 하는 쪽이 낫다.
                var otherPosition = world.TryGetSavedMotion(anchorTick, other.Id, out var motion)
                    ? motion.Position
                    : GameFramework.World.EntityMotionExtensions.GetPosition(other).ToNumerics();
                if (System.Numerics.Vector3.DistanceSquared(selfPosition, otherPosition) < NearRadiusSquared)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
