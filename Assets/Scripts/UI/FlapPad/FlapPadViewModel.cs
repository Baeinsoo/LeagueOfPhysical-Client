using R3;
using UnityEngine.InputSystem;

namespace LOP.UI
{
    /// <summary>
    /// Flappy Race 입력 화면 ViewModel. 화면을 누르면 날갯짓, 게이지가 가득 차면 대시.
    /// 게이지는 매 틱 변하는 월드 값이라 View가 부르는 <see cref="Refresh"/>에서 읽어
    /// 노출한다(<see cref="SkydivePadViewModel"/>와 같은 짝).
    /// </summary>
    public class FlapPadViewModel
    {
        private readonly PlayerInputManager _playerInputManager;
        private readonly IPlayerContext _playerContext;
        private readonly GameFramework.World.EntityRegistry _entityRegistry;
        private readonly FlappyChaserView _chaserView;
        private readonly FlappyMapRulesField _rules;
        private readonly FlappyMoteFeed _moteFeed;
        private readonly FlappyFlapSound _flapSound;

        private readonly ReactiveProperty<float> _dashCharge = new ReactiveProperty<float>(0f);
        private readonly ReactiveProperty<float> _dashLeft = new ReactiveProperty<float>(0f);
        private float _dashSeconds;   // 지금 대시가 시작할 때의 길이 — 패드 대시는 길이가 다르다
        private readonly ReactiveProperty<int> _dashStacks = new ReactiveProperty<int>(0);
        private readonly ReactiveProperty<bool> _canDash = new ReactiveProperty<bool>(false);
        private readonly ReactiveProperty<float> _chaserGap = new ReactiveProperty<float>(0f);
        private readonly ReactiveProperty<bool> _showDash = new ReactiveProperty<bool>(false);
        private readonly ReactiveProperty<bool> _showChaserGap = new ReactiveProperty<bool>(false);
        private readonly FlapHintCounter _hint = new FlapHintCounter();
        private readonly ReactiveProperty<bool> _showFlapHint = new ReactiveProperty<bool>(true);

        /// <summary>모은 게이지(0~<see cref="FlappyDash.MaxCharge"/>). 버튼 둘레 링이 칸마다 한 토막씩 나눠 그린다.</summary>
        public ReadOnlyReactiveProperty<float> DashCharge => _dashCharge;

        /// <summary>지금 쓸 수 있는 칸 수(0~<see cref="FlappyDash.MaxCharge"/>).</summary>
        public ReadOnlyReactiveProperty<int> DashStacks => _dashStacks;

        /// <summary>대시가 얼마나 남았나(1 → 0). 0이면 대시 중이 아니다.</summary>
        public ReadOnlyReactiveProperty<float> DashLeft => _dashLeft;

        /// <summary>지금 대시를 쓸 수 있나. 버튼의 밝기와 반응이 이 값을 따른다.</summary>
        public ReadOnlyReactiveProperty<bool> CanDash => _canDash;

        /// <summary>추격자까지 남은 거리(m). 벽을 그리는 쪽과 <b>같은 값</b>을 읽는다 —
        /// 각자 계산하면 숫자와 화면 속 벽이 어긋난다.</summary>
        public ReadOnlyReactiveProperty<float> ChaserGap => _chaserGap;

        /// <summary>대시 버튼·칸·게이지를 보여 주나. 맵이 수동 대시를 꺼 두면(FlappyMapRules.ManualDash
        /// == false) 다이브로 못 채우는 게이지라 눌러도 거의 안 나가므로, 아예 숨겨 헛눌림을 막는다.</summary>
        public ReadOnlyReactiveProperty<bool> ShowDash => _showDash;

        /// <summary>추격자 간격 라벨을 보여 주나. 맵이 추격자를 꺼 두면(FlappyMapRules.Chaser == false)
        /// 벽이 화면 밖에 있으므로 숫자도 같이 숨긴다.</summary>
        public ReadOnlyReactiveProperty<bool> ShowChaserGap => _showChaserGap;

