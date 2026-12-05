using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 엘리베이터 조작 화면 — 누른 자리가 중심이 되는 떠 있는 스틱, 들기/놓기 버튼, 나가기 버튼.
    /// 좌표 해석만 하고 판단은 ViewModel이 한다. 스틱 면은 버튼들의 형제(겹치지 않는 왼쪽 아래)라 버튼 클릭을 가로채지 않는다.
    /// </summary>
    public class ElevatorPadView : UIView
    {
        private const float StickRadius = 80f;

        private readonly ElevatorPadViewModel _viewModel;

        private VisualElement _joystickBg;
        private VisualElement _joystickHandle;
        private Button _grab;
        private Button _leave;
        private int _stickPointer = -1;
        private Vector2 _stickOrigin;
        private IVisualElementScheduledItem _tick;
        private System.Action _onLeave;
        private string _grabShown;
        private bool _dimShown;
        private bool _disposed;

        public ElevatorPadView(ElevatorPadViewModel viewModel)
        {
            _viewModel = viewModel;
        }

        public override UILayer Layer => UILayer.Window;

        public void SetLeaveCallback(System.Action onLeave) => _onLeave = onLeave;

        public override void OnOpen()
        {
            base.OnOpen();

            _joystickBg = Root.Q<VisualElement>("joystick-bg");
            _joystickHandle = Root.Q<VisualElement>("joystick-handle");
            Hide(_joystickBg);

            var stickZone = Root.Q<VisualElement>("elevator-stick-zone");
            stickZone.RegisterCallback<PointerDownEvent>(OnStickDown);
            stickZone.RegisterCallback<PointerMoveEvent>(OnStickMove);
            stickZone.RegisterCallback<PointerUpEvent>(OnStickUp);
            stickZone.RegisterCallback<PointerCaptureOutEvent>(_ => ResetStick());

            _grab = Root.Q<Button>("grab-button");
            _grab.clicked += OnGrabClicked;
            _leave = Root.Q<Button>("leave-button");
            _leave.clicked += OnLeaveClicked;

            _tick = Root.schedule.Execute(_ => Tick()).Every(0);
        }

        private void OnGrabClicked() => _viewModel.PressGrab();

        private void OnLeaveClicked() => _onLeave?.Invoke();

        /// <summary>한 프레임 갱신(시험은 직접 부른다).</summary>
        public void Tick()
        {
            // 스틱을 잡고 있는 동안은 키보드를 읽지 않는다 — 둘 다 밀면 나중 것이 앞의 것을 지운다.
            if (_stickPointer == -1) _viewModel.MoveByKeyboard();
            PollGrabKey();
            ShowGrab();
        }

        /// <summary>들기/놓기 키.</summary>
        public const UnityEngine.InputSystem.Key GrabKey = UnityEngine.InputSystem.Key.Space;

        /// <summary>이번 프레임에 들기 키를 눌렀나. 시험은 에디터가 뒤에 있어도 되게 이걸 바꿔 끼운다.</summary>
        public System.Func<bool> GrabKeyDown = DefaultGrabKeyDown;

        private static bool DefaultGrabKeyDown()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            return keyboard != null && keyboard[GrabKey].wasPressedThisFrame;
        }

        public void PollGrabKey()
        {
            if (GrabKeyDown()) _viewModel.PressGrab();
        }

        private void ShowGrab()
        {
            string label = _viewModel.GrabLabel;
            if (label != _grabShown)
            {
                _grabShown = label;
                _grab.text = label;
            }
            // 놓기는 언제나 할 수 있다 — 흐리게 하는 건 빈손으로 집을 짐이 없을 때뿐.
            bool dim = !_viewModel.Holding && !_viewModel.GrabHint;
            if (dim != _dimShown)
            {
                _dimShown = dim;
                _grab.EnableInClassList("dim", dim);
            }
        }

        private void OnStickDown(PointerDownEvent evt)
        {
            _stickPointer = evt.pointerId;
            _stickOrigin = evt.localPosition;
            Show(_joystickBg);
            Place(_joystickBg, _stickOrigin);
            CenterInParent(_joystickHandle, _joystickBg, Vector2.zero);
            ((VisualElement)evt.currentTarget).CapturePointer(evt.pointerId);
        }

        private void OnStickMove(PointerMoveEvent evt)
        {
            if (evt.pointerId != _stickPointer) return;

            Vector2 delta = (Vector2)evt.localPosition - _stickOrigin;
            Vector2 clamped = Vector2.ClampMagnitude(delta, StickRadius);
            CenterInParent(_joystickHandle, _joystickBg, clamped);

            // UI의 y는 아래가 양수라 뒤집어야 "위로 밀면 앞으로"가 된다.
            _viewModel.Move(new Vector2(clamped.x / StickRadius, -clamped.y / StickRadius));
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

        private static void Place(VisualElement element, Vector2 center)
        {
            element.style.left = center.x - element.resolvedStyle.width * 0.5f;
            element.style.top = center.y - element.resolvedStyle.height * 0.5f;
        }

        private static void CenterInParent(VisualElement handle, VisualElement parent, Vector2 offset)
        {
            var inner = parent.contentRect;
            Place(handle, new Vector2(inner.width * 0.5f, inner.height * 0.5f) + offset);
        }

        // display가 아니라 visibility — display:none이면 폭이 0이 돼 다시 켠 프레임에 손잡이가 구석으로 튄다.
        private static void Show(VisualElement element) => element.style.visibility = Visibility.Visible;
        private static void Hide(VisualElement element) => element.style.visibility = Visibility.Hidden;

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _disposed = true;
                if (disposing)
                {
                    _tick?.Pause();
                    if (_grab != null) _grab.clicked -= OnGrabClicked;
                    if (_leave != null) _leave.clicked -= OnLeaveClicked;
                    // 스틱을 잡은 채 창이 닫혀도 걷던 입력이 남지 않게.
                    _viewModel.Move(Vector2.zero);
                    _viewModel.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }
}
