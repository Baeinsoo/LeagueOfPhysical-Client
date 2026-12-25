using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class KnockbackCapsuleDisplayTests
    {
        //  게임 카메라: 높이 13.86m, 뒤 8m, 60도로 내려다본다.
        private static readonly Vector3 Camera = new Vector3(0f, 13.856f, -8f);
        private static readonly Vector3 Forward = Quaternion.Euler(60f, 0f, 0f) * Vector3.forward;

        [TestCase(0f, 0f)]
        [TestCase(5f, 4f)]
        [TestCase(-6f, -2f)]
        public void 떨어지는_동안_화면에서_보이는_크기가_같다(float x, float z)
        {
            var ground = new Vector3(x, 0f, z);
            float landed = Vector3.Dot(ground - Camera, Forward);
            for (float p = 0f; p <= 1f; p += 0.1f)
            {
                var at = ground + Vector3.up * KnockbackCapsuleDisplay.FallHeight(p);
                float apparent = KnockbackCapsuleDisplay.PerspectiveScale(Camera, Forward, at, ground) / Vector3.Dot(at - Camera, Forward);
                Assert.AreEqual(1f / landed, apparent, 1e-4f, $"p={p}");
            }
        }

        [Test]
        public void 높이는_위에서_시작해_착지에_0()
        {
            Assert.AreEqual(KnockbackCapsuleDisplay.DropHeight, KnockbackCapsuleDisplay.FallHeight(0f), 1e-5f);
            Assert.AreEqual(0f, KnockbackCapsuleDisplay.FallHeight(1f), 1e-5f);
        }

        [Test]
        public void 착지하면_납작해졌다가_원래대로()
        {
            var hit = KnockbackCapsuleDisplay.LandSquash(0f);
            Assert.Greater(hit.x, 1f);
            Assert.Less(hit.y, 1f);
            Assert.AreEqual(Vector2.one, KnockbackCapsuleDisplay.LandSquash(KnockbackCapsuleDisplay.LandSeconds));
            Assert.AreEqual(Vector2.one, KnockbackCapsuleDisplay.LandSquash(-1f));
        }
    }
}
