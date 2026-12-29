using NUnit.Framework;

namespace LOP.Tests
{
    public class ArcheryNeedleShowTests
    {
        [Test]
        public void 바늘은_철컥마다_한_칸씩_내려온다()
        {
            Assert.AreEqual(9f, ArcheryNeedleShow.StepsAt(9, 3, 0.9f), 1e-4f);
            Assert.AreEqual(8f, ArcheryNeedleShow.StepsAt(9, 3, ArcheryNeedleShow.ClunkAt(1) - 0.01f), 1e-4f);
            Assert.AreEqual(6f, ArcheryNeedleShow.StepsAt(9, 3, 3f), 1e-4f);
            Assert.AreEqual(8f, ArcheryNeedleShow.StepsAt(9, 1, 3f), 1e-4f);
        }

        [Test]
        public void 풍선에_닿으면_더_안_내려가고_잠깐_뒤_터진다()
        {
            Assert.AreEqual(0f, ArcheryNeedleShow.StepsAt(2, 3, 3f));
            Assert.Greater(ArcheryNeedleShow.TouchAt(2, 3), ArcheryNeedleShow.ClunkAt(1));
            Assert.Less(ArcheryNeedleShow.TouchAt(2, 3), ArcheryNeedleShow.ClunkAt(2));
            Assert.AreEqual(ArcheryNeedleShow.TouchAt(2, 3) + ArcheryNeedleShow.HoldSeconds, ArcheryNeedleShow.PopAt(2, 3), 1e-4f);
        }

        [Test]
        public void 안_닿으면_안_터진다()
        {
            Assert.IsTrue(float.IsPositiveInfinity(ArcheryNeedleShow.PopAt(4, 3)));
            Assert.IsTrue(float.IsPositiveInfinity(ArcheryNeedleShow.PopAt(1, 0)));
        }

        [Test]
        public void 가장_늦게_터져도_라운드_사이_3_8초_안에_바다에_빠진다()
        {
            Assert.Less(ArcheryNeedleShow.PopAt(3, 3) + ArcheryNeedleShow.SplashAt, 3.4f);
        }

        [Test]
        public void 떠밀리는_몸은_절벽_끝을_넘은_뒤에야_땅_밑으로_내려간다()
        {
            for (float age = 0f; age < ArcheryNeedleShow.SurfaceAt; age += 0.01f)
            {
                var pose = ArcheryWashPose.At(age, 0f);
                if (pose.Up < -0.05f)
                {
                    Assert.Greater(pose.Back, ArcheryCliff.EdgeBack, $"{age:0.00}초에 땅을 뚫는다");
                }
            }
        }

        [Test]
        public void 빠진_뒤에는_바다에_떠_있다()
        {
            for (float age = ArcheryNeedleShow.SurfaceAt; age < 20f; age += 0.1f)
            {
                var pose = ArcheryWashPose.At(age, 1f);
                Assert.AreEqual(ArcheryCliff.FloatBack, pose.Back, 1e-4f);
                Assert.That(pose.Up, Is.InRange(ArcheryCliff.SeaLevel - 1.2f, ArcheryCliff.SeaLevel - 0.5f));
            }
        }

        [Test]
        public void 몸은_튀지_않고_이어진다()
        {
            var last = ArcheryWashPose.At(0f, 0f);
            for (float age = 0.005f; age < 4f; age += 0.005f)
            {
                var pose = ArcheryWashPose.At(age, 0f);
                Assert.Less(UnityEngine.Mathf.Abs(pose.Up - last.Up), 0.12f, $"{age:0.000}초");
                Assert.Less(UnityEngine.Mathf.Abs(pose.Back - last.Back), 0.1f, $"{age:0.000}초");
                last = pose;
            }
        }
    }
}
