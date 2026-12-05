using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using E = LOP.Elevator;

namespace LOP.Tests
{
    public class ElevatorHudTests
    {
        private sealed class FakeTickUpdater : GameFramework.Runner.ITickUpdater
        {
            public event Action<long> onTick { add { } remove { } }
            public long tick { get; set; }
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

        private sealed class FakeSession : GameFramework.ISession
        {
            public string sessionId => "s";
            public string userId => "u";
            public bool isConnected => true;
            public void Send<T>(T message, bool reliable = true) where T : GameFramework.IMessage { }
            public GameFramework.IMessage Receive() => null;
            public void Dispose() { }
        }

        private sealed class StubWorld : GameFramework.World.WorldBase
        {
            public StubWorld(GameFramework.World.EntityRegistry registry)
                : base(registry, new GameFramework.World.WorldEventBuffer()) { }
        }


        private readonly List<GameObject> spawned = new List<GameObject>();
        private PanelSettings panelSettings;

        [TearDown]
        public void TearDown()
        {
            foreach (var go in spawned) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            spawned.Clear();
            if (panelSettings != null) UnityEngine.Object.DestroyImmediate(panelSettings);
        }

        // ── 순수 값 ──

        [TestCase(0L, 3250L, "1:05")]
        [TestCase(0L, 3000L, "1:00")]
        [TestCase(0L, 500L, "0:10")]
        [TestCase(0L, 499L, "0:10", Description = "9.98초는 올림해 10초")]
        [TestCase(0L, 450L, "9")]
        [TestCase(0L, 1L, "1")]
        [TestCase(10L, 5L, "0", Description = "끝 틱이 지났으면 0")]
        [TestCase(0L, -1L, "", Description = "끝 틱이 아직 없다")]
        public void TimeLeft_Format(long now, long end, string expected)
        {
            Assert.AreEqual(expected, LOP.UI.ElevatorHudViewModel.TimeLeftText(now, end));
        }

        [Test]
        public void TimeLeft_Urgent_Under10s()
        {
            Assert.IsTrue(LOP.UI.ElevatorHudViewModel.TimeLeftUrgent(0, 450), "9초");
            Assert.IsTrue(LOP.UI.ElevatorHudViewModel.TimeLeftUrgent(0, 1));
            Assert.IsFalse(LOP.UI.ElevatorHudViewModel.TimeLeftUrgent(0, 500), "10초는 아직");
            Assert.IsFalse(LOP.UI.ElevatorHudViewModel.TimeLeftUrgent(0, 3000));
            Assert.IsFalse(LOP.UI.ElevatorHudViewModel.TimeLeftUrgent(0, -1), "끝 틱 없음");
        }

        [Test]
        public void ScoreRows_SortedByScore_ThenSeat()
        {
            var s = new E.ElevatorMatchState();
            s.Players["c"] = new E.ElevatorPlayer { EntityId = "c", Seat = 2, Score = 5 };
            s.Players["a"] = new E.ElevatorPlayer { EntityId = "a", Seat = 0, Score = 5 };
            s.Players["b"] = new E.ElevatorPlayer { EntityId = "b", Seat = 1, Score = 9 };
            s.Players["d"] = new E.ElevatorPlayer { EntityId = "d", Seat = 3, Score = 0 };
            var rows = LOP.UI.ElevatorHudViewModel.ScoreRows(s, id => id.ToUpper());
            Assert.AreEqual(new[] { "b", "a", "c", "d" }, rows.ConvertAll(r => r.entityId).ToArray());
            Assert.AreEqual("B", rows[0].name);
            Assert.AreEqual(9, rows[0].score);
        }

        [Test]
        public void CarryText_Empty_WhenNull()
        {
            Assert.AreEqual("", LOP.UI.ElevatorHudViewModel.CarryText(null));
            Assert.AreEqual("들고 있음: 5층 · 3kg", LOP.UI.ElevatorHudViewModel.CarryText(new E.ElevatorBox { Floor = 5, Weight = 3 }));
        }

        // ── 조작판 뷰: 실제 UXML을 화면판에 붙여 누른다 ──

        private class PadRig
        {
            public LOP.UI.ElevatorPadView View;
            public VisualElement Root;
            public PlayerInputManager Input;
            public InputBuffer Buffer;
            public FakeTickUpdater Clock;
            public int Leaves;
        }

