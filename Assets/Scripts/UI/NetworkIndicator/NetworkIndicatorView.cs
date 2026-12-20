using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 연결 표시 — 화면 가운데 위의 빨간 와이파이 경고(연결이 나쁠 때만)와 오른쪽 위 핑 숫자(설정 켬).
    /// 입력을 하나도 받지 않는다 — 그 자리는 모드에 따라 날갯짓·발사 영역이다. 매 프레임 ViewModel에서 pull.
    /// </summary>
    public class NetworkIndicatorView : UIView
    {
        private readonly NetworkIndicatorViewModel _viewModel;

        private VisualElement _alert;
        private Label _ping;
        private IVisualElementScheduledItem _tick;
        private bool _alertShown;
        private double _alertSince;

        public NetworkIndicatorView(NetworkIndicatorViewModel viewModel)
        {
            _viewModel = viewModel;
        }

        //  HUD 창(Window)보다 위 — 넉백 장외 자막·레이스 막 배너·활쏘기 안내판이 같은 자리에 나중에 열려 경고를 덮었다(PR #174 리뷰).
        //  "다시 연결 중"(System)보다는 아래.
        public override UILayer Layer => UILayer.Notification;

        public override void OnOpen()
        {
            base.OnOpen();
            _alert = Root.Q<VisualElement>("net-alert");
            _alert?.Add(new NetworkAlertIcon { style = { flexGrow = 1 } });
            _ping = Root.Q<Label>("net-ping");
            _tick = Root.schedule.Execute(Refresh).Every(0);
            Refresh();
        }

        public override void OnClose()
        {
            _tick?.Pause();
            base.OnClose();
        }

        private void Refresh()
        {
            bool alert = _viewModel.AlertVisible;
            if (_alert != null)
            {
                double now = Time.unscaledTimeAsDouble;
                if (alert && !_alertShown)
                {
                    _alertSince = now;
                }
                _alertShown = alert;
                _alert.style.display = alert ? DisplayStyle.Flex : DisplayStyle.None;
                if (alert)
                {
                    float k = NetworkIndicatorViewModel.AlertScale(now - _alertSince);
                    _alert.style.scale = new Scale(new Vector2(k, k));
                }
            }
            if (_ping != null)
            {
                bool show = _viewModel.PingVisible;
                _ping.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (show) _ping.text = _viewModel.PingText;
                _ping.EnableInClassList("net-ping--alert", alert);
            }
        }
    }
}
