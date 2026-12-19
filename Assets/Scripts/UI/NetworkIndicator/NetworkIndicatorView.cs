using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 오른쪽 위 연결 표시 — 핑 숫자(설정 켬)와 신호 아이콘(경고 주황·심각 빨강). 평소엔 아무것도 안 보인다.
    /// 화면을 막지 않는다(아이콘만 누를 수 있다). 매 프레임 ViewModel에서 pull.
    /// </summary>
    public class NetworkIndicatorView : UIView
    {
        private readonly NetworkIndicatorViewModel _viewModel;

        private VisualElement _icon;
        private Label _ping;
        private Label _message;
        private IVisualElementScheduledItem _tick;
        private string _levelClass = "";

        public NetworkIndicatorView(NetworkIndicatorViewModel viewModel)
        {
            _viewModel = viewModel;
        }

        public override UILayer Layer => UILayer.Window;

        public override void OnOpen()
        {
            base.OnOpen();
            _icon = Root.Q<VisualElement>("net-icon");
            _ping = Root.Q<Label>("net-ping");
            _message = Root.Q<Label>("net-message");
            _icon?.RegisterCallback<PointerDownEvent>(OnIconDown);
            _tick = Root.schedule.Execute(Refresh).Every(0);
            Refresh();
        }

        public override void OnClose()
        {
            _tick?.Pause();
            _icon?.UnregisterCallback<PointerDownEvent>(OnIconDown);
            base.OnClose();
        }

        private void OnIconDown(PointerDownEvent evt)
        {
            _viewModel.Tap();
            evt.StopPropagation();
        }

        private void Refresh()
        {
            if (_icon != null)
            {
                _icon.style.display = _viewModel.IconVisible ? DisplayStyle.Flex : DisplayStyle.None;
                string next = _viewModel.LevelClass;
                if (next != _levelClass)
                {
                    if (_levelClass.Length > 0) _icon.RemoveFromClassList(_levelClass);
                    if (next.Length > 0) _icon.AddToClassList(next);
                    _levelClass = next;
                }
            }
            if (_ping != null)
            {
                bool show = _viewModel.PingVisible;
                _ping.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (show) _ping.text = _viewModel.PingText;
                _ping.EnableInClassList("net-ping--warn", _levelClass == "net--warn");
                _ping.EnableInClassList("net-ping--crit", _levelClass == "net--crit");
            }
            if (_message != null)
            {
                string text = _viewModel.Message;
                _message.style.display = text == null ? DisplayStyle.None : DisplayStyle.Flex;
                if (text != null) _message.text = text;
            }
        }
    }
}
