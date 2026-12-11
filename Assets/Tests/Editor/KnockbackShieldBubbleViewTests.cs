using NUnit.Framework;

namespace LOP.Tests
{
    public class KnockbackShieldBubbleViewTests
    {
        [Test]
        public void Bubble_FollowsSkill()
        {
            Assert.IsTrue(KnockbackShieldBubbleView.ShowsBubble(KnockbackSkill.Shield, false));
            Assert.IsFalse(KnockbackShieldBubbleView.ShowsBubble(KnockbackSkill.None, false));
            Assert.IsFalse(KnockbackShieldBubbleView.ShowsBubble(KnockbackSkill.Spread, false));
            Assert.IsFalse(KnockbackShieldBubbleView.ShowsBubble(KnockbackSkill.Shield, true), "탈락하면 없다");
        }
    }
}