        private PadRig BuildPad()
        {
            var registry = new GameFramework.World.EntityRegistry();
            var me = new GameFramework.World.Entity("me");
            var buffer = new InputBuffer();
            me.Add(buffer);
            me.Add(new GameFramework.World.Transform { Position = new System.Numerics.Vector3(0f, 0f, 0f) });
            registry.Add(me);
            var clock = new FakeTickUpdater { tick = 0, elapsedTime = 0 };
            var runner = new FakeRunner { tickUpdater = clock };
            var context = new PlayerContext { entityId = "me", session = new FakeSession() };
            var input = new PlayerInputManager(runner, context, null, registry, new InputBufferSystem(),
                new GameFramework.Netcode.SequenceBuffer<InputCommand>(128));

            var camGo = new GameObject("elevator-hud-camera");
            spawned.Add(camGo);
            var camera = camGo.AddComponent<Camera>();
            camGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var controller = camGo.AddComponent<CameraController>();
            typeof(CameraController).GetField("mainCamera", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(controller, camera);

            var state = new ElevatorClientState();
            var msg = new ElevatorStateToC { Version = 1, Phase = 1, StartTick = 0, Capacity = 7 };
            msg.Players.Add(new ElevatorPlayerWire { EntityId = "me", CarriedBoxId = -1 });
            state.Apply(msg);
            var world = new StubWorld(registry) { GameplayStartTick = 0 };
            var vm = new LOP.UI.ElevatorPadViewModel(input, controller, state, context, registry, world);

            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            var host = new GameObject("elevator-pad-host") { hideFlags = HideFlags.HideAndDontSave };
            spawned.Add(host);
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/ElevatorPad/ElevatorPad.uxml").Instantiate();
            document.rootVisualElement.Add(root);

            var rig = new PadRig { Input = input, Buffer = buffer, Clock = clock, Root = root };
            rig.View = new LOP.UI.ElevatorPadView(vm);
            rig.View.SetLeaveCallback(() => rig.Leaves++);
            rig.View.Initialize(root);
            rig.View.OnOpen();
            return rig;
        }

        private static void Submit(Button button)
        {
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = button;
            button.SendEvent(evt);
        }

        private static void Press(VisualElement element)
        {
            var mouse = new UnityEngine.Event { type = EventType.MouseDown, button = 0 };
            using var evt = PointerDownEvent.GetPooled(mouse);
            evt.target = element;
            element.SendEvent(evt);
        }

        private static InputCommand Step(PadRig rig)
        {
            rig.Input.Tick(rig.Clock.tick, 0.02f);
            var command = rig.Buffer.Current;
            rig.Clock.tick++;
            rig.Clock.elapsedTime += 0.02;
            return command;
        }

        [Test]
        public void PadView_GrabButton_SendsGrabOnce()
        {
            var rig = BuildPad();
            Assert.IsFalse(Step(rig).Grab, "누르기 전엔 없음(양성 대조)");
            Submit(rig.Root.Q<Button>("grab-button"));
            Assert.IsTrue(Step(rig).Grab, "누른 틱에 한 번");
            Assert.IsFalse(Step(rig).Grab, "다음 틱엔 없다");
            rig.View.Dispose();
        }

        [Test]
        public void PadView_Structure_LeaveAndGrabAreOutsideStickZone_AndLeaveClickFires()
        {
            var rig = BuildPad();
            var stick = rig.Root.Q("elevator-stick-zone");
            var leave = rig.Root.Q<Button>("leave-button");
            var grab = rig.Root.Q<Button>("grab-button");
            Assert.IsFalse(stick.Contains(leave), "나가기는 스틱 면 안이 아니다");
            Assert.IsFalse(stick.Contains(grab), "들기도");
            var bg = rig.Root.Q("joystick-bg");
            Assert.AreEqual(Visibility.Hidden, bg.resolvedStyle.visibility);

            Press(stick);
            Assert.AreEqual(Visibility.Visible, bg.resolvedStyle.visibility, "양성 대조 — 스틱 면을 누르면 스틱이 뜬다");
            Press(leave);
            Submit(leave);
            Assert.AreEqual(1, rig.Leaves, "나가기 클릭은 콜백까지 간다(캡처 시뮬은 아니고 구조 시험 — 버튼이 스틱 면 밖이라 캡처 대상이 아니다)");
            rig.View.Dispose();
        }

        [Test]
        public void PadView_PressOnLeave_DoesNotStartStick()
        {
            var rig = BuildPad();
            Press(rig.Root.Q<Button>("leave-button"));
            Press(rig.Root.Q<Button>("grab-button"));
            Assert.AreEqual(Visibility.Hidden, rig.Root.Q("joystick-bg").resolvedStyle.visibility, "버튼 누름은 스틱을 시작하지 않는다");
            rig.View.Dispose();
        }

        [Test]
        public void PadView_SpaceKey_PressesGrab()
        {
            //  에디터가 뒤에 있으면 가짜 키보드 입력이 버려져, 키 판정만 바꿔 끼운다. 키 이름은 상수로 못 박는다.
            Assert.AreEqual(UnityEngine.InputSystem.Key.Space, LOP.UI.ElevatorPadView.GrabKey);
            var rig = BuildPad();
            bool down = false;
            rig.View.GrabKeyDown = () => down;
            rig.View.PollGrabKey();
            Assert.IsFalse(Step(rig).Grab, "안 눌렀으면 없음(양성 대조)");
            down = true;
            rig.View.PollGrabKey();
            Assert.IsTrue(Step(rig).Grab, "키를 누르면 들기/놓기");
            rig.View.Dispose();
        }

        [Test]
        public void PadView_UxmlHasNamedParts_AndCatalogEntries()
        {
            var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/ElevatorPad/ElevatorPad.uxml").Instantiate();
            Assert.IsNotNull(root.Q("elevator-stick-zone"));
            Assert.IsNotNull(root.Q<Button>("grab-button"));
            Assert.IsNotNull(root.Q<Button>("leave-button"));
            var hud = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/ElevatorHud/ElevatorHud.uxml").Instantiate();
            Assert.IsNotNull(hud.Q<Label>("time-left"));
            Assert.IsNotNull(hud.Q("score-board"));
            Assert.IsNotNull(hud.Q<Label>("carry-text"));
            var catalog = AssetDatabase.LoadAssetAtPath<LOP.UI.UIViewCatalog>("Assets/UI/UIViewCatalog.asset");
            Assert.IsTrue(catalog.TryGet(nameof(LOP.UI.ElevatorPadView), out var pad) && pad.uxml != null && pad.uss != null);
            Assert.IsTrue(catalog.TryGet(nameof(LOP.UI.ElevatorHudView), out var h) && h.uxml != null && h.uss != null);
        }

        // ── 좌석 색·이름 재시도 상한 ──

        [Test]
        public void SeatColor_MapsEightSeatsToDistinctColors()
        {
            var seen = new HashSet<Color>();
            for (int seat = 0; seat < 8; seat++) seen.Add(LOP.UI.ElevatorHudViewModel.SeatColor(seat));
            Assert.AreEqual(8, seen.Count, "여덟 자리가 서로 다른 색");
            Assert.AreEqual(LOP.UI.ElevatorHudViewModel.SeatColor(0), LOP.UI.ElevatorHudViewModel.SeatColor(8), "넘치면 돌아간다");
        }

        [Test]
        public void HudView_RowChipUsesSeatColor()
        {
            var clock = new FakeTickUpdater { tick = 100, elapsedTime = 100 * 0.02 + 0.02 };
            var context = new PlayerContext { entityId = "me", session = new FakeSession() };
            var state = new ElevatorClientState();
            var msg = new ElevatorStateToC { Version = 1, Phase = 1, StartTick = 0, EndTick = 4000, Capacity = 7 };
            msg.Players.Add(new ElevatorPlayerWire { EntityId = "a", Seat = 0, Score = 1, CarriedBoxId = -1 });
            msg.Players.Add(new ElevatorPlayerWire { EntityId = "b", Seat = 2, Score = 5, CarriedBoxId = -1 });
            state.Apply(msg);
            var vm = new LOP.UI.ElevatorHudViewModel(state, context, new GameFramework.World.EntityRegistry(), new FakeRunner { tickUpdater = clock });
            var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/ElevatorHud/ElevatorHud.uxml").Instantiate();
            var view = new LOP.UI.ElevatorHudView(vm);
            view.Initialize(root);
            view.OnOpen();
            view.Refresh();
            var board = root.Q("score-board");
            Assert.AreEqual(LOP.UI.ElevatorHudViewModel.SeatColor(2), board[0].Q(className: "score-chip").resolvedStyle.backgroundColor, "1등(좌석 2) 줄의 칩");
            Assert.AreEqual(LOP.UI.ElevatorHudViewModel.SeatColor(0), board[1].Q(className: "score-chip").resolvedStyle.backgroundColor);
            view.Dispose();
        }

        [Test]
        public void NameFallbackRetry_StopsAfterAFewTries()
        {
            var clock = new FakeTickUpdater { tick = 100, elapsedTime = 2.02 };
            var context = new PlayerContext { entityId = "me", session = new FakeSession() };
            var state = new ElevatorClientState();
            var msg = new ElevatorStateToC { Version = 1, Phase = 1, StartTick = 0, EndTick = 4000, Capacity = 7 };
            msg.Players.Add(new ElevatorPlayerWire { EntityId = "ghost", Seat = 0, Score = 0, CarriedBoxId = -1 });
            state.Apply(msg);
            var vm = new LOP.UI.ElevatorHudViewModel(state, context, new GameFramework.World.EntityRegistry(), new FakeRunner { tickUpdater = clock });
            int rebuilds = 0;
            for (int frame = 0; frame < 60 * 20; frame++)
            {
                vm.Tick();
                if (vm.RowsChanged) rebuilds++;
            }
            Assert.AreEqual("1P", vm.Rows[0].name, "못 푼 이름은 자리 번호로");
            Assert.AreEqual(1 + 3, rebuilds, "처음 한 번 + 재시도 3회, 그 뒤엔 멈춘다");
            state.Apply(new ElevatorStateToC { Version = 2, Phase = 1, StartTick = 0, EndTick = 4000, Capacity = 7 });
            vm.Tick();
            Assert.IsTrue(vm.RowsChanged, "새 판본이 오면 다시 짠다(양성 대조)");
        }

        // ── 코디네이터 ──

        private sealed class RecordingWindows : LOP.UI.IWindowManager
        {
            public readonly List<Type> Opened = new List<Type>();
            public readonly List<LOP.UI.ElevatorPadView> Pads = new List<LOP.UI.ElevatorPadView>();
            public Cysharp.Threading.Tasks.UniTaskCompletionSource<bool> Modal;
            public int Modals;

            public T Open<T>() where T : LOP.UI.UIView
            {
                Opened.Add(typeof(T));
                var view = (T)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(T));
                if (view is LOP.UI.ElevatorPadView pad) Pads.Add(pad);
                return view;
            }

            public IDisposable RegisterViewFactory<T>(Func<T> factory) where T : LOP.UI.UIView => null;
            public void Close(LOP.UI.UIView view) { }
            public bool Back() => false;

            public Cysharp.Threading.Tasks.UniTask<TResult> OpenModalAsync<TView, TResult>()
                where TView : LOP.UI.UIView, LOP.UI.IResultView<TResult>
            {
                Modals++;
                Modal = new Cysharp.Threading.Tasks.UniTaskCompletionSource<bool>();
                return (Cysharp.Threading.Tasks.UniTask<TResult>)(object)Modal.Task;
            }
        }

