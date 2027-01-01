using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using R3;

namespace LOP
{
    /// <summary>
    /// "내 캐릭터 외형"(피부·머리 색 번호, 캐릭터 번호, 부위 번호). 앱 범위 — 입장 때 받고 라커룸 변경 응답을 반영한다(ADR 0021).
    /// 조회가 실패하면 이전 값을 그대로 둔다. 받기 전엔 0(모름) — 그리는 쪽이 기본값으로 그린다.
    /// </summary>
    public class CharacterAppearanceStore : IDisposable
    {
        private readonly IUserDataStore _users;
        private readonly Func<string, CancellationToken, UniTask<CharacterAppearanceResponse>> _fetch;
        private readonly ReactiveProperty<CharacterAppearance> _current = new(default);
        private readonly ReactiveProperty<bool> _needsBodyStyleChoice = new(false);

        //  변경 응답을 반영할 때마다 올린다 — 그 전에 떠난 조회가 늦게 도착하면 낡은 값이라 버린다.
        private int _changes;

        public ReadOnlyReactiveProperty<CharacterAppearance> Current => _current;

        /// <summary>라커룸이 고른 것을 저장하는 중인가. 화면을 닫아도 저장은 이어지므로 화면이 아니라 여기 둔다 —
        /// 다시 연 화면이 끝나기 전의 낡은 값을 실어 보내 앞 선택을 지우지 않게.</summary>
        public ReactiveProperty<bool> SavingLook { get; } = new(false);

        /// <summary>캐릭터를 직접 고른 적이 없다고 서버가 알려 줬나. 모르면(못 받음·옛 백엔드) false — 고르기 화면을 띄우지 않는다.</summary>
        public ReadOnlyReactiveProperty<bool> NeedsBodyStyleChoice => _needsBodyStyleChoice;

        /// <summary>백엔드가 얼굴형·눈코입·머리 모양 칸을 아는가. 모르는 백엔드에 그 칸을 보내면 거절당한다.</summary>
        public bool KnowsParts { get; private set; }

        [VContainer.Inject]
        public CharacterAppearanceStore(IUserDataStore users) : this(users, WebAPI.GetCharacterAppearance)
        {
        }

        /// <param name="fetch">(userId, ct) → 내 외형 조회. 시험이 가짜를 꽂는다.</param>
        public CharacterAppearanceStore(IUserDataStore users, Func<string, CancellationToken, UniTask<CharacterAppearanceResponse>> fetch)
        {
            _users = users;
            _fetch = fetch ?? WebAPI.GetCharacterAppearance;
        }

        /// <summary>받았으면(또는 더 새 값이 이미 있으면) true. 실패하면 이전 값을 그대로 둔다.</summary>
        public async UniTask<bool> RefreshAsync(CancellationToken cancellationToken)
        {
            string userId = _users.user?.id;
            if (string.IsNullOrEmpty(userId)) return false;

            int startedAt = _changes;
            try
            {
                var response = await _fetch(userId, cancellationToken);
                if (cancellationToken.IsCancellationRequested) return false;
                if (_changes != startedAt) return true;
                if (TrySet(response)) return true;
                UnityEngine.Debug.LogWarning($"[CharacterAppearanceStore] Failed to refresh. code: {response?.code}");
                return false;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning($"[CharacterAppearanceStore] Failed to refresh. error: {e.Message}");
                return false;
            }
        }

        /// <summary>변경이 됐는지 모를 때(응답을 잃음) 서버 값을 다시 받는다. 변경보다 먼저 떠난 조회가 뒤늦게 덮지 않게 버리고,
        /// 화면이 닫혀도 끝까지 받는다.</summary>
        public UniTask<bool> ReloadAsync()
        {
            _changes++;
            return RefreshAsync(CancellationToken.None);
        }

        /// <summary>변경 응답 반영. 거절 응답이면 아무것도 안 바뀐다.</summary>
        public void Apply(CharacterAppearanceResponse response)
        {
            if (TrySet(response)) _changes++;
        }

        private bool TrySet(CharacterAppearanceResponse response)
        {
            if (response == null || response.code != ResponseCode.SUCCESS || response.characterAppearance == null) return false;
            var dto = response.characterAppearance;
            KnowsParts = dto.headShapeId.HasValue && dto.faceStyleId.HasValue && dto.hairStyleId.HasValue;
            _current.Value = new CharacterAppearance(dto.skinColorId, dto.hairColorId, dto.bodyStyleId,
                dto.headShapeId ?? 0, dto.faceStyleId ?? 0, dto.hairStyleId ?? 0);
            _needsBodyStyleChoice.Value = response.bodyStyleChosen == false;
            return true;
        }

        public void Dispose()
        {
            _current.Dispose();
            SavingLook.Dispose();
            _needsBodyStyleChoice.Dispose();
        }
    }
}
