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
            Assert.IsTrue(StaminaRingRules.Warning(0.19f));
            Assert.IsFalse(StaminaRingRules.Warning(0.2f), "탈진이 풀리는 20%부터는 깜박이지 않는다");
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

        //  왕눈처럼 바닥난 뒤엔 깜박이지 않고 탈진이 풀릴 때까지 빨강으로 찬다.
        [Test]
        public void 탈진_중엔_깜박임_없이_늘_빨강()
        {
            float half = StaminaRingRules.BlinkPeriod * 0.5f;
            Assert.IsTrue(StaminaRingRules.ShowAlertColor(true, true, 0.1f * half));
            Assert.IsTrue(StaminaRingRules.ShowAlertColor(true, true, half + 0.1f * half));
            Assert.IsTrue(StaminaRingRules.ShowAlertColor(true, false, half + 0.1f * half));
        }
    }
}
