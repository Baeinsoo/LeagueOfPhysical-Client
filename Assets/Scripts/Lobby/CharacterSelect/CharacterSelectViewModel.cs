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
    /// 저장에 성공하면 스토어의 "고른 적 있음"이 바뀌어 저절로 닫힌다.
    /// </summary>
    public sealed class CharacterSelectViewModel : IDisposable
    {
        public const string SaveFailedText = "저장하지 못했어요. 다시 눌러 주세요.";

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
        }

        /// <param name="setAppearance">(userId, 요청, ct) → 외형 저장. 시험이 가짜를 꽂는다. 기본은 WebAPI.SetCharacterAppearance.</param>
        public CharacterSelectViewModel(CharacterAppearanceStore appearance, IUserDataStore users, Observable<LobbyFlow> flow,
            Func<string, SetCharacterAppearanceRequest, CancellationToken, UniTask<CharacterAppearanceResponse>> setAppearance)
        {
            _appearance = appearance;
            _users = users;
            _setAppearance = setAppearance ?? WebAPI.SetCharacterAppearance;
            appearance.NeedsBodyStyleChoice.CombineLatest(flow, StateOf).Subscribe(s => _state.Value = s).AddTo(_subscriptions);
        }

        private static CharacterSelectState StateOf(bool needsChoice, LobbyFlow flow)
        {
            if (!needsChoice || flow == LobbyFlow.Busy) return CharacterSelectState.Off;
            return flow == LobbyFlow.Idle ? CharacterSelectState.Open : CharacterSelectState.Waiting;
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
            if (response == null || response.code != ResponseCode.SUCCESS) _message.Value = SaveFailedText;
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
