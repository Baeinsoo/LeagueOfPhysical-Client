using R3;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// Skydive 조작 화면. 왼쪽은 방향 스틱, 오른쪽은 자세 슬라이더 — 둘 다 <b>누른 자리가 중립</b>인
    /// 떠 있는 컨트롤이다(화면 가장자리에서 밀 여유가 없는 문제와 엄지를 눈으로 맞추는 문제를 함께 없앤다).
    /// ViewModel 커맨드로 넘기기만 하는 얇은 바인더다.
    /// </summary>
    public class SkydivePadView : UIView
    {
        // 스틱을 끝까지 민 것으로 치는 거리(px). 화면 크기와 무관한 고정값이라 손 크기 기준이다.
        internal const float StickRadius = 147f;
        internal const float SliderRadius = 200f;
        //  조작판 크기(USS와 같아야 한다). 레일 가운데가 누른 자리에 온다.
        //  크기는 여기 한 곳에서 정하고 뷰가 인라인으로 넣는다(USS엔 색·모양만).
        internal const float TrackWidth = 400f;
        internal const float TrackHeight = 190f;
        private const float RailTop = 150f;
        private const float RailHeight = 30f;
        internal const float RailCenterY = RailTop + RailHeight * 0.5f;
        internal const float HandleSize = 50f;
        private const float TickWidth = 5f;
        //  손잡이가 실제로 움직이는 거리 — 레일 반 − 손잡이 반. 끝까지 밀어도 레일 밖으로 안 나간다.
        //  미는 감도(SliderRadius)와 따로 둔다.
        internal const float HandleTravel = TrackWidth * 0.5f - HandleSize * 0.5f;

        private readonly SkydivePadViewModel _viewModel;

        private VisualElement _joystickBg;
        private VisualElement _joystickHandle;
        private VisualElement _postureTrack;
        private VisualElement _postureRail;
        private VisualElement _postureHandle;
        private VisualElement _glidePose;
        private readonly VisualElement[] _poseItems = new VisualElement[3];
        private readonly VisualElement[] _zones = new VisualElement[3];
        private float _slider;
        private bool _glideLocked;
        private bool _gliding;

        private static readonly string[] PoseNames = { "glide", "spread", "dive" };
        private static readonly SkydivePose[] Poses = { SkydivePose.Glide, SkydivePose.Spread, SkydivePose.Dive };
        //  흰 그림 아래 깔리는 그림자 — 밝은 하늘·모래 위에서 테두리를 살린다.
        private static readonly Color GlyphShadow = new Color(0.1f, 0.15f, 0.19f, 0.6f);
        private Label _noticeBand;
        private VisualElement _flash;
        private StaminaRingElement _ring;

        private int _stickPointer = -1;
        private Vector2 _stickOrigin;
        private Vector2 _stickAnchor;
        private float _stickMaxDrift;
        private int _sliderPointer = -1;
        private Vector2 _sliderOrigin;

        // 알림 띠: 2초 보이고 0.3초에 걸쳐 사라진다. 새 알림은 바로 교체하며 시간을 다시 센다.
        private const float NoticeVisible = 2.0f;
        private const float NoticeFade = 0.3f;
        private const float FlashSeconds = 0.35f;
        private const float FlashStart = 0.6f;
        private float _noticeAge = float.MaxValue;
        private float _flashAge = float.MaxValue;
        private float _blinkClock;
        private bool _wasWarning;

        private IVisualElementScheduledItem _tick;
        //  고리 자리는 몸(보간기)과 카메라(3000)가 이번 프레임에 다 움직인 뒤에 잡는다 — 패널 틱에서 잡으면 한 프레임 늦어 떨린다.
        private KnockbackLateUpdateDriver _ringDriver;
        private SpeedStreaksElement _speedLines;

        public SkydivePadView(SkydivePadViewModel viewModel)
        {
            _viewModel = viewModel;
        }

        public override UILayer Layer => UILayer.Window;

        public override void OnOpen()
        {
            base.OnOpen();

            _speedLines = new SpeedStreaksElement();
            _speedLines.StretchToParentSize();
            Root.Q<VisualElement>("speed-lines").Add(_speedLines);
            _joystickBg = Root.Q<VisualElement>("joystick-bg");
            _joystickHandle = Root.Q<VisualElement>("joystick-handle");
            _postureTrack = Root.Q<VisualElement>("posture-track");
            _postureRail = Root.Q<VisualElement>("posture-rail");
            _postureHandle = Root.Q<VisualElement>("posture-handle");
            _glidePose = Root.Q<VisualElement>("posture-pose-glide");
            for (int i = 0; i < Poses.Length; i++)
            {
                _poseItems[i] = Root.Q<VisualElement>("posture-pose-" + PoseNames[i]);
                _zones[i] = Root.Q<VisualElement>("posture-zone-" + PoseNames[i]);
                var glyph = new PostureGlyphElement { name = "posture-glyph-" + PoseNames[i], Pose = Poses[i], ShadowColor = GlyphShadow };
                glyph.AddToClassList("posture-glyph");
                Root.Q<VisualElement>("posture-halo-" + PoseNames[i]).Add(glyph);
            }
            var lockBadge = new LockBadgeElement { name = "posture-lock" };
            lockBadge.AddToClassList("posture-lock");
            _glidePose.Add(lockBadge);
            LayOutRail();
            _noticeBand = Root.Q<Label>("notice-band");
            _flash = Root.Q<VisualElement>("respawn-flash");

            _ring = new StaminaRingElement { name = "stamina-ring" };
            _ring.AddToClassList("stamina-ring");
            Root.Add(_ring);

            // 스틱은 누르기 전에는 감춰 둔다. 자세 슬라이더는 늘 보인다.
            Hide(_joystickBg);

            Root.Q<VisualElement>("camera-drag")
                .AddManipulator(new TouchZoneManipulator(_viewModel.CameraLook));

            var stickArea = Root.Q<VisualElement>("joystick-area");
            stickArea.RegisterCallback<PointerDownEvent>(OnStickDown);
            stickArea.RegisterCallback<PointerMoveEvent>(OnStickMove);
            stickArea.RegisterCallback<PointerUpEvent>(OnStickUp);
            stickArea.RegisterCallback<PointerCaptureOutEvent>(_ => ResetStick());

            var postureArea = Root.Q<VisualElement>("posture-area");
            postureArea.RegisterCallback<PointerDownEvent>(OnSliderDown);
            postureArea.RegisterCallback<PointerMoveEvent>(OnSliderMove);
            postureArea.RegisterCallback<PointerUpEvent>(OnSliderUp);
            postureArea.RegisterCallback<PointerCaptureOutEvent>(_ => ResetSlider());

            _viewModel.GlideLocked.Subscribe(locked => { _glideLocked = locked; ShowPose(); }).AddTo(Disposables);
            _viewModel.Gliding.Subscribe(on => { _gliding = on; ShowPose(); }).AddTo(Disposables);
            _viewModel.Notices.Subscribe(ShowNotice).AddTo(Disposables);
            _viewModel.Flash.Subscribe(_ => { _flashAge = 0f; _flash.style.opacity = FlashStart; }).AddTo(Disposables);

            // UIView는 MonoBehaviour가 아니라 Update가 없다 — 패널 스케줄러로 매 프레임 돈다.
            _tick = Root.schedule.Execute(_ => Tick()).Every(0);
            _ringDriver = KnockbackLateUpdateDriver.Create("SkydiveStaminaRingDriver", PlaceRing);
        }

        private void Tick()
        {
            _viewModel.Refresh(Time.deltaTime);
            Advance(Time.deltaTime);
            _speedLines.Strength = _viewModel.SpeedLines;
            _speedLines.Tick(Time.deltaTime);
            _viewModel.PollKeyboard();   // 방향키로 카메라

            // 스틱을 잡고 있는 동안은 키보드를 읽지 않는다 — 둘 다 밀면 나중 것이 앞의 것을 지운다.
            if (_stickPointer == -1)
            {
                _viewModel.MoveByKeyboard();
            }
        }

        private void ShowNotice(SkydiveNotice notice)
        {
            _noticeBand.text = notice.Text;
            _noticeAge = 0f;
            _noticeBand.style.opacity = 1f;
        }

        /// <summary>알림 띠·번쩍임·경고 깜박임의 시간을 흘린다. 매 프레임 한 번 불린다.</summary>
        internal void Advance(float dt)
        {
            if (_noticeAge < NoticeVisible + NoticeFade)
            {
                _noticeAge += dt;
                float fade = _noticeAge <= NoticeVisible ? 1f : 1f - (_noticeAge - NoticeVisible) / NoticeFade;
                _noticeBand.style.opacity = Mathf.Clamp01(fade);
            }

            if (_flashAge < FlashSeconds)
            {
                _flashAge += dt;
                _flash.style.opacity = Mathf.Clamp01(FlashStart * (1f - _flashAge / FlashSeconds));
            }

            _blinkClock += dt;
        }

        //  켜는 것은 실제 자세다 — 왼쪽으로 밀어도 시뮬이 안 폈으면(탈진·발판 위·기절) 낙하.
        //  손잡이는 민 자리 그대로라 "밀었는데 안 펴진다"가 보인다. 자물쇠는 스태미나 때문일 때만.
        private void ShowPose()
        {
            var active = PostureGlyphRules.ActivePose(_slider, _gliding);
            for (int i = 0; i < Poses.Length; i++)
            {
                bool on = Poses[i] == active;
                _poseItems[i].EnableInClassList("posture-pose--on", on);
                _zones[i].EnableInClassList("posture-zone--on", on);
            }
            _glidePose.EnableInClassList("posture-pose--locked", _glideLocked);
        }

        //  구간 경계와 눈금은 손잡이가 자세를 바꾸는 자리(가운데 ± 문턱 × 이동 거리)에 둔다 — 문턱을 바꿔도 그림이 따라온다.
        private void LayOutRail()
        {
            _postureTrack.style.width = TrackWidth;
            _postureTrack.style.height = TrackHeight;
            _postureRail.style.width = TrackWidth;
            _postureRail.style.top = RailTop;
            _postureRail.style.height = RailHeight;
            _postureHandle.style.width = HandleSize;
            _postureHandle.style.height = HandleSize;
            _postureHandle.style.top = RailHeight * 0.5f - HandleSize * 0.5f;

            float mid = TrackWidth * 0.5f;
            float edge = mid - PostureGlyphRules.Threshold * HandleTravel;
            float step = mid - edge;
            SetSpan(Root.Q<VisualElement>("posture-zone-glide"), 0f, edge);
            SetSpan(Root.Q<VisualElement>("posture-zone-spread"), edge, 2f * step);
            SetSpan(Root.Q<VisualElement>("posture-zone-dive"), mid + step, edge);
            Root.Q<VisualElement>("posture-tick-glide").style.left = edge - TickWidth * 0.5f;
            Root.Q<VisualElement>("posture-tick-dive").style.left = mid + step - TickWidth * 0.5f;
        }

        private static void SetSpan(VisualElement e, float left, float width)
        {
            e.style.left = left;
            e.style.width = width;
        }

        internal static float TickCenter(VisualElement tick) => tick.style.left.value.value + TickWidth * 0.5f;

        private void PlaceRing()
        {
            //  Destroy는 프레임 끝에 일어난다 — 닫힌 그 프레임의 LateUpdate가 한 번 더 부를 수 있다.
            if (_disposed)
            {
                return;
            }
            var panel = Root.panel;
            var cam = Camera.main;
            if (!_viewModel.RingVisible || panel == null || cam == null || !_viewModel.TryGetRingAnchor(out var world))
            {
                _ring.style.display = DisplayStyle.None;
                return;
            }
            // 카메라 뒤에 있으면 패널 좌표가 거꾸로 뒤집혀 나온다 — 숨긴다.
            if (cam.WorldToViewportPoint(world).z <= 0f)
            {
                _ring.style.display = DisplayStyle.None;
                return;
            }

            var p = RuntimePanelUtils.CameraTransformWorldToPanel(panel, world, cam);
            _ring.style.display = DisplayStyle.Flex;
            //  고리 크기의 반만큼 당겨 앵커가 한가운데에 오게. 첫 배치 전엔 크기를 몰라 USS 값(66px)을 쓴다.
            float half = float.IsNaN(_ring.resolvedStyle.width) || _ring.resolvedStyle.width <= 0f ? 33f : _ring.resolvedStyle.width * 0.5f;
            _ring.style.left = p.x - half;
            _ring.style.top = p.y - half;
            _ring.Fill = _viewModel.RingFill;
            //  경고가 막 켜졌으면 빨강부터 보이게 깜박임을 처음부터 센다.
            if (_viewModel.RingWarning && !_wasWarning)
            {
                _blinkClock = 0f;
            }
            _wasWarning = _viewModel.RingWarning;
            _ring.Warning = StaminaRingRules.ShowAlertColor(_viewModel.RingExhausted, _viewModel.RingWarning, _blinkClock);
        }

        private void OnStickDown(PointerDownEvent evt)
        {
            _stickPointer = evt.pointerId;
            _stickOrigin = evt.localPosition;
            _stickAnchor = _stickOrigin;
            _stickMaxDrift = MoveStickPrefs.MaxDrift(StickRadius);
            Show(_joystickBg);
            Place(_joystickBg, _stickOrigin);
            CenterInParent(_joystickHandle, _joystickBg, Vector2.zero);
            ((VisualElement)evt.currentTarget).CapturePointer(evt.pointerId);
        }

        private void OnStickMove(PointerMoveEvent evt)
        {
            if (evt.pointerId != _stickPointer)
            {
                return;
            }

            Vector2 stick = FloatingStick.Follow(ref _stickOrigin, _stickAnchor, evt.localPosition, StickRadius, _stickMaxDrift);
            Place(_joystickBg, _stickOrigin);
            CenterInParent(_joystickHandle, _joystickBg, stick * StickRadius);

            // UI의 y는 아래가 양수라 뒤집어야 "위로 밀면 앞으로"가 된다.
            _viewModel.Move(new Vector2(stick.x, -stick.y));
        }

        private void OnStickUp(PointerUpEvent evt)
        {
            if (evt.pointerId == _stickPointer)
            {
                ((VisualElement)evt.currentTarget).ReleasePointer(evt.pointerId);
                ResetStick();
            }
        }

        private void ResetStick()
        {
            _stickPointer = -1;
            Hide(_joystickBg);
            _viewModel.Move(Vector2.zero);
        }

        private void OnSliderDown(PointerDownEvent evt)
        {
            _sliderPointer = evt.pointerId;
            PressSlider(evt.localPosition);
            ((VisualElement)evt.currentTarget).CapturePointer(evt.pointerId);
        }

        private void OnSliderMove(PointerMoveEvent evt)
        {
            if (evt.pointerId != _sliderPointer)
            {
                return;
            }

            float dx = Mathf.Clamp(((Vector2)evt.localPosition).x - _sliderOrigin.x, -SliderRadius, SliderRadius);
            MoveSlider(dx / SliderRadius);
        }

        private void OnSliderUp(PointerUpEvent evt)
        {
            if (evt.pointerId == _sliderPointer)
            {
                ((VisualElement)evt.currentTarget).ReleasePointer(evt.pointerId);
                ResetSlider();
            }
        }

        private void ResetSlider()
        {
            _sliderPointer = -1;
            ReleaseSlider();
        }

        // 누른 그 자리가 중립(낙하)이다. 움직이기 전에도 "잡았다"를 보내야 한다 —
        // 그게 스카이다이빙 진입 신호이고, 안 보내면 몇 픽셀 밀 때까지 선 채로 떨어진다.
        internal void PressSlider(Vector2 point)
        {
            _sliderOrigin = point;
            _postureTrack.AddToClassList("posture-track--active");
            _postureTrack.style.left = point.x - TrackWidth * 0.5f;
            _postureTrack.style.top = point.y - RailCenterY;
            CenterInParent(_postureHandle, _postureRail, Vector2.zero);
            SetSlider(0f);
        }

        // 손잡이는 −1~1로 받는다(−1이 완전히 왼쪽).
        internal void MoveSlider(float normalized)
        {
            CenterInParent(_postureHandle, _postureRail, new Vector2(normalized * HandleTravel, 0f));
            SetSlider(normalized);
        }

        private void SetSlider(float normalized)
        {
            _slider = normalized;
            _viewModel.Posture(normalized);
            ShowPose();
        }

        // 손을 떼면 트랙은 기본 자리(USS)로 돌아간다 — 직접 넣은 좌표를 걷어 낸다.
        internal void ReleaseSlider()
        {
            _postureTrack.RemoveFromClassList("posture-track--active");
            _postureTrack.style.left = StyleKeyword.Null;
            _postureTrack.style.top = StyleKeyword.Null;
            _postureHandle.style.left = TrackWidth * 0.5f - HandleSize * 0.5f;
            _postureHandle.style.top = RailHeight * 0.5f - HandleSize * 0.5f;
            _slider = 0f;
            _viewModel.ReleasePosture();
            ShowPose();
        }

        // 요소의 중심을 그 자리에 둔다. position:absolute의 left/top은 <b>부모 기준</b>이라,
        // 넘기는 좌표도 그 요소의 부모 좌표계여야 한다.
        private static void Place(VisualElement element, Vector2 center)
        {
            // 패널 밖(시험)에서는 크기가 NaN이라 0으로 본다.
            float w = float.IsNaN(element.resolvedStyle.width) ? 0f : element.resolvedStyle.width;
            float h = float.IsNaN(element.resolvedStyle.height) ? 0f : element.resolvedStyle.height;
            element.style.left = center.x - w * 0.5f;
            element.style.top = center.y - h * 0.5f;
        }

        // 손잡이는 트랙(배경)의 <b>자식</b>이다. 그래서 누른 지점(영역 좌표)을 그대로 주면 안 된다 —
        // 트랙이 이미 그 지점으로 옮겨져 있어서 좌표가 두 번 더해져 엉뚱한 데로 날아간다.
        // 손잡이는 항상 트랙 한가운데를 기준으로, 민 만큼만 벗어난다.
        // 부모의 <b>테두리 안쪽</b>(contentRect)을 쓴다. 자식은 테두리 안을 기준으로 놓이므로,
        // 바깥 크기(resolvedStyle)로 재면 테두리 두께만큼 오른쪽·아래로 쏠린다.
        private static void CenterInParent(VisualElement handle, VisualElement parent, Vector2 offset)
        {
            var inner = parent.contentRect;
            var center = new Vector2(inner.width * 0.5f, inner.height * 0.5f);
            Place(handle, center + offset);
        }

        // 스틱은 누르기 전에는 안 보인다 — 안 그러면 아무도 안 만진 손잡이가
        // 영역 구석에 덩그러니 놓여 "고장난 것"처럼 보인다.
        // display가 아니라 visibility를 쓴다: display:none이면 레이아웃에서 빠져 폭·높이가 0이 되고,
        // 다시 켠 그 프레임에 resolvedStyle을 읽는 배치 계산이 0을 물어 손잡이가 구석으로 튄다.
        private static void Show(VisualElement element) => element.style.visibility = Visibility.Visible;
        private static void Hide(VisualElement element) => element.style.visibility = Visibility.Hidden;

        private bool _disposed;

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _disposed = true;

                if (disposing)
                {
                    _tick?.Pause();
                    if (_ringDriver != null) { UnityEngine.Object.Destroy(_ringDriver.gameObject); }
                    _viewModel.Dispose();
                }
            }

            base.Dispose(disposing);
        }
    }
}
