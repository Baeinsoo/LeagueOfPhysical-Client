using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ElevatorPadTests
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

        private class Rig
        {
            public PlayerInputManager Input;
            public InputBuffer Buffer;
            public FakeTickUpdater Clock;
            public ElevatorClientState State;
            public StubWorld World;
            public LOP.UI.ElevatorPadViewModel Vm;
            public ElevatorMovementFilter Filter;
        }

        private readonly List<GameObject> spawned = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in spawned) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            spawned.Clear();
        }

        // 내 몸을 (x, z)에 두고 판을 시작 틱 0으로 연다.
        private Rig Build(float x, float z, long clockTick)
        {
            var registry = new GameFramework.World.EntityRegistry();
            var me = new GameFramework.World.Entity("me");
            var buffer = new InputBuffer();
            me.Add(buffer);
            me.Add(new GameFramework.World.Transform { Position = new System.Numerics.Vector3(x, 0f, z) });
            registry.Add(me);

            var clock = new FakeTickUpdater { tick = clockTick, elapsedTime = clockTick * 0.02 };
            var runner = new FakeRunner { tickUpdater = clock };
            var context = new PlayerContext { entityId = "me", session = new FakeSession() };
            var input = new PlayerInputManager(runner, context, null, registry, new InputBufferSystem(),
                new GameFramework.Netcode.SequenceBuffer<InputCommand>(128));

            var go = new GameObject("elevator-pad-camera");
            spawned.Add(go);
            var camera = go.AddComponent<Camera>();
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var controller = go.AddComponent<CameraController>();
            typeof(CameraController).GetField("mainCamera", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(controller, camera);

            var state = new ElevatorClientState();
            var msg = new ElevatorStateToC { Version = 1, Phase = 1, StartTick = 0, Capacity = 7, Tick = clockTick };
            msg.Players.Add(new ElevatorPlayerWire { EntityId = "me", CarriedBoxId = -1 });
            state.Apply(msg);

            var world = new StubWorld(registry) { GameplayStartTick = 0 };
            var vm = new LOP.UI.ElevatorPadViewModel(input, controller, state, context, registry, world);
            var filter = new ElevatorMovementFilter(input, state, context, registry, world);
            return new Rig { Input = input, Buffer = buffer, Clock = clock, State = state, World = world, Vm = vm, Filter = filter };
        }

        private static void Hold(Rig rig, int boxId, int weight)
        {
            var m = new ElevatorStateToC { Version = rig.State.State.Version + 1, Phase = 1, StartTick = 0, Capacity = 7 };
            m.Players.Add(new ElevatorPlayerWire { EntityId = "me", CarriedBoxId = boxId });
            m.Boxes.Add(new ElevatorBoxWire { Id = boxId, Weight = weight, Holder = "me" });
            rig.State.Apply(m);
        }

        private static InputCommand Step(Rig rig)
        {
            rig.Input.Tick(rig.Clock.tick, 0.02f);
            var command = rig.Buffer.Current;
            rig.Clock.tick++;
            rig.Clock.elapsedTime += 0.02;
            return command;
        }

        [Test]
        public void MoveFor_Locked_Zero()
        {
            Assert.AreEqual(Vector2.zero, LOP.UI.ElevatorPadViewModel.MoveFor(new Vector2(0f, 1f), true, 0));
            Assert.AreEqual(new Vector2(0f, 1f), LOP.UI.ElevatorPadViewModel.MoveFor(new Vector2(0f, 1f), false, 0), "양성 대조");
        }

        [Test]
        public void MoveFor_Carry5kg_Length0_6()
        {
            var v = LOP.UI.ElevatorPadViewModel.MoveFor(new Vector2(0f, 1f), false, 5);
            Assert.AreEqual(0.6f, v.magnitude, 1e-4f);
            var half = LOP.UI.ElevatorPadViewModel.MoveFor(new Vector2(0f, 0.3f), false, 5);
            Assert.AreEqual(0.3f, half.magnitude, 1e-4f, "이미 작은 입력은 더 줄이지 않는다");
        }

        [Test]
        public void MoveFor_Empty_Unchanged()
        {
            var v = new Vector2(0.6f, -0.8f);
            Assert.AreEqual(v, LOP.UI.ElevatorPadViewModel.MoveFor(v, false, 0));
        }

        [Test]
        public void GrabLabel_FollowsHolding()
        {
            var rig = Build(0f, 0f, 100);
            Assert.IsFalse(rig.Vm.Holding);
            Assert.AreEqual("들기", rig.Vm.GrabLabel);
            Hold(rig, 4, 3);
            Assert.IsTrue(rig.Vm.Holding);
            Assert.AreEqual("놓기", rig.Vm.GrabLabel);
        }

        [Test]
        public void GrabHint_EmptyHandedNearFloorBox()
        {
            var rig = Build(0f, 0f, 100);
            var m = new ElevatorStateToC { Version = 2, Phase = 1, StartTick = 0, Capacity = 7 };
            m.Players.Add(new ElevatorPlayerWire { EntityId = "me", CarriedBoxId = -1 });
            m.Boxes.Add(new ElevatorBoxWire { Id = 1, X = 0.9f, Z = 0f, Weight = 2, Holder = "" });
            rig.State.Apply(m);
            Assert.IsTrue(rig.Vm.GrabHint);
            Hold(rig, 1, 2);
            Assert.IsFalse(rig.Vm.GrabHint, "든 뒤엔 힌트 없음");
            var far = Build(0f, 0f, 100);
            var f = new ElevatorStateToC { Version = 2, Phase = 1, StartTick = 0, Capacity = 7 };
            f.Players.Add(new ElevatorPlayerWire { EntityId = "me", CarriedBoxId = -1 });
            f.Boxes.Add(new ElevatorBoxWire { Id = 1, X = 1.5f, Z = 0f, Weight = 2, Holder = "" });
            far.State.Apply(f);
            Assert.IsFalse(far.Vm.GrabHint, "1 m 밖");
        }

        [Test]
        public void MoveLocked_InsideClosedCar_True()
        {
            // 1호기 안(x −5.3, z 5.5), 틱 = 시작 + 450 → 열림(0~400) 지나 닫힌 구간.
            var closed = Build(-5.3f, 5.5f, 450);
            Assert.IsTrue(closed.Vm.MoveLocked);
            var open = Build(-5.3f, 5.5f, 100);
            Assert.IsFalse(open.Vm.MoveLocked, "양성 대조 — 문이 열린 틱");
            var hall = Build(0f, 0f, 450);
            Assert.IsFalse(hall.Vm.MoveLocked, "복도는 닫힘 구간에도 걷는다");
        }

        // 잠금·무게는 입력이 실리는 틱에서 판단한다 — 뷰는 날 스틱만 넣는다.
        private static ElevatorMovementFilter Attach(Rig rig, long gameplayStart = 0)
        {
            var filter = rig.Filter;
            rig.Input.MovementFilter = filter.Filter;
            return filter;
        }

        [Test]
        public void Filter_CarryingFiveKg_SendsClamped()
        {
            var rig = Build(0f, 0f, 100);
            Attach(rig);
            Hold(rig, 4, 5);
            rig.Vm.Move(new Vector2(0f, 1f));
            Assert.AreEqual(0.6f, Step(rig).Vertical, 1e-3f, "5 kg를 들면 0.6");
        }

        [Test]
        public void Filter_NoFilter_PassesRawStick()
        {
            var rig = Build(0f, 0f, 100);
            Hold(rig, 4, 5);
            rig.Vm.Move(new Vector2(0f, 1f));
            Assert.AreEqual(1f, Step(rig).Vertical, 1e-3f, "필터가 없으면 다른 모드처럼 그대로");
        }

        [Test]
        public void Filter_SecondTickLocked_SecondCommandZero()
        {
            // 닫힘은 틱 400부터. 한 프레임에 틱 399·400이 이어 돌아도 400의 이동은 0이어야 한다(스틱은 그대로 쥐고 있다).
            var rig = Build(-5.3f, 5.5f, 399);
            Attach(rig);
            rig.Vm.Move(new Vector2(0f, 1f));
            var first = Step(rig);
            var second = Step(rig);
            Assert.AreEqual(1f, first.Vertical, 1e-3f, "399는 열려 있다");
            Assert.AreEqual(0f, second.Vertical, "400은 닫힘 — 같은 프레임이어도 0");
        }

        [Test]
        public void Filter_Frozen_Zero()
        {
            var rig = Build(0f, 0f, 100);
            Attach(rig);
            rig.Vm.Move(new Vector2(0f, 1f));
            Assert.AreEqual(1f, Step(rig).Vertical, 1e-3f, "양성 대조 — 비틀 전");
            var m = new ElevatorStateToC { Version = 2, Phase = 1, StartTick = 0, Capacity = 7 };
            m.Players.Add(new ElevatorPlayerWire { EntityId = "me", CarriedBoxId = -1, FreezeUntilTick = 130 });
            rig.State.Apply(m);
            Assert.AreEqual(0f, Step(rig).Vertical, "비틀 중");
            rig.Clock.tick = 130;
            Assert.AreEqual(1f, Step(rig).Vertical, 1e-3f, "비틀이 끝난 틱");
        }

        [Test]
        public void PressGrab_SendsGrabOnce()
        {
            var rig = Build(0f, 0f, 100);
            rig.Vm.PressGrab();
            Assert.IsTrue(Step(rig).Grab);
            Assert.IsFalse(Step(rig).Grab, "한 번만 실린다");
        }
    }
}
