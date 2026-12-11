using NUnit.Framework;

namespace LOP.Tests
{
    public class SkydiveServerSaveTests
    {
        private static GameFramework.World.Entity DiverWithSave()
        {
            var e = new GameFramework.World.Entity("d");
            e.Add(new SkydiveSave());
            e.Add(new SkydiveServerSave());
            e.Add(new FinishPlacement());
            return e;
        }

        [Test]
        public void ApplyServerOnlyValues_WritesServerSave()
        {
            var e = DiverWithSave();
            GameEntityMessageHandler.ApplyServerOnlyValues(e, new EntitySnap { savePadId = 5 });
            Assert.AreEqual(5, e.Get<SkydiveServerSave>().PadId);
            Assert.IsTrue(e.Get<SkydiveServerSave>().Received);
        }

        [Test]
        public void ApplyServerOnlyValues_LeavesPredictedSaveAlone()
        {
            var e = DiverWithSave();
            e.Get<SkydiveSave>().PadId = 2;
            GameEntityMessageHandler.ApplyServerOnlyValues(e, new EntitySnap { savePadId = 5 });
            Assert.AreEqual(2, e.Get<SkydiveSave>().PadId);
        }

        [Test]
        public void ServerSave_SurvivesWorldLoadState()
        {
            SkydiveCorrectionFixture.Handler(out var world, out var diver);
            diver.Add(new SkydiveSave());
            var server = new SkydiveServerSave();
            diver.Add(server);
            diver.Get<SkydiveSave>().PadId = 1;
            world.SaveState(10);
            diver.Get<SkydiveSave>().PadId = 7;
            server.PadId = 9;
            server.Received = true;
            world.LoadState(10);
            Assert.AreEqual(1, diver.Get<SkydiveSave>().PadId, "예측 값은 되감긴다(대조)");
            Assert.AreEqual(9, diver.Get<SkydiveServerSave>().PadId);
            Assert.IsTrue(diver.Get<SkydiveServerSave>().Received);
        }

        [Test]
        public void SkydiveDiver_HasFinishPlacement()
        {
            var registry = new GameFramework.World.EntityRegistry();
            var creator = new SkydivePlayerCreator(new FakeGameDataStore(), new PlayerContext(), registry,
                SkydiveCorrectionFixture.Config());
            creator.Create(new CharacterCreationData { entityId = "me", visualId = "v" });
            var diver = registry.Get("me");
            Assert.IsNotNull(diver.Get<FinishPlacement>());
            Assert.IsNotNull(diver.Get<SkydiveServerSave>());
        }

        private sealed class FakeGameDataStore : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; }
            public string formerEntityId { get; set; }
            public void Clear() { }
        }
    }
}
