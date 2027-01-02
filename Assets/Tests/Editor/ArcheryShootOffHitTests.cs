using LOP.UI;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ArcheryShootOffHitTests
    {
        private ArcheryFeelSettings feel;

        [SetUp]
        public void SetUp() => feel = ScriptableObject.CreateInstance<ArcheryFeelSettings>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(feel);

        [TestCase(10, 0.03f, "한가운데!!")]
        [TestCase(10, 0.08f, "10점!")]
        [TestCase(9, 0.12f, "아깝다! 9점")]
        [TestCase(9, 0.18f, "9점")]
        [TestCase(3, 0.75f, "3점")]
        [TestCase(0, 1f, "빗나감")]
        public void 점수에_맞는_글이_뜬다(int points, float offCenter, string expected)
            => Assert.AreEqual(expected, ArcheryShootOffHitView.BigTextOf(points, offCenter, feel));

        [Test]
        public void 큰_글자는_커졌다_조여들고_시간이_지나면_사라진다()
        {
            Assert.IsTrue(ArcheryShootOffHitView.BigTextAt(0f, feel, out float start, out _));
            Assert.AreEqual(1.7f, start, 1e-4f);
            Assert.IsTrue(ArcheryShootOffHitView.BigTextAt(0.5f, feel, out float mid, out float alpha));
            Assert.AreEqual(1f, mid, 1e-4f);
            Assert.AreEqual(1f, alpha, 1e-4f);
            Assert.IsFalse(ArcheryShootOffHitView.BigTextAt(1.3f, feel, out _, out _));
            Assert.IsFalse(ArcheryShootOffHitView.BigTextAt(float.PositiveInfinity, feel, out _, out _));
        }

        [Test]
        public void 점수와_꽂힘은_어느_쪽이_먼저_와도_둘_다_온_뒤에_알린다()
        {
            var scores = new ArcheryShotScores();
            scores.Score("a", 1, 9, 0f);
            Assert.IsFalse(scores.TryTake(0.1f, out _, out _, out _), "아직 날아가는 중이다");
            scores.Land("a", 1);
            Assert.IsTrue(scores.TryTake(0.1f, out _, out _, out int points));
            Assert.AreEqual(9, points);
            Assert.IsFalse(scores.TryTake(0.1f, out _, out _, out _), "두 번 알리면 안 된다");

            scores.Land("b", 2);
            Assert.IsFalse(scores.TryTake(0.2f, out _, out _, out _));
            scores.Score("b", 2, 10, 0.3f);
            Assert.IsTrue(scores.TryTake(0.3f, out string who, out long tick, out _));
            Assert.AreEqual(("b", 2L), (who, tick));
        }

        [Test]
        public void 화면에_안_꽂혀도_점수가_왔으면_잠시_뒤_알린다()
        {
            var scores = new ArcheryShotScores();
            scores.Score("a", 1, 7, 0f);
            Assert.IsTrue(scores.TryTake(ArcheryShotScores.WaitSeconds, out _, out _, out _));
        }

        [Test]
        public void 빗나감은_한_번만_그리고_맞은_화살에는_안_뜬다()
        {
            var scores = new ArcheryShotScores();
            Assert.IsTrue(scores.TryMiss("a", 1));
            Assert.IsFalse(scores.TryMiss("a", 1));
            scores.Land("b", 1);
            Assert.IsFalse(scores.TryMiss("b", 1));
            scores.Score("c", 1, 5, 0f);
            Assert.IsFalse(scores.TryMiss("c", 1));
        }

        [Test]
        public void 서버가_못_받은_화살은_라운드_결과가_오면_고친다()
        {
            var scores = new ArcheryShotScores();
            scores.Land("a", 1);
            Assert.IsTrue(scores.TryShow("a", 1, round: 2, points: 10));
            Assert.IsFalse(scores.TryFixByResult(1, 0), "지난 라운드 결과다");
            Assert.IsTrue(scores.TryFixByResult(2, 0));
            Assert.IsFalse(scores.TryFixByResult(2, 0), "두 번 고치면 안 된다");
        }

        [Test]
        public void 라운드_결과가_꽂히기_전에_오면_그_점수를_쓴다()
        {
            var scores = new ArcheryShotScores();
            Assert.IsFalse(scores.TryFixByResult(2, 0), "아직 보여 준 것이 없다");
            Assert.AreEqual(0, scores.PointsToShow(2, 10));
            Assert.AreEqual(10, scores.PointsToShow(3, 10), "다른 라운드는 그대로");
        }

        [Test]
        public void 먼저_보여_준_점수가_맞으면_고칠_것이_없다()
        {
            var scores = new ArcheryShotScores();
            Assert.IsFalse(scores.TryFixByResult(0, 0), "아직 아무것도 안 보여 줬다");
            scores.Land("a", 1);
            scores.TryShow("a", 1, round: 0, points: 9);
            Assert.IsTrue(scores.IsShown("a", 1, 9));
            Assert.IsFalse(scores.IsShown("a", 1, 10));
            Assert.IsFalse(scores.IsShown("a", 2, 9));
            Assert.IsFalse(scores.TryFixByResult(0, 9));
        }

        [Test]
        public void 점수를_이미_알린_화살은_뒤늦게_꽂혀도_또_축하하지_않는다()
        {
            var scores = new ArcheryShotScores();
            scores.Score("a", 1, 10, 0f);
            Assert.IsTrue(scores.TryTake(ArcheryShotScores.WaitSeconds, out _, out _, out _));
            scores.Land("a", 1);
            Assert.IsFalse(scores.TryShow("a", 1, round: 0, points: 10));
        }

        [Test]
        public void 맞은_과녁만_휘청이다_멎는다()
        {
            var wobble = new ArcheryTargetWobble();
            wobble.Kick(3, 0, 9f);
            wobble.Step(0.08f, 190f, 7f);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, wobble.RotationOf(3, 0, Vector3.back, 0.5f, 0.35f)), 5f);
            Assert.AreEqual(Quaternion.identity, wobble.RotationOf(4, 0, Vector3.back, 0.5f, 0.35f));
            for (int i = 0; i < 180; i++) { wobble.Step(1f / 60f, 190f, 7f); }
            Assert.Less(Quaternion.Angle(Quaternion.identity, wobble.RotationOf(3, 0, Vector3.back, 0.5f, 0.35f)), 0.1f);
        }

        [Test]
        public void 멈칫하는_동안은_안_움직인다()
        {
            var wobble = new ArcheryTargetWobble();
            wobble.Kick(0, 0, 9f);
            wobble.Hold(0, 0, 0.11f);
            wobble.Step(0.1f, 190f, 7f);
            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.identity, wobble.RotationOf(0, 0, Vector3.back, 0.5f, 0.35f)), 1e-3f);
            wobble.Step(0.05f, 190f, 7f);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, wobble.RotationOf(0, 0, Vector3.back, 0.5f, 0.35f)), 1f);
        }

        [TestCase(0f)]
        [TestCase(0.1f)]
        [TestCase(0.2f)]
        [TestCase(0.3f)]
        public void 점수가_늦게_와도_10점은_보통보다_크게_휘청인다(float late)
        {
            float Peak(bool bull)
            {
                var wobble = new ArcheryTargetWobble();
                wobble.Kick(0, 0, 5f);
                wobble.Step(late, 190f, 7f);
                if (bull) { wobble.Boost(0, 0, 9f); }
                float peak = 0f;
                for (int i = 0; i < 60; i++)
                {
                    wobble.Step(1f / 60f, 190f, 7f);
                    peak = Mathf.Max(peak, Quaternion.Angle(Quaternion.identity, wobble.RotationOf(0, 0, Vector3.back, 0.5f, 0f)));
                }
                return peak;
            }
            Assert.Greater(Peak(true), Peak(false) * 1.4f);
        }

        [TestCase(0.05f, 10)]
        [TestCase(0.099f, 10)]
        [TestCase(0.12f, 9)]
        [TestCase(0.9f, 1)]
        public void 꽂힌_자리로_점수를_미리_안다(float offCenter, int points)
        {
            var bands = new[] { new ArcheryRingBand(0.1f, 10), new ArcheryRingBand(0.2f, 9), new ArcheryRingBand(1f, 1) };
            var target = new ArcheryTarget(0, 0, Vector3.zero, 0f, 0, 1.5f, 1, false, ArcheryTargetShape.Face, bands,
                                           Vector3.back, 0f, string.Empty, 0f, 0f);
            Assert.AreEqual(points, ArcheryShootOffHitView.PointsAt(target, new Vector2(offCenter, 0f)));
        }

        [TestCase(-1, 1, 3, 2, 0)]   // 돌아와서 아직 안 채웠다
        [TestCase(2, 1, 3, 2, 0)]    // 돌아와서 새로 채웠다
        [TestCase(3, 1, 3, 3, 1)]    // 나는 벌써 다음 라운드다 — 늦게 온 지난 소식
        [TestCase(2, 1, 0, 2, 1)]    // 서버도 아직 남았다
        public void 서버가_다_썼다는_라운드에는_더_못_쏜다(int myRound, int mine, int spent, int round, int remaining)
        {
            var archer = new GameFramework.World.Entity("me");
            archer.Add(new GameFramework.World.Simulated());
            var quiver = new ArcheryQuiver { Remaining = mine, RefilledWave = myRound, LastShotTick = 100 };
            archer.Add(quiver);
            var proto = global::EntitySnap.Parser.ParseFrom(
                Google.Protobuf.MessageExtensions.ToByteArray(new global::EntitySnap { ArcherySpentRound = spent }));

            GameEntityMessageHandler.ApplyServerOnlyValues(archer, MapperConfig.mapper.Map<EntitySnap>(proto));

            Assert.AreEqual((round, remaining), (quiver.RefilledWave, quiver.Remaining));
        }

        [TestCase(80, false)]   // 마감 직전에 돌아온 사람은 이미 쐈는지 아직 모른다
        [TestCase(60, true)]
        public void 마감_직전에_돌아오면_시간_끝을_안_띄운다(long watchedFrom, bool expected)
            => Assert.AreEqual(expected, ArcheryShootOffHitView.JustRanOut(103, 100, 1, watchedFrom));

        [TestCase(101, 1, false)]   // 마지막 틱에 저절로 나가는 화살이 있을 수 있다
        [TestCase(103, 1, true)]
        [TestCase(103, 0, false)]   // 이미 쐈거나 탈락했다
        [TestCase(200, 1, false)]   // 한참 지나 돌아온 사람에게는 안 알린다
        public void 안_쏘고_시간이_다_되면_알린다(long tick, int arrows, bool expected)
            => Assert.AreEqual(expected, ArcheryShootOffHitView.JustRanOut(tick, 100, arrows, 0));

        [Test]
        public void 과녁이_여럿이면_맞은_것만_휘청인다()
        {
            var wobble = new ArcheryTargetWobble();
            wobble.Kick(3, 0, 9f);
            wobble.Kick(3, 1, 9f);
            wobble.Hold(3, 1, 1f);
            wobble.Step(0.08f, 190f, 7f);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, wobble.RotationOf(3, 0, Vector3.back, 0.5f, 0.35f)), 5f, "옆 과녁을 쏴도 내 과녁은 계속 휘청인다");
            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.identity, wobble.RotationOf(3, 1, Vector3.back, 0.5f, 0.35f)), 1e-3f);
            Assert.AreEqual(Quaternion.identity, wobble.RotationOf(3, 2, Vector3.back, 0.5f, 0.35f));
        }

        [Test]
        public void 세_발_모두_10점일_때만_만점이다()
        {
            var perfect = new ArcherySetScores();
            perfect.Put(0, 1, 10);
            perfect.Put(0, 2, 10);
            Assert.IsFalse(perfect.IsPerfect(3), "아직 한 발 남았다");
            perfect.Put(0, 3, 9);
            Assert.IsFalse(perfect.IsPerfect(3));
            perfect.Put(0, 3, 10);
            Assert.IsTrue(perfect.IsPerfect(3), "서버가 고쳐 주면 만점이 된다");
        }

        [Test]
        public void 세_발의_점수를_쏜_순서대로_모으고_고친다()
        {
            var set = new ArcherySetScores();
            set.Put(0, 100, 9);
            set.Put(0, 160, 10);
            set.Put(0, 100, 8);   // 서버 점수가 달랐다
            CollectionAssert.AreEqual(new[] { 8, 10 }, set.Points);
            Assert.AreEqual(18, set.Sum);
            set.Put(1, 900, 7);
            set.Put(0, 160, 3);   // 지난 세트 소식은 늦었다
            CollectionAssert.AreEqual(new[] { 7 }, set.Points);
        }

        [Test]
        public void 서버가_말이_없는_화살은_빗나감이나_안_쏜_것으로_바로잡는다()
        {
            var set = new ArcherySetScores();
            set.Put(0, 100, 9, now: 1f);
            set.Put(0, 160, 10, now: 2f);
            set.Hear(160);
            Assert.IsFalse(set.TrySettle(1.9f, fired: 2, out _, out _), "아직 기다린다");
            Assert.IsTrue(set.TrySettle(2.1f, fired: 2, out long tick, out bool lost));
            Assert.AreEqual((100L, false), (tick, lost));
            CollectionAssert.AreEqual(new[] { 0, 10 }, set.Points);
            Assert.IsFalse(set.TrySettle(2.2f, fired: 2, out _, out _), "두 번 고치지 않는다");
            Assert.IsTrue(set.TrySettle(2.3f, fired: 1, out tick, out lost), "서버가 화살을 돌려줬다");
            Assert.AreEqual((100L, true), (tick, lost));
            CollectionAssert.AreEqual(new[] { 10 }, set.Points);
            Assert.IsFalse(set.TrySettle(9f, fired: 0, out _, out _), "서버가 점수를 준 화살은 안 건드린다");
        }

        [Test]
        public void 다음_화살을_쏜_뒤에_앞_화살의_점수가_와도_다시_알리지_않는다()
        {
            var scores = new ArcheryShotScores();
            scores.TryShow("a", 1, round: 0, points: 9);
            scores.TryShow("a", 2, round: 0, points: 7);
            Assert.IsTrue(scores.IsShown("a", 1, 9));
        }

        [TestCase(2, 3, 3, 1, 1)]   // 두 발 쏘고 나갔다 돌아왔다
        [TestCase(2, 1, 3, 2, 1)]   // 방금 쏜 화살을 서버가 아직 모른다
        [TestCase(3, 3, 3, 1, 3)]   // 지난 라운드 소식
        public void 돌아오면_서버에_남은_만큼만_든다(int myRound, int mine, int serverRound, int left, int remaining)
        {
            var archer = new GameFramework.World.Entity("me");
            archer.Add(new GameFramework.World.Simulated());
            var quiver = new ArcheryQuiver { Remaining = mine, RefilledWave = myRound, LastShotTick = 100 };
            archer.Add(quiver);
            var proto = new global::EntitySnap { ArcheryArrowsRound = serverRound, ArcheryArrowsLeft = left };
            var snap = MapperConfig.mapper.Map<EntitySnap>(proto);
            snap.tick = 104;
            GameEntityMessageHandler.ApplyServerOnlyValues(archer, snap);
            Assert.AreEqual((myRound, remaining), (quiver.RefilledWave, quiver.Remaining));
        }

        [Test]
        public void 서버가_끝내_못_받은_화살은_돌려받는다()
        {
            var archer = new GameFramework.World.Entity("me");
            archer.Add(new GameFramework.World.Simulated());
            var quiver = new ArcheryQuiver { Remaining = 2, RefilledWave = 1, LastShotTick = 100 };
            archer.Add(quiver);
            var snap = new EntitySnap { archeryArrowsRound = 2, archeryArrowsLeft = 3, tick = 100 + ArcheryAimSystem.LateInputTicks };
            GameEntityMessageHandler.ApplyServerOnlyValues(archer, snap);
            Assert.AreEqual(2, quiver.Remaining, "아직 늦게 닿을 수 있다");
            snap.tick++;
            GameEntityMessageHandler.ApplyServerOnlyValues(archer, snap);
            Assert.AreEqual(3, quiver.Remaining);
        }

        [Test]
        public void 남의_화살통은_서버_그대로_따른다()
        {
            var rival = new GameFramework.World.Entity("b");
            var quiver = new ArcheryQuiver { Remaining = 3 };
            rival.Add(quiver);
            GameEntityMessageHandler.ApplyServerOnlyValues(rival, new EntitySnap { archeryArrowsRound = 5, archeryArrowsLeft = 1, tick = 10 });
            Assert.AreEqual((4, 1), (quiver.RefilledWave, quiver.Remaining));
        }

        [Test]
        public void 결과로_고친_점수는_뒤이어_온_같은_점수에_다시_알리지_않는다()
        {
            var scores = new ArcheryShotScores();
            scores.TryShow("a", 1, round: 0, points: 9);
            Assert.IsTrue(scores.TryFixByResult(0, 10));
            Assert.IsTrue(scores.IsShown("a", 1, 10));
        }

        [Test]
        public void 맞은_쪽이_뒤로_밀린다()
        {
            var wobble = new ArcheryTargetWobble();
            wobble.Kick(0, 0, -5f);   // 오른쪽에 맞았을 때의 부호
            wobble.Step(0.05f, 190f, 7f);
            //  사수는 앞(+z)을 본다. 과녁 오른쪽 끝이 사수에게서 멀어져야(+z) 한다.
            Assert.Greater((wobble.RotationOf(0, 0, Vector3.back, 0.5f, 0f) * Vector3.right).z, 0f);
        }

        [Test]
        public void 감도_표를_바꾸면_배율이_바뀌고_비우면_기본이다()
        {
            var flat = new[] { new Vector2(0f, 1f), new Vector2(1f, 5f) };
            Assert.AreEqual(3f, ArcheryAimAccel.Gain(0.5f, 4f, flat), 1e-4f);
            Assert.AreEqual(5f, ArcheryAimAccel.Gain(9f, 4f, flat), 1e-4f);
            Assert.AreEqual(ArcheryAimAccel.Gain(0.7f, 4f), ArcheryAimAccel.Gain(0.7f, 4f, feel.aimAccelCurve), 1e-5f);
            Assert.AreEqual(ArcheryAimAccel.Gain(0.7f, 4f), ArcheryAimAccel.Gain(0.7f, 4f, new Vector2[0]), 1e-5f);
        }
    }
}
