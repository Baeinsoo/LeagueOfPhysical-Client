using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using LOP.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    /// <summary>선수 소개 지휘 — 제때 시작하고, 끝나거나 중간에 닫혀도 카메라·해·숨긴 몸·숨긴 창이 모두 돌아온다.</summary>
    public class MatchLineupDirectorTests
    {
        private sealed class FakeTicker : GameFramework.Runner.ITickUpdater
        {
            public event Action<long> onTick { add { } remove { } }
            public long tick => 0;
            public double interval { get; set; } = 0.02;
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

        private sealed class FakeStage : IMatchLineupStage
        {
            public Camera Camera { get; set; }
            public Vector3 Center => new Vector3(0f, 0f, 20f);
            public float FacingYaw => 180f;
            public Vector3 SunAngles => new Vector3(38f, 52f, 0f);
            public int SideOf(string entityId) => 0;
        }

        private sealed class FakeWindows : IWindowManager
        {
            public int Opened;
            public T Open<T>() where T : UIView { Opened++; return null; }
            public IDisposable RegisterViewFactory<T>(Func<T> factory) where T : UIView => null;
            public void Close(UIView view) { }
            public bool Back() => false;
            public UniTask<TResult> OpenModalAsync<TView, TResult>() where TView : UIView, IResultView<TResult> => default;
        }

        private sealed class FakeRoom : IRoomDataStore
        {
            public Room room { get; set; }
            public Match match { get; set; } = new Match { rounds = new[] { new MatchRound { gameModeId = 11 } } };
            public void Clear() { }
        }

        private sealed class FakeGameData : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; } = "0";
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private GameObject _camera, _sun, _body;
        private Camera _cam;
        private FakeTicker _ticker;
        private MatchStartState _start;
        private MatchLineupState _state;
        private FakeWindows _windows;
        private GameFramework.World.EntityRegistry _registry;
        private MatchLineupDirector _director;

        [SetUp]
        public void SetUp()
        {
            _camera = new GameObject("cam");
            _cam = _camera.AddComponent<Camera>();
            _cam.fieldOfView = 50f;
            _sun = new GameObject("sun");
            _sun.AddComponent<Light>().type = LightType.Directional;
            _sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            _body = GameObject.CreatePrimitive(PrimitiveType.Cube);

            _ticker = new FakeTicker();
            _start = new MatchStartState();
            _state = new MatchLineupState();
            _windows = new FakeWindows();
            _registry = new GameFramework.World.EntityRegistry();
            for (int i = 0; i < 8; i++)
            {
                var e = new GameFramework.World.Entity(i.ToString());
                e.Add(new PlayerLook(null, "선수" + i, 1));
                _registry.Add(e);
            }
            _director = new MatchLineupDirector(_start, new FakeRunner { tickUpdater = _ticker }, _registry, new ActorRegistry(),
                new FakeGameData(), new FakeRoom(), null, null, new FakeStage { Camera = _cam }, _state, _windows);
        }

        [TearDown]
        public void TearDown()
        {
            _director.Dispose();
            foreach (var go in new[] { _camera, _sun, _body }) UnityEngine.Object.DestroyImmediate(go);
        }

        private void At(double seconds)
        {
            _ticker.elapsedTime = seconds;
            _director.Step();
        }

        private void AssertRestored()
        {
            Assert.IsFalse(_state.Active);
            Assert.AreEqual(50f, _cam.fieldOfView, 1e-3);
            Assert.Less(Quaternion.Angle(Quaternion.Euler(50f, -30f, 0f), _sun.transform.rotation), 0.1f);
            Assert.IsNull(GameObject.Find("MatchLineup"));
        }

        [Test]
        public void 소개_시각에_시작해_끝나면_모두_돌려놓는다()
        {
            At(19.0);
            Assert.IsFalse(_state.Active, "출발이 안 정해졌다");
            _start.Update(1469, 1, 1);
            At(19.9);
            Assert.IsFalse(_state.Active, "아직 이르다");
            At(20.1);
            Assert.IsTrue(_state.Active);
            Assert.AreEqual(8, _state.Players.Count);
            Assert.AreEqual(1, _windows.Opened);
            Assert.AreEqual(36f, _cam.fieldOfView, 1e-3);
            At(22.0);
            Assert.AreEqual(2, _state.Index);
            Assert.AreEqual(17.5f, _cam.transform.position.z, 1e-3, "선수 앞 2.5m");
            At(26.4);
            AssertRestored();
            Assert.Greater(_state.Flash, 0f, "하얀 덮개는 잠깐 더 남는다");
            At(26.6);
            Assert.AreEqual(0f, _state.Flash);
        }

        [Test]
        public void 소개_중에_판이_닫혀도_돌려놓는다()
        {
            _start.Update(1469, 1, 1);
            At(21.0);
            Assert.IsTrue(_state.Active);
            _director.Dispose();
            AssertRestored();
        }

        [Test]
        public void 늦게_들어오면_소개하지_않는다()
        {
            _start.Update(1469, 1, 1);
            At(23.0);
            Assert.IsFalse(_state.Active);
            Assert.AreEqual(0, _windows.Opened);
            At(20.5);
            Assert.IsFalse(_state.Active, "한 번 건너뛰었으면 다시 켜지 않는다");
        }

        [Test]
        public void 소개_중에_선수가_나가도_명단은_그대로다()
        {
            _start.Update(1469, 1, 1);
            At(20.5);
            _registry.Remove("3");
            At(23.0);
            Assert.AreEqual(8, _state.Players.Count);
            Assert.AreEqual(3, _state.Index);
        }

        [Test]
        public void 실제_몸은_소개_동안만_안_그린다()
        {
            var set = new LineupSet(new FakeStage(), new List<LineupPlayer>(), null);
            set.Hide(_body);
            Assert.IsTrue(_body.GetComponent<Renderer>().forceRenderingOff);
            set.Dispose();
            Assert.IsFalse(_body.GetComponent<Renderer>().forceRenderingOff);
        }

        [Test]
        public void 자막이_떠_있는_동안_다른_창을_가리고_닫히면_되돌린다()
        {
            var band = new VisualElement();
            var hud = new VisualElement();
            band.Add(hud);
            var root = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/MatchLineup/MatchLineupView.uxml").Instantiate();
            band.Add(root);
            _state.Active = true;
            _state.Players = LineupRoster.Build(_registry.All, "0", _ => 0);
            var view = new MatchLineupView(new MatchLineupViewModel(_state));
            view.Initialize(root);
            view.OnOpen();
            Assert.AreEqual(Visibility.Hidden, hud.style.visibility.value);
            Assert.AreEqual("1", root.Q<Label>("lineup-number").text);
            Assert.AreEqual("선수0", root.Q<Label>("lineup-name").text);
            Assert.IsTrue(root.Q("lineup-plate").ClassListContains("lineup-plate--me"));
            _state.Index = 1;
            view.Draw();
            Assert.IsFalse(root.Q("lineup-plate").ClassListContains("lineup-plate--me"));
            view.OnClose();
            Assert.AreEqual(StyleKeyword.Null, hud.style.visibility.keyword);
        }

        [Test]
        public void 인사는_미리_시작해_섞이고_끝나면_서_있는_자세로()
        {
            var g = new LineupGreeting { lead = 0.3f, seconds = 1.5f, speed = 1f };
            Assert.AreEqual(0f, g.WeightAt(-0.4), 1e-4);
            Assert.AreEqual(1f, g.WeightAt(0.0), 1e-4, "차례가 오면 이미 인사하는 중");
            Assert.AreEqual(0f, g.WeightAt(1.3), 1e-4);
        }

        [TestCase(1)]
        [TestCase(2)]
        public void 서_있기와_인사가_섞이는_동안에도_발이_바닥에_있다(int index)
        {
            var greeting = Resources.Load<LineupGreetings>(LineupGreetings.ResourcePath).greetings[index];
            var body = UnityEngine.Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(LobbyPlayer.ChibiKey));
            var player = LineupGreetingPlayer.TryCreate(body, greeting);
            try
            {
                var animator = body.GetComponentInChildren<Animator>();
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;   // 안 보이는 몸도 뼈를 움직이게
                //  에디트 모드에서는 동작 그래프가 저절로 안 돈다 — 꺼내서 직접 계산시킨다.
                var graph = (UnityEngine.Playables.PlayableGraph)typeof(LineupGreetingPlayer)
                    .GetField("graph", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(player);
                foreach (float weight in new[] { 0f, 0.3f, 0.7f, 1f })
                {
                    double t = weight * 0.15 - greeting.lead;
                    Assert.AreEqual(weight, greeting.WeightAt(t), 0.01f);
                    player.Sample(t);
                    graph.Evaluate(0.02f);
                    foreach (var bone in new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
                        Assert.Less(animator.GetBoneTransform(bone).position.y, 0.16f, $"섞는 정도 {weight}, {bone}");
                }
            }
            finally
            {
                player.Dispose();
                UnityEngine.Object.DestroyImmediate(body);
            }
        }

        [Test]
        public void 인사_목록이_채워져_있고_옆_사람과_겹치지_않는다()
        {
            var greetings = Resources.Load<LineupGreetings>(LineupGreetings.ResourcePath);
            Assert.IsNotNull(greetings);
            Assert.GreaterOrEqual(greetings.greetings.Length, 3);
            for (int i = 0; i < 8; i++)
            {
                Assert.IsNotNull(greetings.For(default, i).clip, $"{i}번 인사");
                Assert.AreNotSame(greetings.For(default, i), greetings.For(default, i + 1));
            }
        }
    }
}
