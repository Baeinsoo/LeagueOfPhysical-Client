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
            Assert.IsTrue(StaminaRingRules.ShowAlertColor(true, 0.1f * half));
            Assert.IsFalse(StaminaRingRules.ShowAlertColor(true, half + 0.1f * half));
            Assert.IsTrue(StaminaRingRules.ShowAlertColor(true, StaminaRingRules.BlinkPeriod + 0.1f * half));
            Assert.IsFalse(StaminaRingRules.ShowAlertColor(false, 0.1f * half));
        }

        //  다 떨어져 채울 호가 없을 때도 경고 깜박임이 보여야 한다 — 뒤 고리를 빨강으로 칠한다.
        [Test]
        public void 바닥났을_때는_뒤_고리가_경고색으로_깜박인다()
        {
            Assert.AreNotEqual(StaminaRingElement.TrackColorFor(0f, false), StaminaRingElement.TrackColorFor(0f, true));
            Assert.AreEqual(StaminaRingElement.TrackColorFor(0.5f, false), StaminaRingElement.TrackColorFor(0.5f, true), "호가 있으면 뒤 고리는 그대로");
        }
    }
}
