using LOP.UI;
using NUnit.Framework;

namespace LOP.Tests
{
    public class StaminaRingRulesTests
    {
        [Test]
        public void Visible_WhileGliding_EvenIfFull()
        {
            Assert.IsTrue(StaminaRingRules.Visible(1f, true, 99f));
        }

        [Test]
        public void Visible_WhenNotFull()
        {
            Assert.IsTrue(StaminaRingRules.Visible(0.7f, false, 99f));
        }

        [Test]
        public void Visible_JustAfterFull_ThenHidden()
        {
            Assert.IsTrue(StaminaRingRules.Visible(1f, false, 0.5f));
            Assert.IsFalse(StaminaRingRules.Visible(1f, false, 0.9f));
        }

        [Test]
        public void Hidden_AfterFullDelay()
        {
            Assert.IsFalse(StaminaRingRules.Visible(1f, false, 5f));
        }

        [Test]
        public void Warning_Below25Percent()
        {
            Assert.IsTrue(StaminaRingRules.Warning(0.2f));
            Assert.IsFalse(StaminaRingRules.Warning(0.25f));
            Assert.IsFalse(StaminaRingRules.Warning(0.8f));
        }

        //  젤다처럼 흐려지지 않고 빨강·초록이 번갈아 나온다 — 경고가 아니면 늘 초록.
        [Test]
        public void 경고_중엔_빨강과_초록이_번갈아_나온다()
        {
            float half = StaminaRingRules.BlinkPeriod * 0.5f;
            Assert.IsTrue(StaminaRingRules.ShowAlertColor(false, true, 0.1f * half));
            Assert.IsFalse(StaminaRingRules.ShowAlertColor(false, true, half + 0.1f * half));
            Assert.IsTrue(StaminaRingRules.ShowAlertColor(false, true, StaminaRingRules.BlinkPeriod + 0.1f * half));
            Assert.IsFalse(StaminaRingRules.ShowAlertColor(false, false, 0.1f * half));
        }

        //  왕눈처럼 바닥난 뒤엔 깜박이지 않고 빨강으로 다 찰 때까지 찬다.
        [Test]
        public void 탈진_중엔_깜박임_없이_늘_빨강()
        {
            float half = StaminaRingRules.BlinkPeriod * 0.5f;
            Assert.IsTrue(StaminaRingRules.ShowAlertColor(true, true, 0.1f * half));
            Assert.IsTrue(StaminaRingRules.ShowAlertColor(true, true, half + 0.1f * half));
            Assert.IsTrue(StaminaRingRules.ShowAlertColor(true, false, half + 0.1f * half));
        }

        [Test]
        public void 바닥나면_탈진_다_찰_때까지_유지()
        {
            Assert.IsFalse(StaminaRingRules.Exhausted(false, 0.12f, 0.1f), "줄어드는 중엔 아직 아니다");
            Assert.IsTrue(StaminaRingRules.Exhausted(false, 0.01f, 0f), "바닥나는 순간");
            Assert.IsTrue(StaminaRingRules.Exhausted(true, 0.29f, 0.3f), "다시 차는 중 — 25%를 넘어도");
            Assert.IsTrue(StaminaRingRules.Exhausted(true, 0.98f, 0.99f));
            Assert.IsFalse(StaminaRingRules.Exhausted(true, 0.99f, 1f), "다 차면 초록으로");
        }

        //  되살아나며 한 번에 다 차고 곧바로 활공해 100%를 못 본 경우에도 풀려야 한다(실제 판에서 겪음).
        [Test]
        public void 한_번에_다_채워지면_탈진이_풀린다()
        {
            Assert.IsFalse(StaminaRingRules.Exhausted(true, 0.05f, 0.92f));
        }
    }
}