        private sealed class Subscriber<T> : MessagePipe.ISubscriber<T>
        {
            private readonly List<MessagePipe.IMessageHandler<T>> handlers = new List<MessagePipe.IMessageHandler<T>>();
            public IDisposable Subscribe(MessagePipe.IMessageHandler<T> handler, params MessagePipe.MessageHandlerFilter<T>[] filters)
            {
                handlers.Add(handler);
                return new Noop();
            }
            public void Publish(T message) { foreach (var h in handlers) h.Handle(message); }
            private sealed class Noop : IDisposable { public void Dispose() { } }
        }

        private sealed class DataStore : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; }
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private static Action LeaveCallback(LOP.UI.ElevatorPadView pad) =>
            (Action)typeof(LOP.UI.ElevatorPadView).GetField("_onLeave", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(pad);

        [Test]
        public void Coordinator_OpensOnceOnMyEntity_IgnoresOthers_LeaveResetsAfterCancel()
        {
            var windows = new RecordingWindows();
            var created = new Subscriber<LOP.Event.Entity.EntityCreated>();
            var coordinator = new ElevatorHudCoordinator(new DataStore { userEntityId = "me" }, windows, created,
                new AppStateMachine(null, null), new MatchLeaveRequester(new Subscriber<LeaveMatchToC>(), _ => { }));
            ((VContainer.Unity.IInitializable)coordinator).Initialize();
            try
            {
                created.Publish(new LOP.Event.Entity.EntityCreated("someone"));
                Assert.AreEqual(0, windows.Opened.Count, "남의 몸에는 열지 않는다");

                created.Publish(new LOP.Event.Entity.EntityCreated("me"));
                CollectionAssert.AreEqual(new[] { typeof(LOP.UI.ElevatorPadView), typeof(LOP.UI.ElevatorHudView),
                    typeof(LOP.UI.DebugHudView), typeof(LOP.UI.RaceStartView) }, windows.Opened, "조작판이 맨 아래, 그 위에 HUD");
                created.Publish(new LOP.Event.Entity.EntityCreated("me"));
                Assert.AreEqual(4, windows.Opened.Count, "한 번만 연다");

                var leave = LeaveCallback(windows.Pads[0]);
                Assert.IsNotNull(leave, "나가기 콜백이 걸려 있다");
                leave();
                leave();
                Assert.AreEqual(1, windows.Modals, "확인 중엔 다시 묻지 않는다");
                windows.Modal.TrySetResult(false);
                leave();
                Assert.AreEqual(2, windows.Modals, "취소하면 다시 물을 수 있다");
            }
            finally
            {
                coordinator.Dispose();
            }
        }

        // ── HUD 뷰 ──

        [Test]
        public void HudView_ShowsScoreboardAndCarry_AndOnlyRewritesOnChange()
        {
            var registry = new GameFramework.World.EntityRegistry();
            var clock = new FakeTickUpdater { tick = 100, interval = 0.02, elapsedTime = 100 * 0.02 + 0.02 };
            var runner = new FakeRunner { tickUpdater = clock };
            var context = new PlayerContext { entityId = "me", session = new FakeSession() };
            var state = new ElevatorClientState();
            var msg = new ElevatorStateToC { Version = 1, Phase = 1, StartTick = 0, EndTick = 100 + 65 * 50, Capacity = 7 };
            msg.Players.Add(new ElevatorPlayerWire { EntityId = "me", Seat = 0, Score = 4, CarriedBoxId = 3 });
            msg.Players.Add(new ElevatorPlayerWire { EntityId = "bot", Seat = 1, Score = 6, CarriedBoxId = -1 });
            msg.Boxes.Add(new ElevatorBoxWire { Id = 3, Weight = 3, Floor = 5, Holder = "me" });
            state.Apply(msg);

            var vm = new LOP.UI.ElevatorHudViewModel(state, context, registry, runner);
            var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/ElevatorHud/ElevatorHud.uxml").Instantiate();
            var view = new LOP.UI.ElevatorHudView(vm);
            view.Initialize(root);
            view.OnOpen();
            view.Refresh();

            Assert.AreEqual("1:05", root.Q<Label>("time-left").text);
            Assert.AreEqual("들고 있음: 5층 · 3kg", root.Q<Label>("carry-text").text);
            var board = root.Q("score-board");
            Assert.AreEqual(2, board.childCount);
            Assert.AreEqual("6", board[0].Q<Label>(className: "score-value").text, "점수 높은 쪽이 위");
            Assert.AreEqual("4", board[1].Q<Label>(className: "score-value").text);
            Assert.IsTrue(board[1].ClassListContains("score-row--mine"), "내 줄 강조");
            Assert.IsFalse(board[0].ClassListContains("score-row--mine"));

            // 시간이 흘러 10초 아래 → 글이 "9"로, 급함 표시.
            clock.elapsedTime = (100 + 65 * 50 - 9 * 50) * 0.02 + 0.02;
            view.Refresh();
            Assert.AreEqual("9", root.Q<Label>("time-left").text);
            Assert.IsTrue(root.Q<Label>("time-left").ClassListContains("time-left--urgent"));

            // 상태가 안 바뀌면 점수판 줄을 다시 만들지 않는다.
            var first = board[0];
            view.Refresh();
            Assert.AreSame(first, board[0]);
            view.Dispose();
        }
    }
}
