using UnityEngine;

namespace LOP.UI
{
    /// <summary>
    /// 조작 패드의 커맨드. 터치 좌표 해석은 View가 하고, 여기서는 그 결과를 시점과 입력으로 넘긴다.
    /// <b>조준은 카메라가 보는 방향</b>이라 각도를 여기서 들고 있지 않다 — 매 프레임 카메라에서
    /// 읽어 입력에 싣는 일은 <see cref="LOP.ArcheryAimView"/>가 한다.
    /// </summary>
    public class ArcheryPadViewModel : IArcheryPadViewModel
    {
        private readonly PlayerInputManager input;
        private readonly CameraController cameraController;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly IPlayerContext playerContext;
        private readonly ArcheryImpactLog impactLog;
        private readonly ArcheryConfig config;
        private readonly ArcheryCourse course;
        private readonly ArcheryAimView aimView;
        private readonly ArcheryHaptics haptics;
        private readonly ArcheryShootOffCameraRig cameraRig;
        private readonly ArcheryFeelSettings feel;

        private readonly ArcheryBowControls controls;

        public ArcheryPadViewModel(
            PlayerInputManager input,
            CameraController cameraController,
            GameFramework.World.EntityRegistry entityRegistry,
            IPlayerContext playerContext,
            ArcheryImpactLog impactLog,
            ArcheryConfig config,
            ArcheryCourse course,
            ArcheryAimView aimView,
            ArcheryHaptics haptics,
            ArcheryShootOffCameraRig cameraRig,
            ArcheryFeelSettings feel)
        {
            this.feel = feel;
            this.input = input;
            this.cameraController = cameraController;
            this.entityRegistry = entityRegistry;
            this.playerContext = playerContext;
            this.impactLog = impactLog;
            this.config = config;
            this.course = course;
            this.aimView = aimView;
            this.haptics = haptics;
            this.cameraRig = cameraRig;
            controls = new ArcheryBowControls(input, cameraController, ReadDrawRatio, armed => haptics?.Released(armed, ArrowsLeft), feel: feel, ignorePressSlip: course.IsShootOff);
        }

        private float ReadDrawRatio()
        {
            var entity = entityRegistry.Get(playerContext.entityId);
            return entity?.Get<ArcheryAim>()?.DrawRatio ?? 0f;
        }

        /// <summary>활 버튼. 이미 쐈거나, 모두를 보는 동안과 바다에 빠진 뒤에는 쏠 수 없으니 치운다.</summary>
        public bool ShowBow => cameraRig.Wide < 0.5f && cameraRig.Look < 0.5f;

        /// <summary>지금이 쏘기 좋은 순간인가 — 조준점이 초록으로 알려 준다.</summary>
        public bool AimIsCalm => DrawArmed && ArcheryShake.IsCalm(aimView.MyHeldSeconds, config);

        public bool AimIsTired => BigReticle && Holding && AimIsCalm == false
            && aimView.MyHeldSeconds > config.ShakeFreeSeconds && ShakeRatio > feel.tiredRatio;

        public bool BigReticle => course.IsShootOff;

        /// <summary>절벽 양궁은 당기기 전에도 보인다 — 어디를 겨누고 있는지 알아야 과녁까지 끌어간다.</summary>
        public bool AimVisible => BigReticle ? ShowBow : DrawArmed;

        public float ReticleScale => BigReticle ? BigReticleScale(feel, Holding && aimView.MyHeldSeconds > 0f, ShakeRatio) : SmallReticleScale(DrawRatio);

        /// <summary>떨리는 만큼 벌어지고, 가라앉으면 조여든다.</summary>
        public static float BigReticleScale(ArcheryFeelSettings feel, bool holding, float shakeRatio)
            => holding ? feel.reticleCalmScale + feel.reticleShakeScale * Mathf.Clamp01(shakeRatio) : 1f;

        /// <summary>당길수록 조여든다.</summary>
        public static float SmallReticleScale(float drawRatio) => Mathf.Lerp(1.4f, 1f, drawRatio);

        //  지금 떨림이 가장 심할 때의 몇 배인가(0~1).
        private float ShakeRatio => config.ShakeMaxDegrees <= 0f ? 0f
            : ArcheryShake.AmplitudeDegrees(aimView.MyHeldSeconds, 1f, config) / config.ShakeMaxDegrees;

        /// <summary>점수·남은 화살 글자. 절벽 양궁은 한 발씩이고 점수 대신 남은 칸이 전부라 감춘다.</summary>
        public bool ShowScoreboard => course.IsShootOff == false;

        public ArcheryAimAccel.Strength AimAccel => controls.AimAccel;
        public string AimAccelLabel => controls.AimAccelLabel;
        public void CycleAimAccel() => controls.CycleAimAccel();
        public void PollKeyboard() => controls.PollKeyboard();
        public bool OverCancelButton => controls.OverCancelButton;
        public float DrawRatio => controls.DrawRatio;
        public bool DrawArmed => controls.DrawArmed;
        public ArcheryPointerRouter.Role PointerDown(int pointerId, ArcheryButtonLayout.Hit hit, float screenWidthInHeights, bool onCancelButton = false)
            => controls.PointerDown(pointerId, hit, screenWidthInHeights, onCancelButton);
        public bool MovesButton(int pointerId) => controls.MovesButton(pointerId);
        public void PointerMove(int pointerId, Vector2 deltaFraction, bool overCancelButton)
            => controls.PointerMove(pointerId, deltaFraction, overCancelButton);
        public void PointerUp(int pointerId) => controls.PointerUp(pointerId);
        public void PointerLost(int pointerId) => controls.PointerLost(pointerId);
        public void SetMove(Vector2 stick) => controls.SetMove(stick);
        public void ClearMove() => controls.ClearMove();
        public void FeedMove() => controls.FeedMove();
        public void AdvanceFingerClock(float unscaledDeltaSeconds) => controls.AdvanceFingerClock(unscaledDeltaSeconds);
        public void Tick(float deltaSeconds)
        {
            controls.CanDraw = ShowBow;
            controls.Tick(deltaSeconds);
        }
        public bool Holding => controls.Holding;
        public int BowPointerId => controls.BowPointerId;
        public bool CancelActive => controls.CancelActive;

