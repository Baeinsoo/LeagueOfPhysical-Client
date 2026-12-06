using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>시안 burst·ring 그대로(spec §5): 중력·방향, 끝색 조각은 커지며 사라짐, 풀이 넘치면 가장 오래된 자리.</summary>
    public class KnockbackBurstFxTests
    {
        private KnockbackBurstFx fx;

        [SetUp]
        public void SetUp() => fx = new KnockbackBurstFx();

        [TearDown]
        public void TearDown() => fx.Dispose();

        [Test]
        public void Particle_FallsWithGravity_ShrinksToZero()
        {
            var p = new KnockbackBurstFx.Particle { Velocity = Vector3.zero, Gravity = 10f, Life = 1f, MaxLife = 1f, Size = 1f };
            float s1 = KnockbackBurstFx.Step(ref p, 0.5f);
            Assert.AreEqual(-5f, p.Velocity.y, 1e-4f);
            Assert.AreEqual(-2.5f, p.Position.y, 1e-4f);
            Assert.AreEqual(0.5f, s1, 1e-4f, "끝색 없는 조각은 남은 수명만큼 작아진다");
            Assert.AreEqual(0f, KnockbackBurstFx.Step(ref p, 0.6f));
        }

        [Test]
        public void Particle_WithFadeColor_GrowsAsSmoke()
        {
            var p = new KnockbackBurstFx.Particle { Gravity = 0f, Life = 1f, MaxLife = 1f, Size = 1f, From = Color.red, To = Color.gray };
            float early = KnockbackBurstFx.Step(ref p, 0.1f);
            float late = KnockbackBurstFx.Step(ref p, 0.8f);
            Assert.Greater(late, early);
            Assert.AreEqual(3, KnockbackBurstFx.FadeStep(p), "거의 다 연기색");
        }

        [Test]
        public void Burst_Dir_PushesAlong()
        {
            fx.Burst(Vector3.zero, 50, new[] { Color.white }, 2f, 1f, 0.1f, 0f, 1f, Vector2.right);
            float sumX = 0f;
            for (int i = 0; i < 50; i++) sumX += fx.ParticleAt(i).Velocity.x;
            Assert.Greater(sumX / 50f, 1.4f, "방향 성분 +2에 무작위 퍼짐은 평균 0");
        }

        [Test]
        public void Pool_Overflow_ReusesOldest()
        {
            fx.Burst(Vector3.zero, KnockbackBurstFx.MaxParticles, new[] { Color.white }, 1f, 1f, 0.1f);
            Assert.AreEqual(0, fx.NextParticleIndex, "다 찼으면 다음은 맨 처음 자리");
            fx.Burst(new Vector3(9f, 0f, 0f), 1, new[] { Color.red }, 0f, 0f, 0.1f);
            Assert.AreEqual(9f, fx.ParticleAt(0).Position.x);
            Assert.AreEqual(Color.red, fx.ParticleAt(0).From);
        }

        [Test]
        public void Ring_GrowsThenGone()
        {
            fx.Ring(Vector3.zero, 0.4f, 2.6f, 0.35f, Color.white, 0.85f);
            fx.Advance(0.175f);
            Assert.AreEqual(1.5f, fx.RingScale(0), 0.01f);
            fx.Advance(0.2f);
            Assert.AreEqual(0f, fx.RingScale(0));
        }
    }
}
