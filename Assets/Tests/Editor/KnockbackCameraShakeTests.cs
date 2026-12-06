using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>시안 shake·punch(spec §5): 큰 값으로 올림, 초당 1.5 감소, 0.35 m 한도, 흔들림 끄기, 당김은 가운데서 가장 깊다.</summary>
    public class KnockbackCameraShakeTests
    {
        private KnockbackCameraShake shake;
        private Vector3 applied;

        [SetUp]
        public void SetUp()
        {
            shake = new KnockbackCameraShake(null) { ShakeOff = false };
            shake.applyOffset = v => applied = v;
            shake.random = () => 1f;
            shake.distance = () => 20f;
        }

        [Test]
        public void Shake_TakesMax_NotSum()
        {
            shake.AddShake(0.4f);
            shake.AddShake(0.2f);
            Assert.AreEqual(0.4f, shake.Shake, 1e-5f);
        }

        [Test]
        public void Shake_Decays15PerSecond()
        {
            shake.AddShake(0.5f);
            shake.Advance(0.2f);
            Assert.AreEqual(0.2f, shake.Shake, 1e-5f);
            shake.Advance(1f);
            Assert.AreEqual(0f, shake.Shake);
        }

        [Test]
        public void Shake_CappedAt035()
        {
            shake.AddShake(1f);
            var o = shake.Advance(0f);
            Assert.LessOrEqual(o.magnitude, 0.35f + 1e-5f);
            Assert.Greater(o.magnitude, 0.3f, "양성 대조: 가득 흔들면 한도까지 간다");
        }

        [Test]
        public void Shake_Off_Zero()
        {
            shake.ShakeOff = true;
            shake.AddShake(1f);
            Assert.AreEqual(Vector3.zero, shake.Advance(0f));
        }

        [Test]
        public void Punch_ShakeOff_NoMotion()
        {
            shake.ShakeOff = true;
            shake.Punch();
            Assert.AreEqual(Vector3.zero, shake.Advance(0.5f / KnockbackCameraShake.PunchDecayPerSecond), "흔들림을 끄면 당김도 없다");
        }

        [Test]
        public void Punch_PeaksMidway_DecaysToZero()
        {
            shake.Punch();
            Assert.AreEqual(0f, shake.Advance(0f).z, 1e-4f, "막 시작할 땐 아직 안 다가감");
            float mid = shake.Advance(0.5f / KnockbackCameraShake.PunchDecayPerSecond).z;
            Assert.AreEqual(20f * 0.12f, mid, 1e-3f, "가운데서 거리의 12%");
            shake.Advance(1f);
            Assert.AreEqual(0f, applied.z, 1e-5f);
        }
    }
}
