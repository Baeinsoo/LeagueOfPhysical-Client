using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 사대 한 줄 코스의 카메라. 투석기는 평소 내 캐릭터 뒤 3인칭, 활을 당기는 동안만 눈 앞 1인칭으로 들어간다.
    /// 물풍선 양궁은 쏠 때까지 늘 1인칭이고, 쏘고 나면 과녁을 크게 바라보며 남들을 기다린다. 결과가 열리면 뒤로·위로
    /// 물러나 모두의 바늘을 담고, 누가 터지면 바다까지 한 번 더 물러난다. 조준은 카메라의 각도만 읽으므로(위치 아님) 3인칭이어도
    /// 조준 감각은 그대로다. 내 몸의 리액션(튕김)은 카메라 중심에서 빼서 시야가 출렁이지 않게 한다.
    /// <para>리액션을 얹은 뒤(2900)·카메라가 그리기 전(3000)에 돈다 — <see cref="ArcheryShootOffCameraRigDriver"/>.</para>
    /// </summary>
    public class ArcheryShootOffCameraRig : IStartable, System.IDisposable
    {
        public const float BlendSeconds = 0.25f;
        public const float ThirdPersonDistance = 3f;
        public const float ThirdPersonRaise = 0.8f;
        private const float LookSeconds = 0.35f;
        /// <summary>쏜 뒤 과녁을 바라볼 때 화면 반높이 = 과녁 반지름의 이만큼.</summary>
        private const float LookMargin = 1.75f;
        /// <summary>마지막 화살이 꽂힌 것을 보고 나서 물러난다. 첫 철컥(0.95초)까지는 다 물러나 있다.</summary>
        private const float ResultHoldSeconds = 0.4f;
        private const float WideSeconds = 0.45f;
        private const float WidePitch = 25f;
        private const float ClosePitch = 7f;
        private const float CloseBack = 10f;
        private const float SeaSeconds = 0.4f;
        private const float TenseSeconds = 0.35f;
        /// <summary>터진 뒤 이만큼은 바다를 본다 — 튜브를 타고 떠오르는 것까지.</summary>
        private const float SeaHoldSeconds = 2.2f;

        private readonly ArcheryCourse course;
        private readonly CameraController cameraController;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly IPlayerContext playerContext;
        private readonly ArcheryShootOffReactionView reactionView;
        private readonly ArcheryNeedleBoard board;
        private readonly ArcheryShootOffResultTracker resultTracker;
        private readonly ArcheryWorld world;
        private readonly GameFramework.Runner.IRunner runner;

        private ArcheryShootOffCameraRigDriver driver;
        private float blend;
        private float wide = 1f;
        private float sea = 1f;
        private float look;
        private float lookFov = ArcheryAimView.ShootOffDrawnFov;
        private Vector3 lookAt;
        private readonly List<ArcheryTarget> targets = new List<ArcheryTarget>();
        private float tense;
        private float tenseX;
        private float firstPersonDistance = float.NaN;

        public ArcheryShootOffCameraRig(ArcheryCourse course, CameraController cameraController,
                                        GameFramework.World.EntityRegistry entityRegistry,
                                        IPlayerContext playerContext, ArcheryShootOffReactionView reactionView,
                                        ArcheryNeedleBoard board, ArcheryShootOffResultTracker resultTracker,
                                        ArcheryWorld world, GameFramework.Runner.IRunner runner)
        {
            this.course = course;
            this.cameraController = cameraController;
            this.entityRegistry = entityRegistry;
            this.playerContext = playerContext;
            this.reactionView = reactionView;
            this.board = board;
            this.resultTracker = resultTracker;
            this.world = world;
            this.runner = runner;
        }

        /// <summary>0 = 3인칭, 1 = 1인칭. 당기는 동안 1로, 아니면 0으로 <see cref="BlendSeconds"/>에 걸쳐 간다.</summary>
        public static float StepBlend(float current, bool drawing, float deltaTime)
            => Mathf.MoveTowards(current, drawing ? 1f : 0f, deltaTime / BlendSeconds);

        public static float DistanceAt(float blend, float firstPersonDistance)
            => Mathf.Lerp(ThirdPersonDistance, firstPersonDistance, Ease(blend));

        public static float RaiseAt(float blend) => Mathf.Lerp(ThirdPersonRaise, 0f, Ease(blend));

        /// <summary>
        /// 바늘이 내려오는 동안의 자리(화각 40도) — 모두의 온몸과 머리 위가 여유 있게 들어온다. 바늘이 닿은 사람이 있으면
        /// (<paramref name="tense"/> 0→1) 그 사람 쪽(<paramref name="tenseX"/>, 가운데에서 오른쪽으로 m)으로 스윽 다가간다.
        /// </summary>
        public static Pose ClosePose(Vector3 center, Vector3 forward, int count, float tense, float tenseX)
        {
            forward.y = 0f;
            forward = forward.sqrMagnitude > 1e-8f ? forward.normalized : Vector3.forward;
            float half = Mathf.Max(0f, (count - 1) * 0.5f * ArcheryShootOffSeats.SpacingMeters);
            float back = Mathf.Max(CloseBack, (half + 1.4f) / 0.6f) * Mathf.Lerp(1f, 0.8f, tense);
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 at = center - forward * back + right * (tenseX * 0.75f * tense)
                         + Vector3.up * (2.35f + back * Mathf.Tan(ClosePitch * Mathf.Deg2Rad));
            return new Pose(at, Quaternion.LookRotation(forward) * Quaternion.Euler(ClosePitch, 0f, 0f));
        }

        /// <summary>바다까지 한 화면에 드는 자리 — 사대 뒤 바다 위에서 과녁 쪽을 내려다본다. 사람이 많을수록 더 물러난다.</summary>
        public static Pose WidePose(Vector3 center, Vector3 forward, int count)
        {
            forward.y = 0f;
            forward = forward.sqrMagnitude > 1e-8f ? forward.normalized : Vector3.forward;
            float half = Mathf.Max(0f, (count - 1) * 0.5f * ArcheryShootOffSeats.SpacingMeters);
            Vector3 at = center - forward * (9f + 0.5f * half) + Vector3.up * (4.9f + 0.3f * half);
            return new Pose(at, Quaternion.LookRotation(forward) * Quaternion.Euler(WidePitch, 0f, 0f));
        }

        private static float Ease(float x) => x * x * (3f - 2f * x);

        public void Start()
        {
            driver = new GameObject(nameof(ArcheryShootOffCameraRigDriver)).AddComponent<ArcheryShootOffCameraRigDriver>();
            driver.Rig = this;
        }

        public void Dispose()
        {
            if (driver != null)
            {
                driver.Rig = null;
                Object.Destroy(driver.gameObject);
                driver = null;
            }
            if (cameraController != null)
            {
                cameraController.DistanceOverride = null;
                cameraController.PivotOffset = Vector3.zero;
                cameraController.ShotWeight = 0f;
            }
        }

        /// <summary>화면 속 활이 얼마나 올라와 있나(0~1).</summary>
        public float BowUp => course.IsShootOff ? (1f - look) * (1f - wide) : blend;

        /// <summary>물풍선 양궁: 내 화살을 쏘고 과녁을 바라보며 기다리는 정도(0~1).</summary>
        public float Look => course.IsShootOff ? look : 0f;

        public float LookFov => lookFov;

        /// <summary>결과를 보는 넓은 화면에 얼마나 가 있나(0~1).</summary>
        public float Wide => course.IsShootOff ? wide : 0f;

        /// <summary>그 넓은 화면이 바다까지 물러나 있나(0~1).</summary>
        public float Sea => Wide * sea;

        /// <summary>모두의 바늘을 가까이 보는 중인가. 바로 뒤에 겹치는 큰 과녁과 꽂힌 화살은 이때 치운다(결과 과녁은 화면 왼쪽 위에 따로 있다).</summary>
        public bool FocusOnNeedles => Wide > 0.5f && sea < 0.5f;

        /// <summary>카메라가 내 머리 둘레를 지나는 중인가. 이때 내 몸을 그리면 머리카락 속이 보인다.</summary>
        public bool InsideMyHead => course.IsShootOff && wide < 0.3f;

        /// <summary>결과 화면이 바늘 쪽(0)인지 바다 쪽(1)인지. 넓은 화면에 있는지와 무관하다.</summary>
        public float Sea01 => sea;

        public void Apply()
        {
            if (course.UsesSharedLane == false || cameraController == null)
            {
                return;
            }
            if (float.IsNaN(firstPersonDistance))
            {
                firstPersonDistance = cameraController.Distance;   // 씬에 맞춰 둔 1인칭 거리(눈 앞)
            }

            var aim = MyAim();
            bool drawing = aim != null && aim.Drawing;
            blend = course.IsShootOff ? 1f : StepBlend(blend, drawing, Time.deltaTime);
            cameraController.DistanceOverride = DistanceAt(blend, firstPersonDistance);
            cameraController.PivotOffset = Vector3.up * RaiseAt(blend) - reactionView.LocalOffset;
            if (course.IsShootOff)
            {
                StepLook(drawing);
                ApplyWide(drawing);
            }
        }

        private void ApplyWide(bool drawing)
        {
            bool goal = drawing == false && WantsWide();
            wide = Mathf.MoveTowards(wide, goal ? 1f : 0f, Time.deltaTime / WideSeconds);
            var lane = course.SharedLane;
            if (lane.HasValue)
            {
                sea = Mathf.MoveTowards(sea, WantsSea() ? 1f : 0f, Time.deltaTime / SeaSeconds);
                bool touching = board.TryGetOnlyTouching(out string who);
                tense = Mathf.MoveTowards(tense, touching ? 1f : 0f, Time.deltaTime / TenseSeconds);
                Vector3 center = lane.Value.ShooterPosition;
                Vector3 forward = lane.Value.Forward;
                if (touching)
                {
                    var body = entityRegistry.Get(who)?.Get<GameFramework.World.Transform>();
                    tenseX = body == null ? 0f
                        : Vector3.Dot(new Vector3(body.Position.X, 0f, body.Position.Z) - new Vector3(center.x, 0f, center.z),
                                      Vector3.Cross(Vector3.up, forward).normalized);
                }
                Pose close = ClosePose(center, forward, board.RosterCount, Ease(tense), tenseX);
                Pose far = WidePose(center, forward, board.RosterCount);
                float k = Ease(sea);
                var result = new Pose(Vector3.Lerp(close.position, far.position, k),
                                      Quaternion.Slerp(close.rotation, far.rotation, k));
                float w = Ease(wide);
                if (look <= 0f || cameraController.Target == null)
                {
                    cameraController.Shot = result;
                    cameraController.ShotWeight = w;
                    return;
                }
                Vector3 eye = cameraController.Target.position + Vector3.up * cameraController.PivotHeight + cameraController.PivotOffset;
                Vector3 toward = (lookAt - eye).normalized;
                cameraController.Shot = new Pose(Vector3.Lerp(eye - toward * firstPersonDistance, result.position, w),
                                                 Quaternion.Slerp(Quaternion.LookRotation(toward), result.rotation, w));
                cameraController.ShotWeight = Mathf.Max(Ease(look), w);
            }
        }

        //  내 화살을 쏘고 나면 과녁을 크게 본다 — 내 화살이 어디 꽂혔고 남들이 어디 꽂는지가 다음 볼거리다.
        private void StepLook(bool drawing)
        {
            if (wide >= 1f)
            {
                look = 0f;   // 결과 화면에 가려 안 보일 때 내려놓는다 — 다음 라운드는 내 조준에서 시작한다
                return;
            }
            bool goal = drawing == false && TryLookTarget();
            look = Mathf.MoveTowards(look, goal || wide > 0f && look > 0f ? 1f : 0f, Time.deltaTime / LookSeconds);
        }

        private bool TryLookTarget()
        {
            if (TryRenderTick(out double renderTick, out double interval) == false)
            {
                return false;
            }
            long tick = (long)System.Math.Floor(renderTick);
            long start = world.GameplayStartTick;
            int round = course.IndexAt(tick, start);
            if (round < 0 || round >= course.StepCount || course.SeatRoundAt(tick, start) != round)
            {
                return false;
            }
            var quiver = entityRegistry.Get(playerContext.entityId)?.Get<ArcheryQuiver>();
            if (quiver == null || quiver.RefilledWave != round || quiver.Remaining > 0)
            {
                return false;
            }
            course.Fill(targets, round, start);
            if (targets.Count == 0)
            {
                return false;
            }
            lookAt = ArcheryTargetMotion.PositionAt(targets[0], renderTick, (float)interval);
            lookFov = ArcheryAimView.FovFor(targets[0].Radius * LookMargin, course.StandDistanceAt(round));
            return true;
        }

        private bool TryRenderTick(out double renderTick, out double interval)
        {
            interval = runner?.tickUpdater?.interval ?? 0d;
            renderTick = interval > 0d ? (runner.tickUpdater.elapsedTime - interval) / interval : 0d;
            return interval > 0d;
        }

        //  바다는 볼 것이 있을 때만 — 누가 막 떨어졌거나, 내가 거기 떠 있거나, 판이 아직 시작 전일 때.
        private bool WantsSea()
        {
            if (board.IsDecided)
            {
                return board.Wipeout;
            }
            return world.GameplayStartTick == long.MaxValue || board.IsOut(playerContext.entityId)
                   || board.PoppedWithin(SeaHoldSeconds);
        }

        //  시작 전엔 무대를 보여 주고, 결과 동안과 승부가 난 뒤, 내가 떨어진 뒤엔 모두를 본다.
        private bool WantsWide()
        {
            if (board.IsDecided || board.IsOut(playerContext.entityId))
            {
                return true;
            }
            if (TryRenderTick(out double renderTick, out _) == false)
            {
                return true;
            }
            long start = world.GameplayStartTick;
            return start == long.MaxValue || renderTick < start - 40
                || (resultTracker.IsShowing(renderTick) && Time.time - resultTracker.OpenedAt >= ResultHoldSeconds);
        }

        private ArcheryAim MyAim()
        {
            string me = playerContext.entityId;
            foreach (var entity in entityRegistry.All)
            {
                if (entity.Id == me)
                {
                    return entity.Get<ArcheryAim>();
                }
            }
            return null;
        }
    }
}
