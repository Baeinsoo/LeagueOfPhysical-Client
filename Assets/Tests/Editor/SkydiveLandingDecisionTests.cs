using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>클라는 내 몸의 착지 반죽만 직접 정한다 — 남의 반죽은 서버 확정을 받는다(스펙 §8.5).</summary>
    public class SkydiveLandingDecisionTests
    {
        private sealed class Store : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; }
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        [Test]
        public void 내_몸만_정하고_남의_몸은_정하지_않는다()
        {
            var store = new Store { userEntityId = "me" };
            var decides = SkydiveLifetimeScope.MineOnly(store);

            Assert.IsTrue(decides(new GameFramework.World.Entity("me")));
            Assert.IsFalse(decides(new GameFramework.World.Entity("other")));
        }

        [Test]
        public void 내_id가_나중에_정해져도_그때의_값으로_묻는다()
        {
            //  월드는 판 시작 전에 만들어지고 내 id는 그 뒤에 온다.
            var store = new Store();
            var decides = SkydiveLifetimeScope.MineOnly(store);
            store.userEntityId = "me";

            Assert.IsTrue(decides(new GameFramework.World.Entity("me")));
        }
    }
}
