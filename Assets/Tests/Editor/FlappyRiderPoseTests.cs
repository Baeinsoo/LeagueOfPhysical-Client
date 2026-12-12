using NUnit.Framework;

namespace LOP.Tests
{
    public class FlappyRiderPoseTests
    {
        private const float Flap = 10.125f;
        private const float MaxFall = 11.25f;

        [Test]
        public void 날갯짓_속도면_고개를_최대로_든다() => Assert.AreEqual(25f, FlappyRiderPose.TiltDegrees(Flap, Flap, MaxFall), 1e-4f);

        [Test]
        public void 최대_낙하면_최대로_숙인다() => Assert.AreEqual(-25f, FlappyRiderPose.TiltDegrees(-MaxFall, Flap, MaxFall), 1e-4f);

        [Test]
        public void 멈춰_있으면_수평() => Assert.AreEqual(0f, FlappyRiderPose.TiltDegrees(0f, Flap, MaxFall), 1e-4f);

        [Test]
        public void 범위_밖은_자른다() => Assert.AreEqual(25f, FlappyRiderPose.TiltDegrees(30f, Flap, MaxFall), 1e-4f);

        [Test]
        public void 낙하_절반이면_절반만_숙인다() => Assert.AreEqual(-12.5f, FlappyRiderPose.TiltDegrees(-MaxFall / 2f, Flap, MaxFall), 1e-4f);

        [Test]
        public void 출발_전과_결승_뒤에는_허리를_편다()
        {
            Assert.IsTrue(FlappyRiderPose.Upright(beforeStart: true, finished: false));
            Assert.IsTrue(FlappyRiderPose.Upright(beforeStart: false, finished: true));
            Assert.IsFalse(FlappyRiderPose.Upright(beforeStart: false, finished: false));
        }
    }
}
