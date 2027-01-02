using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 사대 한 줄 코스의 카메라. 투석기는 평소 내 캐릭터 뒤 3인칭, 활을 당기는 동안만 눈 앞 1인칭으로 들어간다.
    /// 절벽 양궁은 쏠 때까지 늘 1인칭이고, 쏘고 나면 과녁을 크게 바라보며 남의 화살까지 본다. 그다음 바다 쪽으로
    /// 물러나 모두의 얼굴과 발판을 담고, 누가 떨어지면 바다까지 한 번 더 물러난다. 세트 맵은 세 발을 다 쏘면 제 과녁을 잠깐 본 뒤
    /// 넓어져 옆 레인을 구경하고, 결과에서 아슬아슬하게 버틴 한 명에게 다가간다. 조준은 카메라의 각도만 읽으므로(위치 아님) 3인칭이어도
    /// 조준 감각은 그대로다. 내 몸의 리액션(튕김)은 카메라 중심에서 빼서 시야가 출렁이지 않게 한다.
    /// <para>리액션을 얹은 뒤(2900)·카메라가 그리기 전(3000)에 돈다 — <see cref="ArcheryShootOffCameraRigDriver"/>.</para>
    /// </summary>
    public class ArcheryShootOffCameraRig : IStartable, System.IDisposable
    {
        public const float BlendSeconds = 0.25f;
        public const float ThirdPersonDistance = 3f;
        public const float ThirdPersonRaise = 0.8f;
        private readonly ArcheryCourse course;
        private readonly CameraController cameraController;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly IPlayerContext playerContext;
        private readonly ArcheryShootOffReactionView reactionView;
        private readonly ArcheryPlankBoard board;
        private readonly ArcheryWorld world;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly ArcheryFeelSettings feel;
        private readonly ArcheryTargetClock targetClock;

        private ArcheryShootOffCameraRigDriver driver;
        private float blend;
        private float wide = 1f;
        private float sea;
        private float movedBack;
        /// <summary>1인칭 자리(눈 조금 앞)에서 뒤통수 머리카락까지 다 빠져나오는 거리(m).</summary>
        private const float HeadDepth = 1.2f;
        private float look;
        private float lookFov;
        private Vector3 lookAt;
        private float focus;
        private Vector3 focusSeat;
        private float focusCount = 1f;
        private int doneRound = -1;
        private float doneAt;
        private const float FocusSeconds = 0.28f;
        /// <summary>세 발을 다 쏘고 제 과녁을 보는 시간(화살이 날아가는 시간 포함), 그 뒤 옆 레인까지 넓히는 시간.</summary>
        private const float OwnTargetSeconds = 1.3f;
        private const float SpreadSeconds = 0.5f;
        private readonly List<ArcheryTarget> targets = new List<ArcheryTarget>();
        private float firstPersonDistance = float.NaN;

        public ArcheryShootOffCameraRig(ArcheryCourse course, CameraController cameraController,
                                        GameFramework.World.EntityRegistry entityRegistry,
                                        IPlayerContext playerContext, ArcheryShootOffReactionView reactionView,
                                        ArcheryPlankBoard board,
                                        ArcheryWorld world, GameFramework.Runner.IRunner runner,
                                        ArcheryFeelSettings feel, ArcheryTargetClock targetClock)
        {
            this.targetClock = targetClock;
            this.feel = feel;
            lookFov = feel.drawnFov;
            this.course = course;
            this.cameraController = cameraController;
            this.entityRegistry = entityRegistry;
            this.playerContext = playerContext;
            this.reactionView = reactionView;
            this.board = board;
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
        /// 바다 쪽에서 모두의 얼굴과 발판을 담는 자리. 사람이 많을수록 물러나고, <paramref name="sea"/>(0→1)만큼 아래로
        /// 바다까지 넓혀 담는다. <paramref name="top"/>과 <paramref name="bottom"/>은 담을 위아래 끝(시안 치수). 화각 <paramref name="fov"/>, 화면 가로세로 비 <paramref name="aspect"/>에 맞춘다.
        /// </summary>
        public static Pose StagePose(Vector3 center, Vector3 forward, float count, float sea, float fov, float aspect,
                                     float top = 4.4f, float bottom = -1.3f)
        {
            forward.y = 0f;
            forward = forward.sqrMagnitude > 1e-8f ? forward.normalized : Vector3.forward;
            const float k = ArcheryCliff.Scale;
            float tan = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            top *= k;
            bottom = bottom * k + (ArcheryCliff.SeaLevel - 0.1f * k) * sea;
            float width = count * ArcheryShootOffSeats.SpacingMeters + 0.5f * k;
            float back = Mathf.Max(width * 0.5f / (tan * Mathf.Max(0.1f, aspect)), (top - bottom) * 0.5f / tan) + 0.8f * k;
            float middle = (top + bottom) * 0.5f;
            Vector3 at = center - forward * back + Vector3.up * (middle + back * 0.13f);
            return new Pose(at, Quaternion.LookRotation(center + Vector3.up * middle - at));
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
        public float BowUp => course.IsShootOff ? (look <= 0f && wide <= 0f ? 1f : 0f) : blend;

        /// <summary>절벽 양궁: 내 화살을 쏘고 과녁을 바라보며 기다리는 정도(0~1).</summary>
        public float Look => course.IsShootOff ? look : 0f;

        public float LookFov => lookFov;

        /// <summary>결과를 보는 넓은 화면에 얼마나 가 있나(0~1).</summary>
        public float Wide => course.IsShootOff ? wide : 0f;

        /// <summary>사람들을 보는 중인가.</summary>
        public bool OnStage => Wide > 0.5f;

        /// <summary>한 발 맵은 사람들 바로 뒤에 큰 과녁이 겹쳐 이때 치운다. 세트 맵은 레인이 나뉘어 있어 누가 잘 쐈는지 그대로 보인다.</summary>
        public bool HidesTarget => OnStage && course.IsSetLanes == false;

        /// <summary>카메라가 내 머리 둘레를 지나는 중인가. 이때 내 몸을 그리면 머리카락 속이 보인다.</summary>
        public bool InsideMyHead => course.IsShootOff && movedBack < HeadDepth;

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
                board.Refresh(Time.time);
                StepLook(drawing);
                ApplyWide(drawing);
            }
        }

        private void ApplyWide(bool drawing)
        {
            bool goal = drawing == false && WantsWide();
            wide = Mathf.MoveTowards(wide, goal ? 1f : 0f, Time.deltaTime / (course.IsSetLanes ? feel.setWideSeconds : feel.wideSeconds));
            var lane = course.SharedLane;
            if (lane.HasValue)
            {
                bool wantsSea = board.IsDecided ? board.AnyOut : board.ShowsSea;
                sea = Mathf.MoveTowards(sea, wantsSea ? 1f : 0f, Time.deltaTime / feel.seaSeconds);
                var camera = cameraController.MainCamera;
                Pose result = StagePose(lane.Value.ShooterPosition, lane.Value.Forward, board.RosterCount, Ease(sea), feel.stageFov,
                                        camera != null ? camera.aspect : 16f / 9f);
                //  아슬아슬하게 버틴 한 명이나 마주 보는 둘에게 다가갔다가 물러난다.
                bool close = TryFocus(ref focusSeat, ref focusCount);
                focus = Mathf.MoveTowards(focus, close ? 1f : 0f, Time.deltaTime / FocusSeconds);
                if (focus > 0f)
                {
                    Pose near = StagePose(focusSeat, lane.Value.Forward, focusCount, 0f, feel.stageFov, camera != null ? camera.aspect : 16f / 9f, 3.1f, -0.9f);
                    float k = Ease(focus);
                    result = new Pose(Vector3.Lerp(result.position, near.position, k), Quaternion.Slerp(result.rotation, near.rotation, k));
                }
                float w = Ease(wide);
                movedBack = cameraController.Target == null ? 0f : w * Vector3.Distance(result.position, cameraController.Target.position);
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

        //  비출 것이 없으면 있던 자리에서 물러나도록 값을 그대로 둔다.
        private bool TryFocus(ref Vector3 seat, ref float count)
        {
            if (board.OnStar && reactionView.TryGetSeat(board.Star, out var star))
            {
                seat = star;
                count = 1f;
                return true;
            }
            if (board.OnDuel == false)
            {
                return false;
            }
            Vector3 first = default, last = default;
            int found = 0;
            foreach (var id in board.Ids)
            {
                if (board.IsOut(id) || reactionView.TryGetSeat(id, out var at) == false) { continue; }
                last = at;
                if (found++ == 0) { first = at; }
            }
            if (found == 0)
            {
                return false;
            }
            seat = (first + last) * 0.5f;
            count = Vector3.Distance(first, last) / ArcheryShootOffSeats.SpacingMeters + 1f;
            return true;
        }

        //  내 화살을 쏘고 나면 과녁을 크게 본다 — 내 화살이 어디 꽂혔고 남들이 어디 꽂는지가 다음 볼거리다.
        private void StepLook(bool drawing)
        {
            bool goal = drawing == false && TryLookTarget();
            if (wide >= 1f)
            {
                //  다른 화면에 가려 안 보일 때 내려놓는다 — 다음 라운드는 내 조준에서 시작한다. 떨어진 사람은 계속 구경한다.
                look = goal && board.IsOut(playerContext.entityId) ? 1f : 0f;
                return;
            }
            look = Mathf.MoveTowards(look, goal || wide > 0f && look > 0f ? 1f : 0f, Time.deltaTime / feel.lookSeconds);
        }

        /// <summary>과녁이 바뀐 지 <paramref name="age"/>초일 때 새 과녁 쪽으로 얼마나 옮겨 갔나(0~1).</summary>
        public static float Settled(float age, float seconds) => seconds <= 0f ? 1f : Ease(Mathf.Clamp01(age / seconds));

        private int lookRound = -1;
        private Vector3 turnFrom;
        private float turnFromFov, turnAge;

        private bool TryLookTarget()
        {
            if (TryRenderTick(out double renderTick, out double interval) == false)
            {
                return false;
            }
            long tick = (long)System.Math.Floor(renderTick);
            long start = world.GameplayStartTick;
            bool watching = board.IsOut(playerContext.entityId);
            int round = watching ? ArcheryTargetView.DrawnStep(course, tick, start, OnStage) : course.IndexAt(tick, start);
            if (round < 0 || round >= course.StepCount || (watching == false && (course.SeatRoundAt(tick, start) != round || board.HasSeen(round))))
            {
                return false;
            }
            if (watching == false)
            {
                var quiver = entityRegistry.Get(playerContext.entityId)?.Get<ArcheryQuiver>();
                if (quiver == null || quiver.RefilledWave != round || quiver.Remaining > 0)
                {
                    return false;
                }
            }
            course.Fill(targets, round, start);
            if (targets.Count == 0)
            {
                return false;
            }
            Vector3 at = ArcheryTargetMotion.PositionAt(targets[0], targetClock.At(round, renderTick), (float)interval);
            float halfHeight = targets[0].Radius * feel.lookMargin;
            if (course.IsSetLanes && TryFrameLanes(round, watching, renderTick, (float)interval, ref at, ref halfHeight) == false)
            {
                return false;
            }
            float fov = ArcheryAimView.FovFor(halfHeight, course.StandDistanceAt(round));
            //  구경하는 사람은 계속 과녁을 보고 있다 — 다음 과녁으로 바뀔 때 화면이 튀지 않게 옮겨 간다.
            if (round != lookRound)
            {
                turnFrom = lookAt;
                turnFromFov = lookFov;
                turnAge = look > 0f && lookRound >= 0 ? 0f : feel.lookSeconds;
                lookRound = round;
            }
            else
            {
                turnAge += Time.deltaTime;
            }
            float turned = Settled(turnAge, feel.lookSeconds);
            lookAt = Vector3.Lerp(turnFrom, at, turned);
            lookFov = Mathf.Lerp(turnFromFov, fov, turned);
            return true;
        }

        //  세트 맵: 쏘는 사람은 제 과녁을 보다가 옆 레인까지, 떨어진 사람은 남은 과녁을 모두 담는다.
        private bool TryFrameLanes(int round, bool watching, double renderTick, float interval, ref Vector3 at, ref float halfHeight)
        {
            float aspect = cameraController.MainCamera != null ? cameraController.MainCamera.aspect : 16f / 9f;
            int mySeat = ArcheryLanes.SeatOf(entityRegistry, playerContext.entityId);
            Vector3 first = default, last = default;
            int count = 0;
            foreach (var target in targets)
            {
                string owner = watching ? ArcheryLanes.OwnerOf(entityRegistry, board.Ids, target.SlotIndex) : null;
                if (watching ? owner == null || board.IsOut(owner) : target.SlotIndex != mySeat)
                {
                    continue;
                }
                last = ArcheryTargetMotion.PositionAt(target, targetClock.At(round, renderTick), interval);
                if (count++ == 0) { first = last; }
            }
            if (count == 0)
            {
                return false;
            }
            at = (first + last) * 0.5f;
            if (watching)
            {
                float halfWidth = Vector3.Distance(first, last) * 0.5f + ArcheryShootOffSeats.LaneSpacingMeters * 0.6f;
                halfHeight = Mathf.Max(halfHeight, halfWidth / aspect);
                return true;
            }
            if (round != doneRound)
            {
                doneRound = round;
                doneAt = Time.time;
            }
            float spread = Settled(Time.time - doneAt - OwnTargetSeconds, SpreadSeconds);
            halfHeight = Mathf.Lerp(halfHeight, Mathf.Max(halfHeight, ArcheryShootOffSeats.LaneSpacingMeters * 1.6f / aspect), spread);
            return true;
        }

        private bool TryRenderTick(out double renderTick, out double interval)
        {
            interval = runner?.tickUpdater?.interval ?? 0d;
            renderTick = interval > 0d ? (runner.tickUpdater.elapsedTime - interval) / interval : 0d;
            return interval > 0d;
        }

        //  시작 전, 발판이 벌어지는 동안, 승부가 난 뒤에는 모두를 본다.
        private bool WantsWide()
        {
            if (board.IsDecided || board.OnStage || TryRenderTick(out double renderTick, out _) == false)
            {
                return true;
            }
            long start = world.GameplayStartTick;
            return start == long.MaxValue || renderTick < start - 40;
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
