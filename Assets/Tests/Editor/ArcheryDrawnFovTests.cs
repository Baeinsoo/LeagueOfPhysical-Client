using NUnit.Framework;

namespace LOP.Tests
{
    //  당겼을 때의 화각. 투석기만 덜 좁힌다 — 과녁이 넓게 퍼져 있어 22°면 다음 과녁이 화면 밖이다.
    //  물풍선 양궁은 과녁 자체가 커서 덜 좁혀도 크게 보인다.
    public class ArcheryDrawnFovTests
    {
        [Test]
        public void 투석기는_30도까지만_좁힌다()
        {
            Assert.AreEqual(30f, ArcheryAimView.DrawnFovFor(ArcheryCourseKind.Catapult));
        }

        [Test]
        public void 물풍선_양궁은_웹_시안과_같은_28도다()
        {
            Assert.AreEqual(28f, ArcheryAimView.DrawnFovFor(ArcheryCourseKind.ShootOff));
        }

        [Test]
        public void 다른_코스도_예전_그대로다()
        {
            Assert.AreEqual(22f, ArcheryAimView.DrawnFovFor(ArcheryCourseKind.Range));
            Assert.AreEqual(22f, ArcheryAimView.DrawnFovFor(ArcheryCourseKind.Wave));
        }

        [Test]
        public void 물풍선_양궁의_화각은_겨눔_쏜_뒤_결과_순서로_넘어간다()
        {
            Assert.AreEqual(54f, ArcheryAimView.ShootOffFov(0f, 0f, 15f, 0f, 1f), 1e-4f);
            Assert.AreEqual(28f, ArcheryAimView.ShootOffFov(1f, 0f, 15f, 0f, 1f), 1e-4f);
            Assert.AreEqual(15f, ArcheryAimView.ShootOffFov(1f, 1f, 15f, 0f, 1f), 1e-4f);
            Assert.AreEqual(ArcheryAimView.NeedleFov, ArcheryAimView.ShootOffFov(0f, 1f, 15f, 1f, 0f), 1e-4f);
            Assert.AreEqual(ArcheryAimView.SeaFov, ArcheryAimView.ShootOffFov(0f, 1f, 15f, 1f, 1f), 1e-4f);
        }

        //  당긴 화각은 안 당긴 화각보다 좁아야 한다 — 넓으면 당겼는데 오히려 멀어진다.
        [Test]
        public void 당긴_화각은_안_당긴_화각보다_좁다()
        {
            foreach (ArcheryCourseKind kind in System.Enum.GetValues(typeof(ArcheryCourseKind)))
            {
                Assert.Less(ArcheryAimView.DrawnFovFor(kind), ArcheryAimView.WideFov, kind.ToString());
            }
        }
    }
}
