using GameFramework.Physics;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>
    /// 늦은 날갯짓 2단계(spec 2026-12-14 §9): 서버가 아직 결론 안 낸 내 날갯짓을, 되감을 때 서버와 같은 규칙으로 다시 넣는다.
    /// 실물 <see cref="FlappyWorld"/> 둘(클라·서버)을 같은 설정으로 돌린다 — 서버 쪽은 <c>ServerInputSystem</c>의 차례 그대로
    /// (늦게 받은 날갯짓을 기억 → 틱마다 결론 → 월드 틱).
    /// </summary>
    public class FlappyLateFlapReplayTests
    {
        const float Dt = FlappyCorrectionFixture.TickInterval;
        const long FlapTick = 100;
        const string Id = "bird-1";

        sealed class FakePlayerContext : IPlayerContext
        {
            public GameFramework.ISession session { get; set; }
            public string entityId { get; set; }
            public LOPActor actor { get; set; }
        }

        sealed class NoopMotionBridge : GameFramework.World.IMotionBridge
        {
            public void SyncTransforms() { }
            public System.Numerics.Vector3 Depenetrate(GameFramework.World.Entity entity) => System.Numerics.Vector3.Zero;
            public void Separate(GameFramework.World.Entity entity) { }
            public void PushMotion(GameFramework.World.Entity entity) { }
        }

        /// <summary>새 한 마리가 든 월드. 클라·서버·비교용이 모두 이걸 쓴다.</summary>
        sealed class Side
        {
            public readonly GameFramework.World.EntityRegistry Registry = new GameFramework.World.EntityRegistry();
            public readonly GameFramework.World.WorldEventBuffer Events = new GameFramework.World.WorldEventBuffer();
            public readonly FlappyWorld World;
            public readonly GameFramework.World.Entity Bird;
            public InputBuffer Buffer => Bird.Get<InputBuffer>();

            public Side(int window, FlappyMapRulesField rules = null)
            {
                Bird = new GameFramework.World.Entity(Id);
                Bird.Add(new GameFramework.World.Transform { Position = new System.Numerics.Vector3(0f, 50f, 0f) });
                Bird.Add(new GameFramework.World.Velocity());
                Bird.Add(new GameFramework.World.CapsuleShape(FlappyCorrectionFixture.Config().BodyRadius, FlappyCorrectionFixture.Config().BodyHeight));
                Bird.Add(new EntityKind(EntityType.Character));
                Bird.Add(new FlappyStun());
                if (rules != null) { Bird.Add(new FlappyDash()); }
                Bird.Add(new InputBuffer { LateOneShotWindow = window });
                Bird.Add(new OneShotReadiness());
                Bird.Add(new GameFramework.World.Simulated());
                Registry.Add(Bird);
                var config = FlappyCorrectionFixture.Config();
                World = new FlappyWorld(Registry, Events,
                    new FlappyMoveSystem(config), new FlappyStunSystem(config), new FlappyDashSystem(config, rules),
                    new FinishSystem(new FinishLineBounds(FinishAxis.X), FinishAxis.X, increasing: true),
                    new FlappyWindmillField(), new FlappyBoostPadField(),
                    FlappyCorrectionFixture.NeverHit, new NoopMotionBridge(), layerMask: ~0);
                World.GameplayStartTick = 0;
            }

            public void Tick(long t, InputCommand command)
            {
                Buffer.Current = command;
                World.Tick(t, Dt);
                World.SaveState(t);
            }

            public System.Numerics.Vector3 PositionAt(long t)
            {
                Assert.IsTrue(World.TryGetSavedMotion(t, Id, out var motion), $"{t}틱 저장본 없음");
                return motion.Position;
            }
        }

        [Test]
        public void 깊은_낙하_도중으로_되감아_재생해도_게이지가_같다()
        {
            var rules = new FlappyMapRulesField();
            rules.Set(chaser: false, manualDash: true, diveCharge: true, diveStartRate: 0.05f, diveRampSeconds: 0.8f, diveFullRate: 2.2f);
            var side = new Side(FlappyLateFlap.WindowTicks, rules);
            for (long t = 1; t <= 60; t++) { side.Tick(t, new InputCommand()); }
            var dash = side.Bird.Get<FlappyDash>();
            float charge = dash.Charge;
            int ticks = dash.DiveTicks;
            Assert.Greater(charge, 0.3f, "전제: 깊이 떨어져 찼다");

            side.World.LoadState(35);
            Assert.That(dash.DiveTicks, Is.InRange(1, ticks - 1), "전제: 낙하 도중이다");
            for (long t = 36; t <= 60; t++) { side.Tick(t, new InputCommand()); }

            Assert.AreEqual(charge, dash.Charge, 1e-6f);
            Assert.AreEqual(ticks, dash.DiveTicks);
        }

        /// <summary>내 예측을 굴리는 클라: 입력 기록 + 되감기.</summary>
        sealed class Client
        {
            public readonly Side Side;
            public readonly GameFramework.Netcode.SequenceBuffer<InputCommand> Inputs = new GameFramework.Netcode.SequenceBuffer<InputCommand>(256);
            public readonly ReconciliationStats Stats = new ReconciliationStats();
            public readonly Reconciler Reconciler;

            public Client(int window)
            {
                Side = new Side(window);
                var context = new FakePlayerContext { entityId = Id };
                Reconciler = new Reconciler(context, Side.Registry, Side.Events, Inputs, Side.World, new NoopMotionBridge(),
                    Stats, new InputTimingStats(), new ActorRegistry(),
                    new FlappyServerCorrectionHandler(Side.World),
                    new RemoteInputSystem(context, Side.Registry, new InputBufferSystem()));
            }

            //  라이브 러너 차례: 입력 기록 → 월드 틱 → 저장. 100틱에만 날갯짓.
            public void Live(long from, long toExclusive)
            {
                for (long t = from; t < toExclusive; t++)
                {
                    var command = new InputCommand { Jump = t == FlapTick };
                    Inputs.Record(t, command);
                    Side.Tick(t, command);
                }
            }

            public void Receive(EntitySnap snap, long now)
            {
                Reconciler.AddServerSnap(snap);
                Reconciler.Reconcile(now, Dt);
            }
        }

        /// <summary>서버: 날갯짓을 <paramref name="arriveTick"/>에야 받는다(0이면 끝내 못 받음).</summary>
        const long Never = long.MinValue;

        sealed class Server
        {
            public readonly Side Side = new Side(FlappyLateFlap.WindowTicks);
            readonly LateOneShotSystem late = new LateOneShotSystem();
            readonly long arriveTick;
            long next;

            public Server(long arriveTick) { this.arriveTick = arriveTick; }

            public void RunTo(long inclusive)
            {
                for (; next <= inclusive; next++)
                {
                    long t = next;
                    Side.Buffer.Current = new InputCommand();
                    if (t == arriveTick)
                    {
                        late.Note(Side.Buffer, FlapTick, jump: true, dash: false, serverTick: t - 1);
                    }
                    late.Resolve(Side.Buffer, t, Side.Bird.Get<OneShotReadiness>());
                    Side.World.Tick(t, Dt);
                    Side.World.SaveState(t);
                }
            }

            //  EntitySnapshotBroadcastSystem이 싣는 것 중 되감기가 보는 칸.
            public EntitySnap Snap(long tick)
            {
                Assert.IsTrue(Side.World.TryGetSavedMotion(tick, Id, out var motion));
                return new EntitySnap
                {
                    entityId = Id,
                    tick = tick,
                    position = new Vector3(motion.Position.X, motion.Position.Y, motion.Position.Z),
                    rotation = new Quaternion(motion.Rotation.X, motion.Rotation.Y, motion.Rotation.Z, motion.Rotation.W).eulerAngles,
                    velocity = new Vector3(motion.Velocity.X, motion.Velocity.Y, motion.Velocity.Z),
                    jumpSettledBits = Side.Buffer.Flaps.SettledBits(tick),
                    lateAcks = true,
                };
            }
        }

        /// <summary>날갯짓을 <paramref name="flapAt"/>에 한 궤적(없으면 -1).</summary>
        static Side Reference(long flapAt, long toExclusive)
        {
            var side = new Side(0);
            for (long t = 0; t < toExclusive; t++)
            {
                side.Tick(t, new InputCommand { Jump = t == flapAt });
            }
            return side;
        }

        static void AssertSame(System.Numerics.Vector3 expected, System.Numerics.Vector3 actual, string message)
        {
            Assert.Less(System.Numerics.Vector3.Distance(expected, actual), 1e-3f,
                $"{message}: 기대 {expected} / 실제 {actual}");
        }

        [Test]
        public void 결론_비트가_와이어에서_클라_스냅으로_옮겨진다()
        {
            EntitySnap mapped = MapperConfig.mapper.Map<EntitySnap>(
                new global::EntitySnap { JumpSettledBits = 0x80000005u, DashSettledBits = 2u, LateAcks = true });

            Assert.AreEqual(0x80000005u, mapped.jumpSettledBits);
            Assert.AreEqual(2u, mapped.dashSettledBits);
            Assert.IsTrue(mapped.lateAcks);
        }

        [Test]
        public void 서버가_아직_모르는_날갯짓은_앵커_다음_틱에_넣는다()
        {
            var client = new Client(FlappyLateFlap.WindowTicks);
            client.Live(0, 110);
            var server = new Server(arriveTick: Never);
            server.RunTo(101);

            client.Receive(server.Snap(101), now: 110);

            var flapAt102 = Reference(102, 110);
            var noFlap = Reference(-1, 110);
            //  양성: 날갯짓이 아예 빠진 궤적(1단계)과 달라야 시험이 무언가를 지킨다.
            Assert.Greater(System.Numerics.Vector3.Distance(noFlap.PositionAt(109), flapAt102.PositionAt(109)), 0.1f);
            AssertSame(flapAt102.PositionAt(109), client.Side.PositionAt(109), "102틱 날갯짓 궤적");
        }

        [Test]
        public void 서버가_결론_낸_날갯짓은_다시_넣지_않는다()
        {
            var client = new Client(FlappyLateFlap.WindowTicks);
            client.Live(0, 110);
            var server = new Server(arriveTick: Never);
            server.RunTo(101);
            var snap = server.Snap(101);
            snap.jumpSettledBits = 1u << 1;   // 101 - 1 = 100틱 날갯짓: 서버가 이미 결론(예: 기절이라 무효)

            client.Receive(snap, now: 110);

            AssertSame(Reference(-1, 110).PositionAt(109), client.Side.PositionAt(109), "날갯짓 없는 궤적");
        }

        [Test]
        public void 결론_비트를_싣지_않는_서버면_다시_넣지_않는다()
        {
            //  옛 서버(또는 창을 끈 서버)는 비트를 늘 0으로 보낸다 — "아직 모른다"로 읽으면 제때 적용된 날갯짓을 한 번 더 넣는다.
            var client = new Client(FlappyLateFlap.WindowTicks);
            client.Live(0, 110);
            var server = new Server(arriveTick: Never);
            server.RunTo(101);
            var snap = server.Snap(101);
            snap.lateAcks = false;

            client.Receive(snap, now: 110);

            AssertSame(Reference(-1, 110).PositionAt(109), client.Side.PositionAt(109), "1단계처럼 날갯짓 없는 궤적");
        }

        [Test]
        public void 허용_틱보다_늦으면_넣지_않는다()
        {
            var client = new Client(FlappyLateFlap.WindowTicks);
            client.Live(0, 120);
            var server = new Server(arriveTick: Never);
            server.RunTo(110);

            //  앵커 110 → 가장 이른 적용 111 = 원래 틱 + 11. 서버도 만료로 버린다.
            client.Receive(server.Snap(110), now: 120);

            AssertSame(Reference(-1, 120).PositionAt(119), client.Side.PositionAt(119), "날갯짓 없는 궤적");
        }

        [Test]
        public void 늦은_날갯짓을_안_켠_몸은_지금처럼_뺀다()
        {
            var client = new Client(window: 0);
            client.Live(0, 110);
            var server = new Server(arriveTick: Never);
            server.RunTo(101);

            client.Receive(server.Snap(101), now: 110);

            AssertSame(Reference(-1, 110).PositionAt(109), client.Side.PositionAt(109), "날갯짓 없는 궤적");
        }

        [Test]
        public void 서버가_103틱에_구제하면_스냅_셋을_받는_동안_서버_궤적으로_모이고_103_스냅은_되감지_않는다()
        {
            var client = new Client(FlappyLateFlap.WindowTicks);
            var server = new Server(arriveTick: 103);
            client.Live(0, 110);

            server.RunTo(101);
            client.Receive(server.Snap(101), now: 110);
            client.Live(110, 112);

            server.RunTo(102);
            client.Receive(server.Snap(102), now: 112);
            client.Live(112, 113);

            server.RunTo(103);
            Assert.AreEqual(OneShotOutcome.Rescued, server.Side.Buffer.Flaps.Resolved[FlapTick], "서버가 103틱에 살렸다");
            int correctionsBefore = client.Stats.CorrectionCount;
            client.Receive(server.Snap(103), now: 113);

            Assert.AreEqual(correctionsBefore, client.Stats.CorrectionCount, "103 스냅은 예측과 같아 되감지 않는다");
            server.RunTo(112);
            AssertSame(server.Side.PositionAt(112), client.Side.PositionAt(112), "서버 궤적");
        }
    }
}
