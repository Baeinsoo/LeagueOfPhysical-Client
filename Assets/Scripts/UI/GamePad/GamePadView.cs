using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 인게임 터치 입력 View. UGUI GamePad/JoyStick/CameraTouchController를 UI Toolkit 포인터 이벤트로 통합.
    /// Window 밴드 최하단에 깔려(전체화면 카메라 드래그 배경이 picking), 위 화면의 위젯이 입력을 먼저 가져간다.
    /// 입력을 ViewModel 커맨드로 포워딩하는 얇은 바인더(도메인 로직 없음). 멀티터치는 요소별 포인터 캡처로 독립.
    /// </summary>
    public class GamePadView : UIView
    {
        private readonly GamePadViewModel _viewModel;

        private VisualElement _joystickArea;
        private VisualElement _joystickBg;
        private VisualElement _joystickHandle;

        private IVisualElementScheduledItem _tick;

        private int _joystickPointerId = -1;
        private Vector2 _joystickCenter; // joystick-area 로컬 좌표 기준 중심
        private Vector2 _joystickAnchor;
        private float _joystickMaxDrift;

        public GamePadView(GamePadViewModel viewModel)
        {
            _viewModel = viewModel;
        }

        public override UILayer Layer => UILayer.Window;

        // 크기를 코드에 적어 두지 않고 그려진 것을 잰다 — 예전엔 상수(160/70)가 USS(200/90)와
        // 어긋나 스틱이 엄지에서 20px 밀려 떴다.
        //
        // 바깥과 안쪽을 구분해야 한다. 배경에 6px 테두리가 있는데, 자식(손잡이)은 그 테두리
        // *안쪽* 을 기준으로 놓인다. 둘을 섞으면 손잡이가 테두리 두께만큼 오른쪽·아래로 쏠린다.
        private float BackgroundOuter => _joystickBg.resolvedStyle.width;   // 손가락에 맞출 때
        private float BackgroundInner => _joystickBg.contentRect.width;     // 손잡이를 담는 칸
        private float HandleSize => _joystickHandle.resolvedStyle.width;
        private float MaxRadius => (BackgroundInner - HandleSize) / 2f;

        public override void OnOpen()
        {
            base.OnOpen();

            _joystickArea = Root.Q<VisualElement>("joystick-area");
            _joystickBg = Root.Q<VisualElement>("joystick-bg");
            _joystickHandle = Root.Q<VisualElement>("joystick-handle");

            // display가 아니라 visibility로 숨긴다: display:none이면 레이아웃에서 빠져
            // 폭이 0이 되고, 다시 켠 그 프레임에 위 실측이 0을 물어 손잡이가 구석으로 튄다.
            _joystickBg.style.visibility = Visibility.Hidden;

            Root.Q<VisualElement>("camera-drag")
                .AddManipulator(new TouchZoneManipulator(_viewModel.CameraLook));

            _joystickArea.RegisterCallback<PointerDownEvent>(OnJoystickPointerDown);
            _joystickArea.RegisterCallback<PointerMoveEvent>(OnJoystickPointerMove);
            _joystickArea.RegisterCallback<PointerUpEvent>(OnJoystickPointerUp);
            //  운영체제 제스처·팝업으로 터치가 끊기면 Up이 안 온다 — 그때도 놓은 것으로 친다(안 그러면 계속 걷고 조이스틱이 죽는다).
            _joystickArea.RegisterCallback<PointerCaptureOutEvent>(_ => ResetJoystick());

            Root.Q<Button>("attack-button").clicked += _viewModel.Attack;
            Root.Q<Button>("jump-button").clicked += _viewModel.Jump;
            Root.Q<Button>("dash-button").clicked += _viewModel.Dash;
            Root.Q<Button>("haste-button").clicked += _viewModel.Haste;
            Root.Q<Button>("global-attack-button").clicked += _viewModel.GlobalAttack;

            // UIView는 MonoBehaviour가 아니므로 Update 대신 패널 스케줄러로 매 프레임 틱(키보드 폴링 + 조이스틱 지속 이동).
            _tick = Root.schedule.Execute(Tick).Every(0);
        }

        private void Tick(TimerState _)
        {
            _viewModel.PollKeyboard();
            if (_joystickPointerId != -1)
            {
                _viewModel.FeedMove();         // 조이스틱 (센터=0 포함 push)
            }
            else
            {
                _viewModel.FeedKeyboardMove();  // WASD (안 누르면 0 push)
            }
        }

        private void OnJoystickPointerDown(PointerDownEvent evt)
        {
            if (_joystickPointerId != -1)
            {
                return; // 이미 다른 손가락이 조이스틱 점유 중
            }

            _joystickPointerId = evt.pointerId;
            _joystickArea.CapturePointer(evt.pointerId);

            // 누른 위치에 조이스틱 배경을 띄운다(플로팅 조이스틱).
            _joystickCenter = (Vector2)evt.localPosition;
            _joystickAnchor = _joystickCenter;
            _joystickMaxDrift = MoveStickPrefs.MaxDrift(MaxRadius);
            _joystickBg.style.visibility = Visibility.Visible;
            _joystickBg.style.left = _joystickCenter.x - BackgroundOuter / 2f;
            _joystickBg.style.top = _joystickCenter.y - BackgroundOuter / 2f;

            UpdateJoystick((Vector2)evt.localPosition);
            evt.StopPropagation();
        }

        private void OnJoystickPointerMove(PointerMoveEvent evt)
        {
            if (evt.pointerId != _joystickPointerId)
            {
                return;
            }

            UpdateJoystick((Vector2)evt.localPosition);
        }

        private void OnJoystickPointerUp(PointerUpEvent evt)
        {
            if (evt.pointerId != _joystickPointerId)
            {
                return;
            }

            _joystickArea.ReleasePointer(evt.pointerId);
            ResetJoystick();
        }

        private void ResetJoystick()
        {
            if (_joystickPointerId == -1)
            {
                return;
            }
            _joystickPointerId = -1;
            _viewModel.ClearMove();

            _joystickBg.style.visibility = Visibility.Hidden;
            PlaceHandle(Vector2.zero);
        }

        private void UpdateJoystick(Vector2 localPosition)
        {
            //  중심이 손가락을 따라온다 — 고정이면 원 밖으로 민 만큼 되돌아와야 반대로 꺾여 "한 번 더 가는" 유격이 생긴다.
            Vector2 push = FloatingStick.Follow(ref _joystickCenter, _joystickAnchor, localPosition, MaxRadius, _joystickMaxDrift);
            _joystickBg.style.left = _joystickCenter.x - BackgroundOuter / 2f;
            _joystickBg.style.top = _joystickCenter.y - BackgroundOuter / 2f;
            PlaceHandle(push * MaxRadius);

            // 중심에서 얼마나 벗어났나를 0~1로 넘긴다 — 살짝 밀면 걷고 끝까지 밀면 뛴다.
            // (예전엔 normalized라 1mm를 밀어도 최고 속도였다.)
            // UI Toolkit Y는 아래로 증가 → 위로 드래그 = 전진이 되도록 Y 반전.
            _viewModel.SetMove(new Vector2(push.x, -push.y));
        }

        // 손잡이는 배경(joystick-bg)의 자식이라 테두리 안쪽 좌표를 쓴다. 그 한가운데(=MaxRadius)
        // 에서 민 만큼만 벗어난다.
        private void PlaceHandle(Vector2 offset)
        {
            _joystickHandle.style.left = MaxRadius + offset.x;
            _joystickHandle.style.top = MaxRadius + offset.y;
        }

        private bool _disposed;

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _disposed = true;

                if (disposing)
                {
                    _tick?.Pause();
                }
            }

            base.Dispose(disposing);
        }
    }
}
