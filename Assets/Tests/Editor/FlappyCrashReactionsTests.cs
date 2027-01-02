using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>무엇에 부딪혔는지 고르기와, 당하는 동작이 언제 시작하고 끝나는지.</summary>
    public class FlappyCrashReactionsTests
    {
        private static readonly FlappyConfig Config = new FlappyConfig(forwardSpeed: 4.5f, flapImpulse: 10.125f, gravity: 33.75f, maxFallSpeed: 11.25f,
            bodyRadius: 0.45f, bodyHeight: 0.9f, restitution: 0.35f, stunTime: 1.2f, invulnTime: 1.2f,
            dashMult: 2.2f, dashDuration: 0.48f, dashChargeBase: 0f, dashChargeDive: 1.3f);
        //  열린 씬의 콜라이더와 섞이지 않게 먼 곳에서 잰다.
        private static readonly Vector3 Far = new Vector3(0f, 5000f, 0f);

        private GameObject root;
        private Transform bird;
        private FakeFlappyBirdLooks looks;
        private FlappyCrashReactions reactions;
        private GameFramework.World.EntityRegistry registry;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("CrashTest");
            bird = new GameObject("Bird").transform;
            bird.SetParent(root.transform);
            bird.position = Far;
            looks = new FakeFlappyBirdLooks();
            reactions = new FlappyCrashReactions(looks, registry = new GameFramework.World.EntityRegistry(), Config);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(root);

        private void Step(bool stunned, float seconds = 0.02f)
        {
            looks.Birds.Clear();
            looks.Birds.Add(new FlappyBirdLook("a", true, stunned, bird));
            reactions.LateTick(seconds);
        }

        //  새 몸 표면에서 앞으로 gap만큼 떨어진 상자.
        private GameObject Box(float gap)
        {
            var mover = new GameObject("Obstacle");
            mover.transform.SetParent(root.transform);
            mover.transform.position = Far + new Vector3(0.45f + gap + 0.5f, 0.45f, 0f);
            var body = new GameObject("Hull");
            body.transform.SetParent(mover.transform, false);
            body.AddComponent<BoxCollider>();
            Physics.SyncTransforms();
            return mover;
        }

        private FlappyCrashKind Crash()
        {
            Step(false);
            Step(true);
            Assert.IsTrue(reactions.TryGet("a", out var kind, out float elapsed));
            Assert.AreEqual(0f, elapsed);
            return kind;
        }

        [Test]
        public void 움직임_표시가_없으면_벽이다()
        {
            Box(0.02f);
            Assert.AreEqual(FlappyCrashKind.Wall, Crash());
        }

        [Test]
        public void 둘레에_아무것도_없어도_벽으로_친다() => Assert.AreEqual(FlappyCrashKind.Wall, Crash());

        [Test]
        public void 바위()
        {
            Box(0.1f).AddComponent<FlappyRockfall>();
            Assert.AreEqual(FlappyCrashKind.Rock, Crash());
        }

        [Test]
        public void 광차와_열차()
        {
            Box(0.1f).AddComponent<FlappyPathMover>();
            Assert.AreEqual(FlappyCrashKind.Cart, Crash());
        }

        [TestCase(true, FlappyCrashKind.Drill)]
        [TestCase(false, FlappyCrashKind.Lift)]
        public void 도는_날이_있으면_드릴_없으면_승강기(bool spins, FlappyCrashKind expected)
        {
            var go = Box(0.1f);
            var mover = go.AddComponent<FlappyCycleMover>();
            mover.Wheels = spins ? new[] { go.transform } : new Transform[0];
            Assert.AreEqual(expected, Crash());
        }

        //  남의 새는 늦은 화면이라 지나간 열차가 벌써 떠나 있다 — 닿은 벽이 없으면 그 열차에 치인 것이다.
        [TestCase(false, FlappyCrashKind.Cart)]
        [TestCase(true, FlappyCrashKind.Wall)]
        public void 떠난_장애물은_닿은_벽이_없을_때만_고른다(bool wallTouching, FlappyCrashKind expected)
        {
            Box(1f).AddComponent<FlappyPathMover>();
            if (wallTouching) Box(0.5f);   // 남의 새 그림은 벽에 닿기 조금 전 자리에 있다
            Assert.AreEqual(expected, Crash());
        }

        //  내 새는 그림이 한 틱 늦다 — 시뮬 위치로 재야 빠르게 떨어져 박은 벽을 알아본다.
        [Test]
        public void 내_새는_그림이_아니라_시뮬_위치로_고른다()
        {
            var me = new GameFramework.World.Entity("a");
            me.Add(new GameFramework.World.Simulated());
            me.Add(new GameFramework.World.Transform { Position = new System.Numerics.Vector3(1f, 5000f, 0f) });
            registry.Add(me);
            Box(1.02f);
            Box(0.1f).AddComponent<FlappyPathMover>().transform.position += Vector3.up * 1.9f;
            Physics.SyncTransforms();
            Assert.AreEqual(FlappyCrashKind.Wall, Crash());
        }

        //  닿은 쪽으로 눌린다: 앞이면 좌우로 홀쭉하게, 위아래면 위아래로 납작하게. 혹은 머리 위로 맞았을 때만.
        [TestCase(false, 1f, 0f, FlappyCrashSide.Ahead)]
        [TestCase(false, 0f, 1f, FlappyCrashSide.Above)]
        [TestCase(false, 0f, -1f, FlappyCrashSide.Below)]
        [TestCase(true, 1f, 0f, FlappyCrashSide.Ahead)]
        [TestCase(true, 0f, 1f, FlappyCrashSide.Above)]
        public void 닿은_쪽으로_눌린다(bool rock, float x, float y, FlappyCrashSide expected)
        {
            Mine();
            var go = Box(0.05f);
            go.transform.position = Far + new Vector3(0f, 0.45f, 0f) + new Vector3(x, y, 0f);
            if (rock) go.AddComponent<FlappyRockfall>();
            Physics.SyncTransforms();
            Crash();
            Assert.IsTrue(reactions.TryGet("a", out var kind, out var side, out _));
            Assert.AreEqual(rock ? FlappyCrashKind.Rock : FlappyCrashKind.Wall, kind);
            Assert.AreEqual(expected, side);

            var pressed = FlappyCrashPose.At(kind, side, 0.15f, 1.2f);
            bool flat = pressed.BirdStretch.y < 0.7f && pressed.RiderStretch.y < 0.7f, thin = pressed.BirdStretch.x < 0.7f && pressed.BirdStretch.y > 1f;
            Assert.AreEqual(expected != FlappyCrashSide.Ahead, flat, "위아래로 눌림");
            Assert.AreEqual(expected == FlappyCrashSide.Ahead, thin, "좌우로 눌림");
            Assert.AreEqual(expected == FlappyCrashSide.Above, FlappyCrashPose.At(kind, side, 0.7f, 1.2f).Bump > 0.5f, "머리 혹");
        }

        private void Mine()
        {
            var me = new GameFramework.World.Entity("a");
            me.Add(new GameFramework.World.Simulated());
            me.Add(new GameFramework.World.Transform { Position = new System.Numerics.Vector3(Far.x, Far.y, Far.z) });
            registry.Add(me);
        }

        //  남의 새는 늦은 화면이라 바위가 벌써 몸과 겹치거나 발밑으로 지나가 있다.
        [TestCase(0f, -1.3f)]
        [TestCase(0f, -1f)]
        [TestCase(0f, -0.5f)]
        [TestCase(0.9f, -0.3f)]
        public void 남의_새를_친_바위는_늘_위에서_맞은_것이다(float x, float y)
        {
            var go = Box(1f);
            go.transform.position = Far + new Vector3(x, 0.45f + y, 0f);
            go.AddComponent<FlappyRockfall>();
            Physics.SyncTransforms();
            Assert.AreEqual(FlappyCrashKind.Rock, Crash());
            reactions.TryGet("a", out _, out var side, out _);
            Assert.AreEqual(FlappyCrashSide.Above, side);
        }

        [Test]
        public void 기절이_풀리고_몸을_턴_뒤_끝난다()
        {
            Crash();
            for (int i = 0; i < 60; i++) Step(true);   // 1.2초
            Step(false);
            Assert.IsTrue(reactions.TryGet("a", out _, out float elapsed), "풀린 직후엔 몸을 턴다");
            Assert.GreaterOrEqual(elapsed, 1.2f);
            for (int i = 0; i < 12; i++) Step(false);
            Assert.IsFalse(reactions.TryGet("a", out _, out _));
        }

        [Test]
        public void 기절이_일찍_풀리면_남은_동작을_건너뛴다()
        {
            Crash();
            for (int i = 0; i < 10; i++) Step(true);
            Step(false);
            Assert.IsTrue(reactions.TryGet("a", out _, out float elapsed));
            Assert.AreEqual(1.2f, elapsed, 1e-3f);
        }

        [Test]
        public void 처음_본_새가_이미_기절_중이면_다시_연기하지_않는다()
        {
            Step(true);
            Step(true);
            Assert.IsFalse(reactions.TryGet("a", out _, out _));
        }
    }
}
