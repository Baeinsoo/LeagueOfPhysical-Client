using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 디버그/유틸 HUD View. 화면 고정(Window 밴드, 표시 전용 / picking 통과).
    /// ViewModel에서 매 프레임 값을 pull해 라벨을 갱신한다(이벤트 없는 샘플링 값이라 R3 미사용 —
    /// 원본 TimeUI.Update() 폴링을 패널 스케줄러로 대체).
    /// </summary>
    public class DebugHudView : UIView
    {
        private readonly DebugHudViewModel _viewModel;

        private Label _faultedText;
        private Label _tickText;
        private Label _serverTickText;
        private Label _leadText;
        private Label _elapsedText;
        private Label _rttText;
        private Label _reconLastText;
        private Label _reconAvgText;
        private Label _reconMaxText;
        private Label _reconNearFarText;
        private Label _timingAvgDText;
        private Label _timingMaxDText;
        private Label _timingPruneText;
        private Label _timingSeqGapText;
        private Label _snapshotFirstText;
        private Label _snapshotTickText;
        private Label _fpsText;
        private Label _entityCountText;
        private Label _snapLagText;
        private Label _snapIntervalText;
        private Label _cushionText;
        private Label _netLineText;
        private RttGraphElement _rttGraph;
        private Button _resetButton;
        private Button _dumpButton;

        private IVisualElementScheduledItem _tick;
        private VisualElement _panel;
        private Button _toggleButton;

        //  데스크톱 단축키. 이 게임의 조작이 WASD·방향키·포인터를 쓰므로 안 겹치고,
        //  디버그 HUD 토글은 F1이 업계 관용이다. **모바일용 손잡이는 버튼이 따로 있다.**
        private const UnityEngine.InputSystem.Key ToggleKey = UnityEngine.InputSystem.Key.F1;

        public DebugHudView(DebugHudViewModel viewModel)
        {
            _viewModel = viewModel;
        }

        public override UILayer Layer => UILayer.Window;

        public override void OnOpen()
        {
            base.OnOpen();

            _faultedText = Root.Q<Label>("faulted-text");
            _tickText = Root.Q<Label>("tick-text");
            _serverTickText = Root.Q<Label>("server-tick-text");
            _leadText = Root.Q<Label>("lead-text");
            _elapsedText = Root.Q<Label>("elapsed-text");
            _rttText = Root.Q<Label>("rtt-text");
            _reconLastText = Root.Q<Label>("recon-last-text");
            _reconAvgText = Root.Q<Label>("recon-avg-text");
            _reconMaxText = Root.Q<Label>("recon-max-text");
            _reconNearFarText = Root.Q<Label>("recon-near-far-text");
            _timingAvgDText = Root.Q<Label>("timing-avgd-text");
            _timingMaxDText = Root.Q<Label>("timing-maxd-text");
            _timingPruneText = Root.Q<Label>("timing-prune-text");
            _timingSeqGapText = Root.Q<Label>("timing-seqgap-text");
            _snapshotFirstText = Root.Q<Label>("snapshot-first-text");
            _snapshotTickText = Root.Q<Label>("snapshot-tick-text");
            _fpsText = Root.Q<Label>("fps-text");
            _entityCountText = Root.Q<Label>("entity-count-text");
            _snapLagText = Root.Q<Label>("snap-lag-text");
            _snapIntervalText = Root.Q<Label>("snap-interval-text");
            _cushionText = Root.Q<Label>("cushion-text");
            _netLineText = Root.Q<Label>("net-line-text");
            var graphSlot = Root.Q<VisualElement>("rtt-graph-slot");
            if (graphSlot != null)
            {
                _rttGraph = new RttGraphElement();
                _rttGraph.style.flexGrow = 1;
                graphSlot.Add(_rttGraph);
            }

            _resetButton = Root.Q<Button>("reset-button");
            _resetButton.clicked += _viewModel.ResetStats;

            _dumpButton = Root.Q<Button>("dump-button");
            _dumpButton.clicked += _viewModel.DumpStats;

            _panel = Root.Q<VisualElement>("debug-panel");
            _toggleButton = Root.Q<Button>("debug-toggle");

            //  릴리스 빌드엔 디버그 HUD가 없다(사용자 결정 10-25) — 손잡이도 패널도 숨기고, 버튼 연결·매 프레임 갱신(F1 포함)도
            //  하지 않는다. 창은 그대로 열려 있지만 아무것도 그리지도 듣지도 않는다. Dispose는 null을 견딘다(_tick?, _resetButton 검사).
            if (DebugHudPrefs.HandleVisible(UnityEngine.Application.isEditor, UnityEngine.Debug.isDebugBuild) == false)
            {
                _toggleButton.style.display = DisplayStyle.None;
                _panel.style.display = DisplayStyle.None;
                return;
            }

            //  모바일엔 F1이 없다 — 손가락으로 누를 손잡이가 늘 있어야 한다.
            _toggleButton.clicked += () => SetHidden(Hidden == false);
            //  기본은 숨김 — 키·이유는 DebugHudPrefs.
            SetHidden(DebugHudPrefs.LoadHidden());

            _tick = Root.schedule.Execute(Refresh).Every(0);
        }

        //  루트가 아니라 패널만 감춘다 — 루트를 끄면 스케줄러가 멎어 F1을 못 듣는다.
        private void SetHidden(bool hidden)
        {
            _panel.style.display = hidden ? DisplayStyle.None : DisplayStyle.Flex;
            //  지금 무엇을 하게 되는지를 글자가 말한다 — 감춰져 있으면 "켜기"다.
            _toggleButton.text = hidden ? "디버그" : "디버그 ✕";
            DebugHudPrefs.SaveHidden(hidden);
        }

        private bool Hidden => _panel.style.display.value == DisplayStyle.None;

        private void Refresh(TimerState _)
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null && keyboard[ToggleKey].wasPressedThisFrame)
            {
                SetHidden(Hidden == false);
            }

            //  감춘 동안엔 라벨을 안 만진다 — 스무 줄을 매 프레임 포맷할 이유가 없다.
            if (Hidden || !_viewModel.IsRunning)
            {
                return;
            }

            //  멈췄을 때만 보인다 — 평소에 자리를 차지하면 다른 줄들과 섞여 놓친다.
            _faultedText.style.display = _viewModel.IsFaulted ? DisplayStyle.Flex : DisplayStyle.None;
            if (_viewModel.IsFaulted)
            {
                _faultedText.text = $"시뮬 정지 — tick {_viewModel.FaultedTick}에서 예외. 콘솔 확인";
            }

            _tickText.text = $"Client tick: {_viewModel.Tick}";
            _serverTickText.text = $"Server tick: {_viewModel.ServerTickEstimate}";
            _leadText.text = $"Lead: {_viewModel.Lead} tick";
            _elapsedText.text = $"Elapsed: {_viewModel.ElapsedTime:F2} s";
            _rttText.text = $"RTT: {_viewModel.RttMs:F0} ms";
            _reconLastText.text = $"Recon last: {_viewModel.ReconLast:F2} m";
            _reconAvgText.text = $"Recon avg: {_viewModel.ReconAverage:F2} m";
            _reconMaxText.text = $"Recon max: {_viewModel.ReconMax:F2} m (corr {_viewModel.CorrectionCount})";
            _reconNearFarText.text = $"Recon near/far max: {_viewModel.ReconNearMax:F2} / {_viewModel.ReconFarMax:F2}";
            _timingAvgDText.text = $"d avg: {_viewModel.TimingAvgD:F1}";
            _timingMaxDText.text = $"d max: {_viewModel.TimingMaxD}";
            _timingPruneText.text = $"Prune: {_viewModel.TimingPrune}";
            _timingSeqGapText.text = $"SeqGap: {_viewModel.TimingSeqGap}";
            _snapshotFirstText.text = $"Snap first: {_viewModel.SnapshotFirstTick}";
            _snapshotTickText.text = $"Snap tick: {_viewModel.SnapshotLatestTick}";
            _fpsText.text = $"FPS: {_viewModel.Fps:F0} ({_viewModel.FrameMs:F1} ms)";
            _entityCountText.text = $"Entities: {_viewModel.EntityCount}";
            _snapLagText.text = $"Snap lag: {_viewModel.ServerTickLag} tick";
            _snapIntervalText.text = $"Snap gap: {_viewModel.SnapIntervalAvgMs:F1} / {_viewModel.SnapIntervalMaxMs:F1} ms";
            _cushionText.text = $"Cushion: {_viewModel.CushionMs:F1} ms";
            if (_netLineText != null) _netLineText.text = _viewModel.NetLine;
            _rttGraph?.SetData(_viewModel.RttSamples, UnityEngine.Time.unscaledTimeAsDouble, _viewModel.RttMs);
        }

        private bool _disposed;

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _disposed = true;

                if (disposing)
                {
                    if (_resetButton != null)
                    {
                        _resetButton.clicked -= _viewModel.ResetStats;
                    }
                    if (_dumpButton != null)
                    {
                        _dumpButton.clicked -= _viewModel.DumpStats;
                    }
                    _tick?.Pause();
                }
            }

            base.Dispose(disposing);
        }
    }
}
