using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 설정 셸. 항목: "이동 조이스틱"(따라오기/고정 — 다음에 누를 때부터) · "활쏘기 감도"(50~200%) · "연출 효과"(장독 와장창 조명) · "화면 흔들림"(spec §3 "흔들림 끄기" — 충돌·대시 흔들림 모두) · "상대 이름 보기"(spec §2).
    /// 값은 기기(PlayerPrefs)에 남고 다음 판부터 적용된다 — 경기 스코프가 지어질 때 읽는다(설정은 로비에서만 열린다).
    /// <para>셸 틀만 있는 UXML(ShellView.uxml)로 열려도 깨지지 않게 항목이 없으면 건너뛴다 — 셸 틀 시험이 그렇게 연다.</para>
    /// </summary>
    public class SettingsView : ShellView
    {

        private Button _shakeOn;
        private Button _shakeOff;
        private Button _namesHide;
        private Button _namesShow;
        private Button _pingHide;
        private Button _pingShow;
        private Button _fxOn;
        private Button _fxOff;
        private Button _stickFollow;
        private Button _stickLocked;
        private SliderInt _bow;
        private Label _bowValue;

        protected override string Title => "설정";

        public override void OnOpen()
        {
            base.OnOpen();

            _shakeOn = Root.Q<Button>("settings-shake-on");
            _shakeOff = Root.Q<Button>("settings-shake-off");
            _namesHide = Root.Q<Button>("settings-names-hide");
            _namesShow = Root.Q<Button>("settings-names-show");
            _pingHide = Root.Q<Button>("settings-ping-hide");
            _pingShow = Root.Q<Button>("settings-ping-show");
            _fxOn = Root.Q<Button>("settings-fx-on");
            _fxOff = Root.Q<Button>("settings-fx-off");
            _stickFollow = Root.Q<Button>("settings-stick-follow");
            _stickLocked = Root.Q<Button>("settings-stick-locked");
            if (_stickFollow != null) _stickFollow.clicked += OnStickFollow;
            if (_stickLocked != null) _stickLocked.clicked += OnStickLocked;
            if (_fxOn != null) _fxOn.clicked += OnFxOn;
            if (_fxOff != null) _fxOff.clicked += OnFxOff;
            if (_shakeOn != null) _shakeOn.clicked += OnShakeOn;
            if (_shakeOff != null) _shakeOff.clicked += OnShakeOff;
            if (_namesHide != null) _namesHide.clicked += OnNamesHide;
            if (_namesShow != null) _namesShow.clicked += OnNamesShow;
            if (_pingHide != null) _pingHide.clicked += OnPingHide;
            if (_pingShow != null) _pingShow.clicked += OnPingShow;
            _bow = Root.Q<SliderInt>("settings-bow-slider");
            _bowValue = Root.Q<Label>("settings-bow-value");
            Refresh();   //  막대에 저장된 값을 먼저 넣고 나서 듣는다.
            if (_bow != null)
            {
                _bow.RegisterValueChangedCallback(OnBowSlider);
                //  끄는 동안에는 값만 바꾸고 손을 뗄 때 디스크에 쓴다.
                _bow.RegisterCallback<PointerCaptureOutEvent>(OnBowReleased);
            }
            Refresh();
        }

        public override void OnClose()
        {
            if (_bow != null)
            {
                _bow.UnregisterValueChangedCallback(OnBowSlider);
                _bow.UnregisterCallback<PointerCaptureOutEvent>(OnBowReleased);
                PlayerPrefs.Save();
            }
            if (_stickFollow != null) _stickFollow.clicked -= OnStickFollow;
            if (_stickLocked != null) _stickLocked.clicked -= OnStickLocked;
            if (_fxOn != null) _fxOn.clicked -= OnFxOn;
            if (_fxOff != null) _fxOff.clicked -= OnFxOff;
            if (_shakeOn != null) _shakeOn.clicked -= OnShakeOn;
            if (_shakeOff != null) _shakeOff.clicked -= OnShakeOff;
            if (_namesHide != null) _namesHide.clicked -= OnNamesHide;
            if (_namesShow != null) _namesShow.clicked -= OnNamesShow;
            if (_pingHide != null) _pingHide.clicked -= OnPingHide;
            if (_pingShow != null) _pingShow.clicked -= OnPingShow;
            base.OnClose();
        }

        private void OnBowSlider(ChangeEvent<int> evt) => SetBowSensitivity(evt.newValue);
        private void OnBowReleased(PointerCaptureOutEvent evt) => PlayerPrefs.Save();

        internal void SetBowSensitivity(int percent)
        {
            ArcheryAimPrefs.SetSensitivityPercent(percent);
            Refresh();
        }

        private void OnStickFollow() => SetMoveStickLocked(false);
        private void OnStickLocked() => SetMoveStickLocked(true);
        private void OnShakeOn() => SetShakeOff(false);
        private void OnShakeOff() => SetShakeOff(true);
        private void OnFxOn() => SetHighFx(true);
        private void OnFxOff() => SetHighFx(false);
        private void OnNamesHide() => SetShowOpponentNames(false);
        private void OnNamesShow() => SetShowOpponentNames(true);
        private void OnPingHide() => SetShowPing(false);
        private void OnPingShow() => SetShowPing(true);

        //  누르는 즉시 디스크에 쓴다 — 폰에서 앱을 날리면(스와이프 종료) 저장 안 된 PlayerPrefs가 사라진다.
        internal void SetMoveStickLocked(bool locked)
        {
            MoveStickPrefs.SetLocked(locked);
            PlayerPrefs.Save();
            Refresh();
        }

        internal void SetShakeOff(bool off)
        {
            FlappyDisplayPrefs.SetShakeOff(off);
            PlayerPrefs.Save();
            Refresh();
        }

        internal void SetShowOpponentNames(bool show)
        {
            FlappyDisplayPrefs.SetShowOpponentNames(show);
            PlayerPrefs.Save();
            Refresh();
        }

        internal void SetShowPing(bool show)
        {
            NetworkDisplayPrefs.SetShowPing(show);
            PlayerPrefs.Save();
            Refresh();
        }

        internal void SetHighFx(bool on)
        {
            BrickWallStageLighting.HighFx = on;
            PlayerPrefs.Save();
            Refresh();
        }

        private void Refresh()
        {
            bool shakeOff = FlappyDisplayPrefs.ShakeOff;
            bool showNames = FlappyDisplayPrefs.ShowOpponentNames;
            bool fx = BrickWallStageLighting.HighFx;
            bool locked = MoveStickPrefs.Locked;
            bool showPing = NetworkDisplayPrefs.ShowPing;
            _stickFollow?.parent.EnableInClassList("kit-switch--second", locked);
            _fxOn?.parent.EnableInClassList("kit-switch--second", !fx);
            _shakeOn?.parent.EnableInClassList("kit-switch--second", shakeOff);
            _namesHide?.parent.EnableInClassList("kit-switch--second", showNames);
            _pingHide?.parent.EnableInClassList("kit-switch--second", showPing);

            int bow = ArcheryAimPrefs.SensitivityPercent;
            _bow?.SetValueWithoutNotify(bow);
            if (_bowValue != null) _bowValue.text = bow + "%";
        }
    }
}
