using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 연결 표시 — 화면 가운데 위의 빨간 와이파이 경고(연결이 나쁠 때만)와 오른쪽 위 핑 칸(설정 켬, 게임 화면이 떠 있고 관전 중이 아닐 때).
    /// 입력을 하나도 받지 않는다 — 그 자리는 모드에 따라 날갯짓·발사 영역이다. 매 프레임 ViewModel에서 pull.
    /// </summary>
    public class NetworkIndicatorView : UIView
    {
        private readonly NetworkIndicatorViewModel _viewModel;

        private VisualElement _alert;
        private VisualElement _pill;
        private Label _ping;
        private readonly VisualElement[] _bars = new VisualElement[4];
        private PingTone _tone = (PingTone)(-1);
        private int _barsOn = -1;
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
            _pill = Root.Q<VisualElement>("net-pill");
            _ping = Root.Q<Label>("net-ping");
            for (int i = 0; i < _bars.Length; i++)
            {
                _bars[i] = Root.Q<VisualElement>("net-bar-" + i);
            }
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
            if (_pill != null)
            {
                bool show = _viewModel.PingVisible;
                _pill.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (show)
                {
                    _ping.text = _viewModel.PingText;
                    ApplySignal(_viewModel.Signal);
                }
            }
        }

        //  색·막대는 바뀔 때만 클래스를 건다(매 프레임 스타일을 다시 계산시키지 않게).
        private void ApplySignal(PingSignal signal)
        {
            if (signal.Tone != _tone)
            {
                _tone = signal.Tone;
                _pill.EnableInClassList("net-pill--good", _tone == PingTone.Good);
                _pill.EnableInClassList("net-pill--fair", _tone == PingTone.Fair);
                _pill.EnableInClassList("net-pill--bad", _tone == PingTone.Bad);
            }
            if (signal.Bars != _barsOn)
            {
                _barsOn = signal.Bars;
                for (int i = 0; i < _bars.Length; i++)
                {
                    _bars[i]?.EnableInClassList("net-bar--on", i < _barsOn);
                }
            }
        }
    }
}
