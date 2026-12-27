using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using R3;

namespace LOP.UI
{
    public enum CharacterSelectState
    {
        /// <summary>고를 일이 없다 — 평소 로비.</summary>
        Off,

        /// <summary>골라야 하지만 하던 경기가 있는지 아직 모른다 — 로비 홈을 비춰 주지 않고 기다린다.</summary>
        Waiting,

        /// <summary>고르기 화면이 떠 있다.</summary>
        Open,
    }

    /// <summary>
    /// 첫 선수 고르기. 고른 적 없는 계정이 로비에서 쉬고 있을 때만 연다 — 하던 경기가 먼저다.
    /// 띄울지는 로비에 들어올 때 한 번만 정한다 — 이번에 못 띄웠으면 다음 로비에서 다시 본다.
    /// </summary>
    public sealed class CharacterSelectViewModel : IDisposable
    {
        public const string SaveFailedText = "저장하지 못했어요. 다시 눌러 주세요.";

        //  위치 조회가 한 번에 안 되면 재시도 사이에만 2초를 쉰다 — 그보다 짧게 잡아, 위치를 모르는 채로 열지 않는다.
        private const float MaxWaitSeconds = 1.5f;

        private readonly CharacterAppearanceStore _appearance;
        private readonly IUserDataStore _users;
        private readonly Func<string, SetCharacterAppearanceRequest, CancellationToken, UniTask<CharacterAppearanceResponse>> _setAppearance;
        private readonly CompositeDisposable _subscriptions = new();
        private readonly ReactiveProperty<CharacterSelectState> _state = new(CharacterSelectState.Off);
        private readonly ReactiveProperty<ChibiBodyStyle?> _chosen = new(null);
        private readonly ReactiveProperty<bool> _busy = new(false);
        private readonly ReactiveProperty<string> _message = new(string.Empty);
        private bool _disposed;

        public IReadOnlyList<ChibiBodyStyle> Candidates => ChibiBodyStyles.All;
        public ReadOnlyReactiveProperty<CharacterSelectState> State => _state;

        /// <summary>누른 선수. 처음엔 아무도 아니다.</summary>
        public ReadOnlyReactiveProperty<ChibiBodyStyle?> Chosen => _chosen;
        public ReadOnlyReactiveProperty<bool> Busy => _busy;
        public ReadOnlyReactiveProperty<string> Message => _message;

        [VContainer.Inject]
        public CharacterSelectViewModel(CharacterAppearanceStore appearance, IUserDataStore users, MatchmakingViewModel matchmaking)
            : this(appearance, users, matchmaking.Flow, null)
        {
            GiveUpLaterAsync().Forget();
        }

        /// <param name="setAppearance">(userId, 요청, ct) → 외형 저장. 시험이 가짜를 꽂는다. 기본은 WebAPI.SetCharacterAppearance.</param>
        public CharacterSelectViewModel(CharacterAppearanceStore appearance, IUserDataStore users, Observable<LobbyFlow> flow,
            Func<string, SetCharacterAppearanceRequest, CancellationToken, UniTask<CharacterAppearanceResponse>> setAppearance)
        {
            _appearance = appearance;
            _users = users;
            _setAppearance = setAppearance ?? WebAPI.SetCharacterAppearance;
            if (!appearance.NeedsBodyStyleChoice.CurrentValue) return;
            _state.Value = CharacterSelectState.Waiting;
            flow.Subscribe(OnFlow).AddTo(_subscriptions);
        }

        private void OnFlow(LobbyFlow flow)
        {
            if (flow == LobbyFlow.Busy) _state.Value = CharacterSelectState.Off;
            else if (flow == LobbyFlow.Idle && _state.Value == CharacterSelectState.Waiting) _state.Value = CharacterSelectState.Open;
        }

        private async UniTaskVoid GiveUpLaterAsync()
        {
            await UniTask.Delay(TimeSpan.FromSeconds(MaxWaitSeconds));
            if (!_disposed) GiveUpWaiting();
        }

        /// <summary>하던 경기가 있는지 확인이 늦으면 빈 무대를 두지 않고 평소 로비를 보인다.</summary>
        public void GiveUpWaiting()
        {
            if (_state.Value == CharacterSelectState.Waiting) _state.Value = CharacterSelectState.Off;
        }

        /// <summary>저장에 실패했을 때만 — 이번엔 넘어가고 다음 로비에서 다시 고른다.</summary>
        public void Skip()
        {
            if (!_busy.Value && !string.IsNullOrEmpty(_message.Value)) _state.Value = CharacterSelectState.Off;
        }

        public void Choose(ChibiBodyStyle style)
        {
            if (_busy.Value) return;
            _chosen.Value = style;
            _message.Value = string.Empty;
        }

        public async UniTask ConfirmAsync()
        {
            //  로비를 떠나도 끝까지 기다린다 — 저장된 선택과 앱 범위 스토어가 어긋나지 않게.
            string userId = _users.user?.id;
            if (_busy.Value || _chosen.Value is not ChibiBodyStyle style || string.IsNullOrEmpty(userId)) return;

            _busy.Value = true;
            _message.Value = string.Empty;
            CharacterAppearanceResponse response = null;
            try
            {
                var stored = _appearance.Current.CurrentValue;
                response = await _setAppearance(userId, new SetCharacterAppearanceRequest
                {
                    skinColorId = stored.SkinColorId,
                    hairColorId = stored.HairColorId,
                    bodyStyleId = (int)style,
                    bodyStyleChosen = true,
                }, CancellationToken.None);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning($"[CharacterSelectViewModel] Failed to save. error: {e.Message}");
            }

            _appearance.Apply(response);
            if (_disposed) return;
            _busy.Value = false;
            if (response != null && response.code == ResponseCode.SUCCESS) _state.Value = CharacterSelectState.Off;
            else _message.Value = SaveFailedText;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _subscriptions.Dispose();
            _state.Dispose();
            _chosen.Dispose();
            _busy.Dispose();
            _message.Dispose();
        }
    }
}
