using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>위험 칸 연출(spec §5): 0.45초 박자, 소리·글자는 내 몸만, 칸 불꽃은 시안 빈도의 절반. 부딪힘 판정 포함.</summary>
    public class KnockbackHazardFxTests
    {
        [Test]
        public void Hazard_OnlyMyBody()
        {
            var other = KnockbackHazardFx.CuesFor(false, Vector3.zero, KnockbackThemeKind.Arcade, 0f);
            Assert.AreEqual(0, other.Sounds.Count);
            Assert.AreEqual(0, other.Pops.Count);
            Assert.AreEqual(1, other.Bursts.Count, "발밑 불꽃은 남도");
            var mine = KnockbackHazardFx.CuesFor(true, Vector3.zero, KnockbackThemeKind.Arcade, 0f);
            Assert.IsTrue(mine.HasSound(KnockbackSfx.Sizzle));
            Assert.IsTrue(mine.HasPop("찌릿!"));
            Assert.IsTrue(KnockbackHazardFx.CuesFor(true, Vector3.zero, KnockbackThemeKind.Lava, 0f).HasPop("앗뜨!"));
        }

        [Test]
        public void Hazard_Every045s()
        {
            float clock = 0f;
            int fired = 0;
            for (int i = 0; i < 60; i++) if (KnockbackHazardFx.Step(ref clock, true, 1f / 60f)) fired++;
            Assert.AreEqual(2, fired, "1초에 두 번(0.45초 넘을 때마다)");
            Assert.IsFalse(KnockbackHazardFx.Step(ref clock, false, 1f));
            Assert.AreEqual(0f, clock, "내려오면 처음부터");
        }

        [Test]
        public void TileSparks_HalfMockupRate()
        {
            Assert.AreEqual(8f / 60f, KnockbackHazardFx.TileSparkChance(1f / 60f), 1e-6f);
            Assert.AreEqual(5, KnockbackHazardFx.TilePicksPerFrame);
        }

        [Test]
        public void Bump_SpeedDropWhileFlying_OnceWithCooldown()
        {
            var t = new KnockbackBumpFx.Track();
            Assert.IsFalse(KnockbackBumpFx.Step(t, 0f, 9f, true));
            Assert.IsTrue(KnockbackBumpFx.Step(t, 0.05f, 4.5f, true), "0.1초 안에 4.5 줄었다");
            Assert.IsFalse(KnockbackBumpFx.Step(t, 0.1f, 9f, true));
            Assert.IsFalse(KnockbackBumpFx.Step(t, 0.15f, 1f, true), "쿨다운 안");

            var walking = new KnockbackBumpFx.Track();
            KnockbackBumpFx.Step(walking, 0f, 9f, false);
            Assert.IsFalse(KnockbackBumpFx.Step(walking, 0.05f, 0f, false), "날아가는 중이 아니면 아님");

            var hit = new KnockbackBumpFx.Track { HitAt = 0f };
            KnockbackBumpFx.Step(hit, 0f, 9f, true);
            Assert.IsFalse(KnockbackBumpFx.Step(hit, 0.05f, 0f, true), "맞아서 바뀐 속도는 부딪힘이 아니다");

            var slow = new KnockbackBumpFx.Track();
            KnockbackBumpFx.Step(slow, 0f, 6f, true);
            Assert.IsFalse(KnockbackBumpFx.Step(slow, 0.05f, 3f, true), "3 줄어든 것은 부딪힘이 아니다");
        }

        [Test]
        public void Bump_TeleportFrame_NotABump()
        {
            var t = new KnockbackBumpFx.Track();
            KnockbackBumpFx.Step(t, 0f, 12f, true);
            Assert.IsFalse(KnockbackBumpFx.Step(t, 0.016f, 400f, true), "보정 순간 이동은 속도로 안 본다");
            Assert.IsFalse(KnockbackBumpFx.Step(t, 0.032f, 2f, true), "순간 이동 뒤 멈춘 것도 부딪힘이 아니다");
            var u = new KnockbackBumpFx.Track();
            KnockbackBumpFx.Step(u, 0f, 12f, true);
            Assert.IsTrue(KnockbackBumpFx.Step(u, 0.032f, 2f, true), "양성 대조: 진짜 급정지는 부딪힘");
        }
    }
}
