using LOP.UI;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ArcheryStandingsTests
    {
        [TestCase(new[] { 7, 4, 1 }, 7, "1등 · 2등보다 3점 위")]
        [TestCase(new[] { 7, 4, 1 }, 4, "2등 · 1등까지 3점")]
        [TestCase(new[] { 7, 4, 1 }, 1, "3등 · 2등까지 3점")]
        [TestCase(new[] { 5, 5, 1 }, 5, "공동 1등 · 3등보다 4점 위")]
        [TestCase(new[] { 5, 5, 1 }, 1, "3등 · 1등까지 4점")]
        [TestCase(new[] { 9, 2, 2 }, 2, "공동 2등 · 1등까지 7점")]
        [TestCase(new[] { 0, 0 }, 0, "공동 1등")]
        [TestCase(new[] { 0, -4 }, -4, "2등 · 1등까지 4점")]
        [TestCase(new[] { 3 }, 3, "")]
        public void 등수와_점수_차를_말한다(int[] scores, int mine, string expected)
            => Assert.AreEqual(expected, ArcheryCatapultHudText.RankText(ArcheryStanding.Of(new System.Collections.Generic.List<int>(scores), mine), scores.Length));

        [TestCase("철수", "철수가 가로챘다!")]
        [TestCase("영준", "영준이 가로챘다!")]
        [TestCase("Bot3", "Bot3님이 가로챘다!")]
        public void 가로챈_사람_이름에_조사를_맞춘다(string name, string expected)
            => Assert.AreEqual(expected, ArcheryCatapultHudText.RobbedText(name));

        [Test]
        public void 해설은_다섯_번째부터_나온다()
        {
            Assert.IsEmpty(ArcheryCatapultHudText.StreakCall(0));
            Assert.IsEmpty(ArcheryCatapultHudText.StreakCall(4));
            StringAssert.StartsWith("5연속", ArcheryCatapultHudText.StreakCall(5));
            StringAssert.StartsWith("12연속", ArcheryCatapultHudText.StreakCall(12));
        }

        private static ArcheryTarget Balloon()
            => new ArcheryTarget(0, 0, new Vector3(0f, 5f, 30f), 0f, 100, 1f, 1, false, ArcheryTargetShape.Sphere, null,
                                 Vector3.back, 3.6f, string.Empty, 0f, 0f);

        //  0.2초(10틱) 뒤 과녁 가운데를 지나는 화살.
        private static ArcheryShot At(Vector3 through) => new ArcheryShot("me", 110, new Vector3(through.x, through.y, 0f), new Vector3(0f, 0f, 150f));

        [Test]
        public void 내_화살이_닿기_전에_남이_먹었을_때만_가로챈_것이다()
        {
            var target = Balloon();
            var aimed = At(target.Origin);
            Assert.IsTrue(ArcheryRobbery.WasAimedAt(aimed, target, 115, 0.02f));
            Assert.IsFalse(ArcheryRobbery.WasAimedAt(aimed, target, 130, 0.02f), "내 화살이 이미 지나간 뒤다");
            Assert.IsFalse(ArcheryRobbery.WasAimedAt(At(target.Origin + Vector3.right * 5f), target, 115, 0.02f), "딴 데로 쏜 화살이다");
        }

        [Test]
        public void 사과_곁을_스치면_움찔하고_맞히거나_멀면_안_한다()
        {
            var apple = new ArcheryTarget(2, 6, new Vector3(0f, 3.17f, 30f), 0f, 100, 0.4f, 5, false, ArcheryTargetShape.Sphere, null,
                                          Vector3.back, 3f, string.Empty, 0f, 0f, linkedSlot: 7);
            bool At30(float up, double tick) => ArcheryAppleManView.IsNearMiss(At(apple.Origin + Vector3.up * (up + 0.2f)), apple, tick, 0.02f);
            Assert.IsTrue(At30(0.7f, 121));
            Assert.IsFalse(At30(0f, 121), "맞힌 화살");
            Assert.IsFalse(At30(2f, 121), "멀리 지나갔다");
            Assert.IsFalse(At30(0.7f, 118), "아직 안 지나갔다");
            Assert.IsFalse(At30(0.7f, 130), "한참 전에 지나갔다");
        }

        //  앞 무리는 다음 "준비!" 동안에도 살아 있고 1배다 — 그때 2배라고 하면 거짓말이다.
        [Test]
        public void 황금_타임_표시는_두_배_과녁이_뜬_뒤에_켜진다()
        {
            var s = new ArcheryCatapultSettings(3, 80, 1250, 110, 180, 35, 215, 180, 0.6f, 16f, 0.28f);
            long cue = ArcheryCatapultSchedule.CueTick(s, 15, 0), launch = ArcheryCatapultSchedule.LaunchTick(s, 15, 0);
            Assert.IsFalse(ArcheryCatapultSchedule.IsGoldenAt(s, cue + 5, 0));
            Assert.IsFalse(ArcheryCatapultSchedule.IsGoldenAt(s, launch - 1, 0));
            Assert.IsTrue(ArcheryCatapultSchedule.IsGoldenAt(s, launch, 0));
            Assert.IsTrue(ArcheryCatapultSchedule.IsGoldenAt(s, ArcheryCatapultSchedule.LaunchTick(s, 17, 0) + 10, 0));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void 사과맨은_어떤_자세에서도_사과를_안_흔들고_다_지워진다(int round)
        {
            var figure = new ArcheryAppleManFigure(round, 0.65f, 0.4f, 1.17f);
            var apple = figure.Root.transform.Find("Apple");
            foreach (ArcheryAppleManAct act in System.Enum.GetValues(typeof(ArcheryAppleManAct)))
            {
                for (float t = 0f; t < 1f; t += 0.13f)
                {
                    figure.Pose(act, t, 1f, 0.5f, 0.5f);
                    Assert.AreEqual(new Vector3(0f, 1.17f, 0f), apple.position);
                }
            }
            Assert.IsEmpty(figure.Root.GetComponentsInChildren<Collider>(true), "그림에 충돌체가 남으면 화살이 걸린다");
            figure.TakeApple();
            Assert.IsFalse(apple.gameObject.activeSelf);
            var root = figure.Root;
            figure.Destroy();
            Assert.IsTrue(root == null);
        }
    }
}
