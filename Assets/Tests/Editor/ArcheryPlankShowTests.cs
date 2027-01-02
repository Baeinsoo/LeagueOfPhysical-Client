using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ArcheryPlankShowTests
    {
        private static readonly ArcheryResultShow Four = new ArcheryResultShow(4, 3, false, 0, true);

        [Test]
        public void 박자마다_한_칸씩_벌어진다()
        {
            Assert.AreEqual(0, ArcheryPlankShow.StepsDone(Four.StepAt(0) - 0.01f, Four, 3));
            Assert.AreEqual(1, ArcheryPlankShow.StepsDone(Four.StepAt(0) + 0.01f, Four, 3));
            Assert.AreEqual(3, ArcheryPlankShow.StepsDone(60f, Four, 3));
            Assert.AreEqual(1, ArcheryPlankShow.StepsDone(60f, Four, 1));
        }

        [Test]
        public void 마지막_칸을_잃는_박자에_떨어진다()
        {
            Assert.AreEqual(Four.StepAt(1), ArcheryPlankShow.FallAt(2, 3, Four), 1e-4f);
            Assert.IsTrue(float.IsPositiveInfinity(ArcheryPlankShow.FallAt(4, 3, Four)));
            Assert.IsTrue(float.IsPositiveInfinity(ArcheryPlankShow.FallAt(1, 0, Four)));
        }

        [TestCase(1)]
        [TestCase(8)]
        public void 가장_늦게_떨어져도_다음_과녁_전에_물_위로_솟아_손을_흔든다(int shooters)
        {
            const int worst = 4;   // 한 발 맵에서 한 번에 벌어지는 최대
            var show = new ArcheryResultShow(shooters, worst, someoneFalls: true, tenPush: 1, firstOrLast: false);
            float surfaced = ArcheryPlankShow.FallAt(worst, worst, show) + ArcheryPlankShow.SurfaceAt;
            Assert.Less(surfaced + 1f, show.Length);
        }

        [Test]
        public void 세트에서_떨어져도_물_위로_솟은_다음에_넘어간다()
        {
            const float fallSpeed = 1.9f;
            var story = new ArcherySetStory(new[] { new ArcherySetEnd("a", 28, 0, 8), new ArcherySetEnd("b", 20, 5, 0) }, 30, decided: true);
            var show = new ArcheryResultShow(story);
            float surfaced = ArcheryPlankShow.FallAt(5, 5, show) + ArcheryPlankShow.SurfaceAt / fallSpeed;
            Assert.Less(surfaced + 0.2f, show.Length);
        }

        private static ArcheryPlankPose Hero(ArcherySetHero hero, float age)
            => ArcheryPlankPoses.At(new ArcheryPlankMoment { Now = 1f + age, FallAge = -1f, SinceStep = 9f, Spread = 0.8f, Hero = hero, HeroAge = age });

        [Test]
        public void 벼랑_끝_1등은_만세를_하고_한_칸_남은_사람은_휘청이다_한숨을_쉰다()
        {
            Assert.AreEqual(ChibiExpression.Cheer, Hero(ArcherySetHero.Clutch, 0.8f).Face);
            Assert.Less(Hero(ArcherySetHero.Clutch, 0.8f).ArmLeft, -40f);
            Assert.AreEqual(ChibiExpression.Surprise, Hero(ArcherySetHero.NearMiss, 0.1f).Face);
            Assert.AreEqual(ChibiExpression.Joy, Hero(ArcherySetHero.NearMiss, ArcheryPlankPoses.StaggerSeconds + 0.1f).Face);
        }

        [Test]
        public void 벌어지기_직전에는_몸을_움츠린다()
        {
            var still = ArcheryPlankPoses.At(new ArcheryPlankMoment { FallAge = -1f, SinceStep = 9f, Pending = true });
            var braced = ArcheryPlankPoses.At(new ArcheryPlankMoment { FallAge = -1f, SinceStep = 9f, Pending = true, Brace = 1f });
            Assert.Less(braced.Stretch.y, still.Stretch.y);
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

        [Test]
        public void 정적에는_10점을_쏜_사람만_웃고_나머지는_아래를_본다()
        {
            var smug = ArcheryPlankPoses.At(new ArcheryPlankMoment { FallAge = -1f, SinceStep = 9f, Smug = true });
            var dread = ArcheryPlankPoses.At(new ArcheryPlankMoment { FallAge = -1f, SinceStep = 9f, Dread = true });
            Assert.AreEqual(ChibiExpression.Grin, smug.Face);
            Assert.AreEqual(ChibiExpression.Surprise, dread.Face);
            Assert.Greater(dread.Nod, 20f);
            Assert.Less(smug.Nod, 0f);
        }

        [Test]
        public void 다리가_먼저_벌어지면_몸은_아직_위에_있고_길쭉하다()
        {
            var settled = ArcheryPlankPoses.At(new ArcheryPlankMoment { FallAge = -1f, SinceStep = 0.05f, Spread = 0.5f });
            var late = ArcheryPlankPoses.At(new ArcheryPlankMoment { FallAge = -1f, SinceStep = 0.05f, Spread = 0.5f, BodyLag = 0.1f });
            Assert.AreEqual(settled.HalfGap, late.HalfGap, 1e-4f);
            Assert.Greater(late.Lift, settled.Lift);
            Assert.Greater(late.Stretch.y, settled.Stretch.y);
        }

        [Test]
        public void 더_벌어질_칸이_남은_동안은_놀란_자세가_안_풀린다()
            => Assert.AreEqual(ChibiExpression.Surprise, ArcheryPlankPoses.At(new ArcheryPlankMoment { FallAge = -1f, SinceStep = 0.6f, Pending = true }).Face);

        [TestCase(true)]
        [TestCase(false)]
        public void 카메라가_물러난_뒤_이름표의_점수와_잃을_칸을_읽을_틈이_있다(bool tenPush)
        {
            var feel = UnityEditor.AssetDatabase.LoadAssetAtPath<ArcheryFeelSettings>("Assets/Archery/ArcheryFeelSettings.asset");
            var show = new ArcheryResultShow(5, 3, false, tenPush ? 1 : 0, true);
            Assert.GreaterOrEqual(show.StepAt(0) - show.PushAt - 0.85f * feel.wideSeconds, 0.6f);
        }
    }
}
