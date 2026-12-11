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
    }
}
