using NUnit.Framework;
using Fixture = LOP.Tests.SkydiveCorrectionFixture;

namespace LOP.Tests
{
    /// <summary>
    /// 되감기 문(Reconciler)이 남의 몸 이동 상태도 보는가. 남의 낙하→자세 전이는 슬라이더를 잡은 틱에만
    /// 일어나, 그 입력이 늦게 와 되감기 범위를 놓치면 위치는 같은데(둘 다 같은 속도로 낙하) 자세만 영영
    /// 틀린 채로 남는다 — 위치 문은 안 열리므로 이동 상태가 문을 열어야 한다.
    /// </summary>
    public class SkydiveRemoteMotionGateTests
    {
        class FakePlayerContext : IPlayerContext
        {
            public GameFramework.ISession session { get; set; }
            public string entityId { get; set; }
            public LOPActor actor { get; set; }
        }

        class NoopMotionBridge : GameFramework.World.IMotionBridge
        {
            public void SyncTransforms() { }
            public System.Numerics.Vector3 Depenetrate(GameFramework.World.Entity entity) => System.Numerics.Vector3.Zero;
            public void Separate(GameFramework.World.Entity entity) { }
            public void PushMotion(GameFramework.World.Entity entity) { }
        }

        static int CorrectionsWhenRemoteMotionIs(bool remoteDiffers)
        {
            var handler = Fixture.Handler(out var world, out var me, out var other);
            var context = new FakePlayerContext { entityId = me.Id };
            var stats = new ReconciliationStats();
            var reconciler = new Reconciler(context, world.EntityRegistry, new GameFramework.World.WorldEventBuffer(),
                new GameFramework.Netcode.SequenceBuffer<InputCommand>(256), world, new NoopMotionBridge(),
                stats, new InputTimingStats(), new ActorRegistry(), handler,
                new RemoteInputSystem(context, world.EntityRegistry, new InputBufferSystem()));

            for (long t = 0; t <= 2; t++)
            {
                world.Tick(t, Fixture.TickInterval);
                world.SaveState(t);
            }

            reconciler.AddServerSnap(SnapOf(world, me.Id, 1, flipMotion: false));
            reconciler.AddServerSnap(SnapOf(world, other.Id, 1, flipMotion: remoteDiffers));
            reconciler.Reconcile(3, Fixture.TickInterval);
            return stats.CorrectionCount;
        }

        //  그 틱에 저장한 예측 그대로인 서버 스냅(= 서버와 예측이 같다고 친다). flipMotion이면 이동 상태만 다르게.
        static EntitySnap SnapOf(SkydiveWorld world, string id, long tick, bool flipMotion)
        {
            Assert.IsTrue(world.TryGetSavedMotion(tick, id, out var motion));
            Assert.IsTrue(world.TryGetSavedPosture(tick, id, out var saved));
            var state = saved.Motion;
            if (flipMotion)
            {
                state = state == SkydiveMotionState.Skydiving ? SkydiveMotionState.Falling : SkydiveMotionState.Skydiving;
            }
            var snap = Fixture.Snap(id, tick, saved.Axis, saved.Gliding, saved.Stamina, saved.Exhausted, state);
            snap.position = new UnityEngine.Vector3(motion.Position.X, motion.Position.Y, motion.Position.Z);
            snap.velocity = new UnityEngine.Vector3(motion.Velocity.X, motion.Velocity.Y, motion.Velocity.Z);
            return snap;
        }

        [Test]
        public void 남의_이동_상태만_달라도_되감는다()
        {
            Assert.AreEqual(1, CorrectionsWhenRemoteMotionIs(remoteDiffers: true));
        }

        [Test]
        public void 다_같으면_되감지_않는다()
        {
            Assert.AreEqual(0, CorrectionsWhenRemoteMotionIs(remoteDiffers: false), "양성 대조");
        }
    }
}