        /// <summary>"화면을 누르면 날갯짓" 안내를 보이나. 날갯짓 3번 뒤 꺼진다(<see cref="FlapHintCounter"/>).</summary>
        public ReadOnlyReactiveProperty<bool> ShowFlapHint => _showFlapHint;

        /// <summary>빛 알갱이 연출이 띄워 달라는 글자("+12알", 안내 한 줄). 월드 자리를 화면 자리로 바꾸는 것은 View가 한다.</summary>
        public Observable<FlappyMotePopup> MotePopups => _moteFeed.Popups;

        /// <summary>떨어지는 동안 차오르는 게이지의 색. 투명이면 평소 색.</summary>
        public ReadOnlyReactiveProperty<UnityEngine.Color> DiveColor => _moteFeed.DiveColor;

        public FlapPadViewModel(PlayerInputManager playerInputManager,
                                IPlayerContext playerContext,
                                GameFramework.World.EntityRegistry entityRegistry,
                                FlappyChaserView chaserView,
                                FlappyMapRulesField rules,
                                FlappyMoteFeed moteFeed,
                                FlappyFlapSound flapSound)
        {
            _playerInputManager = playerInputManager;
            _playerContext = playerContext;
            _entityRegistry = entityRegistry;
            _chaserView = chaserView;
            _rules = rules;
            _moteFeed = moteFeed;
            _flapSound = flapSound;
        }

        /// <summary>날갯짓. 와이어에는 기존 Jump 입력으로 실린다 — 서버 입력 버퍼는 그대로 쓴다.</summary>
        public void Flap()
        {
            _playerInputManager.SetJump(true);
            //  누른 순간 소리 — 날갯짓이 먹히지 않는 때(출발 전·기절·결승 뒤)는 소리 쪽이 거른다.
            _flapSound.OnFlap();
            _hint.Count();
            _showFlapHint.Value = _hint.Visible;
        }

        /// <summary>
        /// 대시. 게이지가 덜 찼으면 아무 일도 하지 않는다 — 눌러도 안 나가는 것을 화면이 먼저
        /// 알려주는 편이, 보내 놓고 서버가 거절해 되돌아오는 것보다 낫다.
        /// (자격의 권위는 여전히 서버다. 여기서는 헛된 입력만 줄인다.)
        /// </summary>
        public void Dash()
        {
            if (_canDash.Value)
            {
                _playerInputManager.SetDash(true);
            }
        }

        /// <summary>내 새의 게이지를 읽어 온다. View가 매 프레임 부른다.</summary>
        public void Refresh()
        {
            var entity = string.IsNullOrEmpty(_playerContext.entityId)
                ? null
                : _entityRegistry.Get(_playerContext.entityId);

            float charge = entity?.Get<FlappyDash>()?.Charge ?? 0f;
            int stacks = (int)charge;
            _dashStacks.Value = stacks;
            _dashCharge.Value = charge;
            _canDash.Value = stacks >= 1;

            float remaining = entity?.Get<FlappyDash>()?.DashRemaining ?? 0f;
            _dashSeconds = remaining > 0f ? UnityEngine.Mathf.Max(_dashSeconds, remaining) : 0f;
            _dashLeft.Value = remaining > 0f ? remaining / _dashSeconds : 0f;

            _chaserGap.Value = entity == null
                ? 0f
                : (entity.Get<GameFramework.World.Transform>()?.Position.X ?? 0f) - _chaserView.X;

            _showDash.Value = _rules.ManualDash;
            _showChaserGap.Value = _rules.Chaser;
        }

        /// <summary>데스크톱 편의: Space는 날갯짓, Shift/D는 대시. View가 매 프레임 부른다.</summary>
        public void PollKeyboard()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            if (keyboard.spaceKey.wasPressedThisFrame)
            {
                Flap();
            }

            if (keyboard.leftShiftKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame)
            {
                Dash();
            }
        }
    }
}