        /// <summary>걷기 스틱을 보이나. 걷는 속도가 0인 코스(한 발 승부·투석기·원형)는 숨긴다 —
        /// 그 구석을 스틱이 가져가면 거기서 누른 손가락이 활을 못 든다.</summary>
        public bool ShowMoveStick => course.MoveSpeed > 0f;

        /// <summary>오른쪽 아무 데나 눌러 당기나. 절벽 양궁은 활 버튼만 — 오른쪽 위를 끌어 둘러볼 수 있어야 한다.</summary>
        public static bool RightSideDrawsFor(ArcheryCourseKind kind)
            => kind == ArcheryCourseKind.Catapult;

        public bool RightSideDraws => RightSideDrawsFor(config.CourseKind);

        public bool HidesBowHandle => RightSideDraws || course.IsShootOff;

        public float BowDiameter => course.IsShootOff ? feel.bowDiameter : ArcheryButtonLayout.BowDiameterOfHeight;
        public float BowHitSlack => course.IsShootOff ? feel.bowHitSlack : ArcheryButtonLayout.HitSlack;

        /// <summary>
        /// 지금 화면을 그리는 카메라. 화면이 "+10"을 맞은 자리에 띄우려면 월드→화면 투영이 필요하다.
        /// <b><c>Camera.main</c>을 쓰지 말 것</b> — 조준 카메라가 그 태그를 달고 있다는 보장이 없고,
        /// 빗나가면 팝업이 전부 화면 한가운데로 떨어져 "어디를 맞혔나"가 사라진다.
        /// </summary>
        public Camera Camera => cameraController.MainCamera;

        /// <summary>지금 자리에서 내가 쏜 것들. 화면이 기록판에 점으로 찍는다.</summary>
        public System.Collections.Generic.IReadOnlyList<ArcheryImpactLog.Shot> Impacts => impactLog.Shots;

        /// <summary>기록판이 모으고 있는 자리 번호. 바뀌면 화면이 점을 다시 그린다.</summary>
        public int ImpactWave => impactLog.Wave;

        /// <summary>
        /// 발당 점수 앞에 "+"를 붙이나. 한 발 승부에서 그 값은 <b>띠 점수</b>(1~10)이고 점수로 더해지지
        /// 않는다(라운드 순위 점수만 더한다) — "+10"으로 쓰면 10점을 얻은 것처럼 읽힌다.
        /// </summary>
        public string PointsPrefix => config.CourseKind.IsShootOff() ? "" : "+";

        /// <summary>맞은 자리에 띄우는 글.</summary>
        public string PopupText(int points) => "+" + points;

        /// <summary>착탄 기록판을 보이나. 한 발 승부는 결과 화면의 큰 과녁이, 투석기는 띠가 없어 숨긴다.</summary>
        public static bool ShowsImpactPlot(ArcheryCourseKind kind)
            => kind.IsShootOff() == false && kind != ArcheryCourseKind.Catapult;

        /// <summary>맞은 자리에 "+N"을 띄우나. 투석기는 HUD가 누가 맞혔는지까지("OO +3"), 절벽 양궁은 HUD가 "10점!"을 크게 띄우므로 끈다.</summary>
        public static bool ShowsHitPopups(ArcheryCourseKind kind)
            => kind != ArcheryCourseKind.Catapult && kind.IsShootOff() == false;

        public bool ShowImpactPlot => ShowsImpactPlot(config.CourseKind);

        public bool ShowHitPopups => ShowsHitPopups(config.CourseKind);

        /// <summary>
        /// 기록판에 그릴 점수 띠 — 바깥 비율과 점수의 짝, 중심에서 바깥 순서다.
        /// <b>과녁을 그리는 값과 같은 데이터</b>에서 나오므로 그림과 실제 채점이 갈라질 수 없다.
        /// </summary>
        public System.Collections.Generic.IReadOnlyList<ArcheryRingBand> Bands => config.Range.Kind.Bands;

        /// <summary>내가 지금까지 모은 점수. 서버 스냅샷이 채우는 값이라 <b>매 프레임 읽어</b> 쓴다.</summary>
        public int Score
        {
            get
            {
                var entity = entityRegistry.Get(playerContext.entityId);
                return entity?.Get<ArcheryScore>()?.Value ?? 0;
            }
        }

        /// <summary>남은 화살. <b>−1이면 무제한</b>(원형 맵)이라 화면이 아예 안 띄운다.</summary>
        public int ArrowsLeft
        {
            get
            {
                var entity = entityRegistry.Get(playerContext.entityId);
                var quiver = entity?.Get<ArcheryQuiver>();
                return quiver?.Remaining ?? -1;
            }
        }

        /// <summary>
        /// 손떨림이 얼마나 자랐나(0~1). 여유 시간 안이거나 손떨림이 없는 코스면 0. 당김 고리가 만작의
        /// 노란색을 이만큼 빨강 쪽으로 민다(<see cref="ArcheryDrawRing.ShakeLevel"/>).
        /// </summary>
        public float ShakeLevel => ArcheryDrawRing.ShakeLevel(aimView?.MyHeldSeconds ?? 0f, config);
    }
}
