using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class KnockbackCapsuleDropTests
    {
        [Test]
        public void IsFalling_OnlyDuringWarning()
        {
            var c = new KnockbackCapsules.Capsule(1, Vector2.zero, 200, KnockbackCapsules.Unbroken);
            Assert.IsFalse(KnockbackCapsuleView.IsFalling(c, 124.9, 75), "예고 전");
            Assert.IsTrue(KnockbackCapsuleView.IsFalling(c, 125, 75));
            Assert.IsTrue(KnockbackCapsuleView.IsFalling(c, 199.9, 75));
            Assert.IsFalse(KnockbackCapsuleView.IsFalling(c, 200, 75), "닿으면 서 있는 캡슐이다");
            Assert.IsFalse(KnockbackCapsuleView.IsFalling(c, 199, 0), "예고가 0이면 떨어지는 그림도 없다");
        }
    }
}
