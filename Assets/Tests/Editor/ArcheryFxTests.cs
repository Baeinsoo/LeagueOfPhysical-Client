using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ArcheryFxTests
    {
        //  0.5초 동안 3 m까지 커지며 옅어지고, 끝나면 사라진다.
        [TestCase(0f, 0f, 1f)]
        [TestCase(0.25f, 1.5f, 0.5f)]
        [TestCase(0.5f, 3f, 0f)]
        public void 고리는_커지며_옅어진다(float t, float radius, float alpha)
        {
            var ring = new ArcheryFxRing(0.5f, 3f, new Color32(255, 255, 255, 255));
            Assert.IsTrue(ring.At(t, out float r, out float a));
            Assert.AreEqual(radius, r, 1e-4f);
            Assert.AreEqual(alpha, a, 1e-4f);
        }

        [Test]
        public void 끝난_고리와_길이가_없는_고리는_안_보인다()
        {
            Assert.IsFalse(new ArcheryFxRing(0.5f, 3f, default).At(0.51f, out _, out _));
            Assert.IsFalse(new ArcheryFxRing(0f, 3f, default).At(0f, out _, out _));
        }
    }
}
