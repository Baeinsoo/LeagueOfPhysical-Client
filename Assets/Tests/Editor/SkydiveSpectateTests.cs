using GameFramework.World;
using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>스카이다이브 관전 — 땅에 가장 가까운(y가 낮은) 사람이 선두다.</summary>
    public class SkydiveSpectateTests
    {
        private sealed class FakeGameDataStore : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; }
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private static Entity Diver(string id, float y, int placement = 0, bool finished = false)
        {
            var e = new Entity(id);
            e.Add(new EntityKind(EntityType.Character));
            e.Add(new GameFramework.World.Transform { Position = new System.Numerics.Vector3(0f, y, 0f) });
            e.Add(new FinishState());
            e.Add(new FinishPlacement { Value = placement });
            if (finished)
            {
                e.Get<FinishState>().FinishedTick = 100;
            }
            return e;
        }

        [Test]
        public void Candidates_LowestFirst()
        {
            var registry = new EntityRegistry();
            registry.Add(Diver("me", 500f));
            registry.Add(Diver("a", 300f));
            registry.Add(Diver("b", 100f));
            registry.Add(Diver("c", 200f));
            var spectate = new SkydiveSpectate(registry, new FakeGameDataStore { userEntityId = "me" });

            spectate.Refresh(0f);

            CollectionAssert.AreEqual(new[] { "b", "c", "a", "me" }, spectate.Candidates);
        }

        [Test]
        public void 쓰러진_남은_후보에서_빠진다_나는_남는다()
        {
            var registry = new EntityRegistry();
            registry.Add(Diver("me", 500f));
            registry.Add(Diver("a", 300f));
            var crashed = Diver("b", 0f);
            crashed.Add(new SkydiveDowned());
            registry.Add(crashed);
            var spectate = new SkydiveSpectate(registry, new FakeGameDataStore { userEntityId = "me" });

            spectate.Refresh(0f);
            CollectionAssert.AreEqual(new[] { "a", "me" }, spectate.Candidates);

            registry.Get("me").Add(new SkydiveDowned());
            spectate.Refresh(0f);
            CollectionAssert.Contains(spectate.Candidates, "me");
        }

        [Test]
        public void Finished_Excluded()
        {
            var registry = new EntityRegistry();
            registry.Add(Diver("me", 500f));
            registry.Add(Diver("done", 0f, placement: 1));
            registry.Add(Diver("a", 300f));
            var spectate = new SkydiveSpectate(registry, new FakeGameDataStore { userEntityId = "me" });

            spectate.Refresh(0f);

            CollectionAssert.AreEqual(new[] { "a", "me" }, spectate.Candidates);
        }

        [Test]
        public void WhileRunning_WatchesMe()
        {
            var registry = new EntityRegistry();
            registry.Add(Diver("me", 500f));
            registry.Add(Diver("a", 100f));
            var spectate = new SkydiveSpectate(registry, new FakeGameDataStore { userEntityId = "me" });

            spectate.Refresh(0f);

            Assert.AreEqual("me", spectate.Current);
        }

        [Test]
        public void AfterFinish_HoldsMeThenLeader_ManualSurvives()
        {
            var registry = new EntityRegistry();
            registry.Add(Diver("me", 0f, placement: 1));
            registry.Add(Diver("a", 300f));
            registry.Add(Diver("b", 100f));
            var spectate = new SkydiveSpectate(registry, new FakeGameDataStore { userEntityId = "me" });

            spectate.Refresh(0f);
            Assert.AreEqual("me", spectate.Current);
            spectate.Refresh(FlappySpectate.FinishHoldSeconds + 0.1f);
            Assert.AreEqual("b", spectate.Current);
            spectate.Next();
            Assert.AreEqual("a", spectate.Current);
            spectate.Refresh(0.02f);
            Assert.AreEqual("a", spectate.Current, "수동 선택 유지");
        }

        [Test]
        public void OtherDiver_PredictedFinishedButNoPlacement_StaysCandidate()
        {
            var registry = new EntityRegistry();
            registry.Add(Diver("me", 500f));
            registry.Add(Diver("pred", 1f, finished: true));
            var spectate = new SkydiveSpectate(registry, new FakeGameDataStore { userEntityId = "me" });

            spectate.Refresh(0f);

            CollectionAssert.AreEqual(new[] { "pred", "me" }, spectate.Candidates, "남의 예측 결승은 서버 등수가 아니라 믿지 않는다");
        }
    }
}
