using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ArcheryPlankShowTests
    {
        [Test]
        public void 박자마다_한_칸씩_벌어진다()
        {
            Assert.AreEqual(0, ArcheryPlankShow.StepsDone(ArcheryResultShow.StepAt(4, 0) - 0.01f, 4, 3));
            Assert.AreEqual(1, ArcheryPlankShow.StepsDone(ArcheryResultShow.StepAt(4, 0) + 0.01f, 4, 3));
            Assert.AreEqual(3, ArcheryPlankShow.StepsDone(60f, 4, 3));
            Assert.AreEqual(1, ArcheryPlankShow.StepsDone(60f, 4, 1));
        }

        [Test]
        public void 마지막_칸을_잃는_박자에_떨어진다()
        {
            Assert.AreEqual(ArcheryResultShow.StepAt(4, 1), ArcheryPlankShow.FallAt(2, 3, 4), 1e-4f);
            Assert.IsTrue(float.IsPositiveInfinity(ArcheryPlankShow.FallAt(4, 3, 4)));
            Assert.IsTrue(float.IsPositiveInfinity(ArcheryPlankShow.FallAt(1, 0, 4)));
        }

        [TestCase(1)]
        [TestCase(8)]
        public void 가장_늦게_떨어져도_다음_과녁_전에_물_위로_솟아_손을_흔든다(int shooters)
        {
            const int worst = ArcherySteps.MaxLossPerArrow;
            float surfaced = ArcheryPlankShow.FallAt(worst, worst, shooters) + ArcheryPlankShow.SurfaceAt;
            Assert.Less(surfaced + 1f, ArcheryResultShow.Length(shooters, worst, someoneFalls: true));
        }

        private static ArcheryPlankPose Falling(float age) => ArcheryPlankPoses.At(new ArcheryPlankMoment
        {
            Now = 3f + age, Spread = 1f, FallAge = age, SinceStep = age, Yaw = 180f,
        });

        [Test]
        public void 허공에서_달리다_손을_흔들고_떨어져_오리를_타고_뜬다()
        {
            Assert.IsTrue(Falling(0.1f).OnPlanks);
            Assert.IsFalse(Falling(ArcheryPlankShow.SnapAt + 0.2f).OnPlanks);
            Assert.AreEqual(1f, Falling(ArcheryPlankShow.SnapAt + 0.2f).Open, 1e-4f);
            Assert.AreEqual(ChibiExpression.Grin, Falling(ArcheryPlankShow.WaveAt + 0.1f).Face);
            Assert.AreEqual(0f, Falling(ArcheryPlankShow.WaveAt + 0.1f).Run);
            Assert.Less(Falling(ArcheryPlankShow.SplashAt - 0.02f).Lift, ArcheryCliff.SeaLevel + 0.6f, "바다에 닿기 전에 멈춘다");
            var floating = Falling(ArcheryPlankShow.SurfaceAt + 2f);
            Assert.IsTrue(floating.Floating);
            Assert.AreEqual(ChibiExpression.Joy, floating.Face);
            Assert.AreEqual(ArcheryCliff.SeaLevel, floating.Lift, 0.6f);
        }

        [Test]
        public void 떨어지기_전까지_몸이_튀지_않고_이어진다()
        {
            float last = Falling(0f).Lift;
            for (float age = 0.005f; age < ArcheryPlankShow.SplashAt; age += 0.005f)
            {
                float lift = Falling(age).Lift;
                Assert.Less(Mathf.Abs(lift - last), 0.08f, $"{age:0.000}초");
                last = lift;
            }
        }

        [Test]
        public void 많이_벌어질수록_발은_멀어지고_엉덩이는_내려간다()
        {
            var first = ArcheryPlankPoses.At(new ArcheryPlankMoment { FallAge = -1f, SinceStep = 9f });
            var last = ArcheryPlankPoses.At(new ArcheryPlankMoment { FallAge = -1f, SinceStep = 9f, Spread = 0.9f });
            Assert.AreEqual(0f, first.Lift, 1e-4f);
            Assert.Greater(last.HalfGap, first.HalfGap * 2f);
            Assert.Less(last.Lift, -0.2f);
            Assert.AreEqual(0f, first.Arms, "겨누는 팔은 건드리지 않는다");
        }
    }
}
