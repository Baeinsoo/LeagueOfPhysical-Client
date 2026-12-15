using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class SkydiveDownedLookTests
    {
        [Test]
        public void 땅은_납작하게()
        {
            var s = SkydiveDownedLook.ModelScale(SkydiveRespawnCause.Landing, 0.5f);
            Assert.AreEqual(0.15f, s.y, 0.01f);
            Assert.AreEqual(1.4f, s.x, 0.01f);
        }

        [Test]
        public void 문은_종잇장()
        {
            Assert.AreEqual(0.08f, SkydiveDownedLook.ModelScale(SkydiveRespawnCause.Door, 0.5f).z, 0.01f);
        }

        [Test]
        public void 레이저는_크기_그대로()
        {
            Assert.AreEqual(Vector3.one, SkydiveDownedLook.ModelScale(SkydiveRespawnCause.Laser, 0.5f));
        }

        [Test]
        public void 펑_뒤엔_줄어_사라진다()
        {
            Assert.AreEqual(Vector3.zero, SkydiveDownedLook.ModelScale(SkydiveRespawnCause.Laser, 1f));
            Assert.Less(SkydiveDownedLook.ModelScale(SkydiveRespawnCause.Laser, 0.92f).x, 1f);
            Assert.IsTrue(SkydiveDownedLook.Hidden(1f));
            Assert.IsFalse(SkydiveDownedLook.Hidden(0.99f));
        }

        [Test]
        public void 진행률은_0과_1_사이()
        {
            Assert.AreEqual(0f, SkydiveDownedLook.Progress(50f, 100, 200));
            Assert.AreEqual(1f, SkydiveDownedLook.Progress(500f, 100, 200));
            Assert.AreEqual(0.5f, SkydiveDownedLook.Progress(150f, 100, 200), 1e-4f);
            Assert.AreEqual(1f, SkydiveDownedLook.Progress(150f, 100, 100));
        }

        [Test]
        public void 문은_내려가며_팔랑인다()
        {
            var o = SkydiveDownedLook.ModelOffset(SkydiveRespawnCause.Door, 0.5f);
            Assert.Less(o.y, 0f);
            Assert.AreNotEqual(0f, o.x);
            Assert.AreEqual(Vector3.zero, SkydiveDownedLook.ModelOffset(SkydiveRespawnCause.Landing, 0.5f));
        }
    }
}
