using System.Collections.Generic;
using NUnit.Framework;

namespace LOP.Tests
{
    public class ArcheryTargetClockTests
    {
        private sealed class Seed : IMatchSeed { public ulong Value => 1UL; }

        private static ArcheryCourse Course(ArcheryCourseKind kind)
        {
            var stands = new List<ArcheryRangeStand> { new ArcheryRangeStand(0, 10f, 250, 3f, 5f), new ArcheryRangeStand(0, 10f, 250, 3f, 5f) };
            var config = new ArcheryConfig(120, 3, 5, 3.5f, 0.3f, 0.6f, 1.2f, 0f, 1f, 1.2f, 2.5f, 0f, 1.2f, 2.4f, 12, 20,
                                           new List<ArcheryTargetKind>(), kind, 0, new ArcheryRangeSettings(default, stands, 200));
            return new ArcheryCourse(config, new Seed(), new string[0], 0.02f, () => null);
        }

        [Test]
        public void 라운드가_닫히면_그때_보이던_자리에_서고_다음_과녁은_움직인다()
        {
            var course = Course(ArcheryCourseKind.ShootOff);
            var clock = new ArcheryTargetClock(course);
            Assert.AreEqual(120.5, clock.At(0, 120.5));

            course.CloseNextRound(118, 300);
            Assert.AreEqual(121.5, clock.At(0, 121.5), "닫힌 틱(118)으로 되돌아가면 과녁이 튄다");
            Assert.AreEqual(121.5, clock.At(0, 180.0));
            Assert.AreEqual(180.0, clock.At(1, 180.0));

            course.CloseNextRound(600, 300);
            Assert.AreEqual(599.0, clock.At(1, 599.0));
            Assert.AreEqual(600.2, clock.At(1, 600.2));
            Assert.AreEqual(600.2, clock.At(1, 700.0));
        }

        [Test]
        public void 지난_과녁에_꽂힌_화살이_같이_물어봐도_지금_과녁은_서_있다()
        {
            var course = Course(ArcheryCourseKind.ShootOff);
            course.CloseNextRound(118, 300);
            course.CloseNextRound(600, 300);
            var clock = new ArcheryTargetClock(course);
            for (double t = 601.0; t < 610.0; t += 1.0)
            {
                clock.At(0, t);
                Assert.AreEqual(601.0, clock.At(1, t));
            }
        }

        [Test]
        public void 다른_활쏘기는_안_멈춘다()
        {
            var course = Course(ArcheryCourseKind.Range);
            course.CloseNextRound(118, 300);
            Assert.AreEqual(180.0, new ArcheryTargetClock(course).At(0, 180.0));
        }
    }
}
