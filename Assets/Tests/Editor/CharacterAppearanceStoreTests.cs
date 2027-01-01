using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using R3;

namespace LOP.Tests
{
    /// <summary>로비가 보는 "내 캐릭터 외형" — 조회·변경 응답 반영. 실패하면 이전 값을 그대로 둔다(EconomyStore와 같은 규칙).</summary>
    public class CharacterAppearanceStoreTests
    {
        private sealed class FakeUserDataStore : IUserDataStore
        {
            public User user { get; set; }
            public UserProfile userProfile { get; set; }
            public ReadOnlyReactiveProperty<UserLocation> userLocation => null;
            public IReadOnlyDictionary<int, UserRating> userRatingByQueueId => null;
            public void Clear() { }
        }

        private static CharacterAppearanceStore NewStore(Func<string, CancellationToken, UniTask<CharacterAppearanceResponse>> fetch) =>
            new CharacterAppearanceStore(new FakeUserDataStore { user = new User { id = "me" } }, fetch);

        private static CharacterAppearanceResponse Ok(int skin, int hair) => new CharacterAppearanceResponse
        {
            code = ResponseCode.SUCCESS,
            characterAppearance = new CharacterAppearanceDto { skinColorId = skin, hairColorId = hair },
        };

        [Test]
        public void 받기_전엔_0이다()
        {
            Assert.AreEqual(default(CharacterAppearance), NewStore((_, __) => UniTask.FromResult(Ok(1, 1))).Current.CurrentValue);
        }

        [Test]
        public void 조회가_성공하면_반영한다()
        {
            var store = NewStore((_, __) => UniTask.FromResult(Ok(103, 202)));

            store.RefreshAsync(CancellationToken.None).Forget();

            Assert.AreEqual(new CharacterAppearance(103, 202), store.Current.CurrentValue);
        }

        [Test]
        public void 부위_번호를_받고_칸이_없는_옛_백엔드면_모른다고_한다()
        {
            var response = Ok(103, 202);
            var store = NewStore((_, __) => UniTask.FromResult(response));
            store.RefreshAsync(CancellationToken.None).Forget();
            Assert.IsFalse(store.KnowsParts);

            response = Ok(103, 202);
            (response.characterAppearance.headShapeId, response.characterAppearance.faceStyleId, response.characterAppearance.hairStyleId) = (301, 402, 502);
            store.RefreshAsync(CancellationToken.None).Forget();
            Assert.IsTrue(store.KnowsParts);
            Assert.AreEqual(new CharacterAppearance(103, 202, 0, 301, 402, 502), store.Current.CurrentValue);
        }

        [Test]
        public void 조회가_실패하면_이전_값을_유지한다()
        {
            var response = Ok(103, 202);
            var store = NewStore((_, __) => UniTask.FromResult(response));
            store.RefreshAsync(CancellationToken.None).Forget();

            response = new CharacterAppearanceResponse { code = ResponseCode.USER_NOT_EXIST };
            store.RefreshAsync(CancellationToken.None).Forget();

            Assert.AreEqual(new CharacterAppearance(103, 202), store.Current.CurrentValue);
        }

        [Test]
        public void 변경_응답을_반영하고_거절이면_그대로다()
        {
            var store = NewStore((_, __) => UniTask.FromResult(Ok(101, 201)));

            store.Apply(Ok(104, 203));
            Assert.AreEqual(new CharacterAppearance(104, 203), store.Current.CurrentValue);

            store.Apply(new CharacterAppearanceResponse { code = ResponseCode.INVALID_APPEARANCE_COLOR });
            Assert.AreEqual(new CharacterAppearance(104, 203), store.Current.CurrentValue);
        }

        //  조회가 떠난 뒤 변경이 먼저 반영되면, 늦게 온 조회는 낡은 값이다 — 덮지 않는다.
        [Test]
        public void 변경_뒤에_도착한_옛_조회는_버린다()
        {
            var pending = new UniTaskCompletionSource<CharacterAppearanceResponse>();
            var store = NewStore((_, __) => pending.Task);

            store.RefreshAsync(CancellationToken.None).Forget();
            store.Apply(Ok(105, 204));
            pending.TrySetResult(Ok(101, 201));

            Assert.AreEqual(new CharacterAppearance(105, 204), store.Current.CurrentValue);
        }

        //  변경 응답을 잃으면 서버 값을 다시 받는다 — 변경 전에 떠난 조회가 그보다 늦게 와도 덮지 않는다.
        [Test]
        public void 다시_받은_값을_먼저_떠난_조회가_덮지_않는다()
        {
            var old = new UniTaskCompletionSource<CharacterAppearanceResponse>();
            int asked = 0;
            var store = NewStore((_, __) => asked++ == 0 ? old.Task : UniTask.FromResult(Ok(105, 204)));

            store.RefreshAsync(CancellationToken.None).Forget();
            store.ReloadAsync().Forget();
            old.TrySetResult(Ok(101, 201));

            Assert.AreEqual(new CharacterAppearance(105, 204), store.Current.CurrentValue);
        }

        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(null, false, Description = "이 칸이 없는 옛 서버 — 고르기 화면을 띄우지 않는다")]
        public void 고른_적_없다고_서버가_알려_줄_때만_골라야_한다(bool? chosen, bool needs)
        {
            var response = Ok(101, 201);
            response.bodyStyleChosen = chosen;
            var store = NewStore((_, __) => UniTask.FromResult(response));
            Assert.IsFalse(store.NeedsBodyStyleChoice.CurrentValue, "받기 전엔 모른다");

            store.RefreshAsync(CancellationToken.None).Forget();

            Assert.AreEqual(needs, store.NeedsBodyStyleChoice.CurrentValue);
        }
    }
}
