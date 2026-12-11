using System;
using System.Threading.Tasks;
using GameFramework.World;
using LOP.UI;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>스카이다이브 정보 HUD 소스 — 진행 좌표는 −y(높이 올라갈수록 앞), 막대 눈금은 세이브 발판.</summary>
    public class SkydiveRaceHudSourceTests
    {
        private sealed class FakeGameDataStore : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; }
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private sealed class FakeTickUpdater : GameFramework.Runner.ITickUpdater
        {
            public event Action<long> onTick { add { } remove { } }
            public long tick { get; set; }
            public double interval { get; set; }
            public double elapsedTime { get; set; }
            public long processibleTick => 0;
            public double deltaTime => interval;
            public int catchUpCappedCount => 0;
            public long maxTicksBehind => 0;
            public bool isFaulted => false;
            public long faultedTick => 0;
            public void Run(long tick, double interval, double elapsedTime) { }
            public void Stop() { }
        }

        private sealed class FakeRunner : GameFramework.Runner.IRunner
        {
            public event Action<GameFramework.Runner.RunnerState> onGameStateChanged { add { } remove { } }
            public GameFramework.Runner.RunnerState gameState => GameFramework.Runner.RunnerState.Playing;
            public GameFramework.Runner.ITickUpdater tickUpdater { get; set; }
            public GameFramework.Netcode.INetworkTime networkTime => null;
            public bool initialized => true;
            public Task InitializeAsync() => Task.CompletedTask;
            public Task DeinitializeAsync() => Task.CompletedTask;
            public void Run(long tick, double interval, double elapsedTime) { }
            public void Stop() { }
            public void RegisterSystem<TPhase>(GameFramework.Runner.ITickSystem system) { }
            public void UnregisterSystem(GameFramework.Runner.ITickSystem system) { }
        }

        private EntityRegistry registry;
        private FinishLineBounds finish;
        private SavePadField pads;
        private SkydiveRaceHudSource source;

        [SetUp]
        public void SetUp()
        {
            registry = new EntityRegistry();
            finish = new FinishLineBounds(FinishAxis.Y);
            pads = new SavePadField();
            var start = new MatchStartState();
            start.Update(100, 2, 2);
            var runner = new FakeRunner { tickUpdater = new FakeTickUpdater { interval = 0.02d, elapsedTime = 5d } };
            source = new SkydiveRaceHudSource(registry, new ActorRegistry(), new FakeGameDataStore { userEntityId = "me" },
                                              start, runner, finish, pads);
            source.spawnTopY = () => 3000f;
            finish.Register(new Bounds(new Vector3(0f, -1f, 0f), new Vector3(10f, 2f, 10f)));
        }

        private void Diver(string id, float y, int placement = 0)
        {
            var e = new Entity(id);
            e.Add(new EntityKind(EntityType.Character));
            e.Add(new GameFramework.World.Transform { Position = new System.Numerics.Vector3(0f, y, 0f) });
            e.Add(new FinishPlacement { Value = placement });
            e.Add(new FinishState { FinishedTick = FinishState.NotFinished });
            registry.Add(e);
        }

        private RaceHudFrame Fill()
        {
            var frame = new RaceHudFrame();
            source.Fill(frame);
            return frame;
        }

        [Test]
        public void Progress_IsNegativeY()
        {
            Diver("me", 1500f);

            var frame = Fill();

            Assert.AreEqual(-1500f, frame.Birds[0].X, 1e-4f);
            Assert.AreEqual(-3000f, frame.StartX, 1e-4f);
            Assert.AreEqual(0f, frame.FinishX, 1e-4f, "결승 윗면(max.y = 0)이 먼저 닿는 면");
            Assert.IsTrue(frame.HasCourse);
        }

        [Test]
        public void SavePads_BecomeMarks()
        {
            pads.Add(1, new Bounds(new Vector3(0f, 2000f, 0f), Vector3.zero), "A");
            pads.Add(2, new Bounds(new Vector3(0f, 1000f, 0f), Vector3.zero), "B");
            Diver("me", 1500f);

            var frame = Fill();

            Assert.AreEqual(2, frame.Marks.Count);
            Assert.AreEqual(-2000f, frame.Marks[0], 1e-4f);
            Assert.AreEqual(-1000f, frame.Marks[1], 1e-4f);
        }

        [Test]
        public void Vertical_IsSet()
        {
            Diver("me", 1500f);

            Assert.IsTrue(Fill().Vertical);
        }

        [Test]
        public void NoSpawn_NoCourse()
        {
            source.spawnTopY = () => null;
            Diver("me", 1500f);

            RaceHudFrame frame = null;
            Assert.DoesNotThrow(() => frame = Fill());
            Assert.IsFalse(frame.HasCourse);
        }

        [Test]
        public void FinishAboveStart_NoCourse()
        {
            source.spawnTopY = () => -50f;
            Diver("me", 1500f);

            Assert.IsFalse(Fill().HasCourse);
        }

        [Test]
        public void SpawnLookup_WaitsForFinish_AndRunsOnce_WithValue()
        {
            finish.Unregister();
            int calls = 0;
            source.spawnTopY = () => { calls++; return 3000f; };
            Diver("me", 1500f);

            Fill();
            Assert.AreEqual(0, calls, "맵(결승선)이 오기 전엔 찾지 않는다");

            finish.Register(new Bounds(new Vector3(0f, -1f, 0f), new Vector3(10f, 2f, 10f)));
            Fill();
            var frame = Fill();
            Fill();

            Assert.AreEqual(1, calls);
            Assert.IsTrue(frame.HasCourse);
        }

        [Test]
        public void SpawnLookup_RunsOnce_EvenWhenNull()
        {
            int calls = 0;
            source.spawnTopY = () => { calls++; return null; };
            Diver("me", 1500f);

            Fill();
            var frame = Fill();
            Fill();

            Assert.AreEqual(1, calls);
            Assert.IsFalse(frame.HasCourse);
        }

        [Test]
        public void SpawnLookup_RetriesAfterOneSecond_WhenMapLate()
        {
            float? spawn = null;
            source.spawnTopY = () => spawn;
            Diver("me", 1500f);
            var ticker = (FakeTickUpdater)((FakeRunner)typeof(SkydiveRaceHudSource)
                .GetField("_runner", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .GetValue(source)).tickUpdater;

            Assert.IsFalse(Fill().HasCourse, "맵이 아직 없다");

            spawn = 3000f;
            Assert.IsFalse(Fill().HasCourse, "1초가 안 지났으면 다시 찾지 않는다");

            ticker.elapsedTime += 1.0d;
            Assert.IsTrue(Fill().HasCourse, "1초 뒤엔 다시 찾아 막대가 선다");
        }
    }
}
