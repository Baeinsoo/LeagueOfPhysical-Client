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
            var other = KnockbackHazardFx.CuesFor(false, Vector3.zero, KnockbackThemeKind.Arcade, 1f);
            Assert.AreEqual(0, other.Sounds.Count);
            Assert.AreEqual(0, other.Pops.Count);
            Assert.AreEqual(1, other.Bursts.Count, "발밑 불꽃은 남도");
            var mine = KnockbackHazardFx.CuesFor(true, Vector3.zero, KnockbackThemeKind.Arcade, 1f);
            Assert.IsTrue(mine.HasSound(KnockbackSfx.Sizzle));
            Assert.IsTrue(mine.HasPop("찌릿!"));
            Assert.IsTrue(KnockbackHazardFx.CuesFor(true, Vector3.zero, KnockbackThemeKind.Lava, 1f).HasPop("앗뜨!"));
        }

        [Test]
        public void HazardWord_BesideBody_NotOverPercent()
        {
            foreach (float side in new[] { -1f, 1f })
            {
                var at = KnockbackHazardFx.CuesFor(true, new Vector3(3f, 0f, 4f), KnockbackThemeKind.Arcade, side).Pops[0].At;
                Assert.GreaterOrEqual((at.x - 3f) * side, 1.8f, "머리 위 숫자(반폭 약 1 m)와 글자(반폭 약 0.8 m)가 옆으로 안 겹친다");
                Assert.Less(at.y, 1.2f, "머리 위가 아니라 몸 옆");
            }
        }

        [Test]
        public void HazardWord_BehindMovement_AlternatesWhenStill()
        {
            //  글자는 뜬 자리에 남고 숫자는 몸을 따라간다 — 가는 쪽에 띄우면 걸어가며 숫자와 겹친다.
            Assert.AreEqual(-1f, KnockbackHazardFx.WordSideFor(4f, 1f));
            Assert.AreEqual(-1f, KnockbackHazardFx.WordSideFor(4f, -1f), "가는 동안은 계속 뒤쪽");
            Assert.AreEqual(1f, KnockbackHazardFx.WordSideFor(-4f, -1f));
            Assert.AreEqual(-1f, KnockbackHazardFx.WordSideFor(0.1f, 1f), "서 있으면 번갈아");
            Assert.AreEqual(1f, KnockbackHazardFx.WordSideFor(0.1f, -1f), "서 있으면 번갈아");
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

        [Test]
        public void Bump_VeryFastFlight_StillBumps()
        {
            var t = new KnockbackBumpFx.Track();
            KnockbackBumpFx.Step(t, 0f, 80f, true);
            KnockbackBumpFx.Step(t, 0.016f, 79f, true);
            Assert.IsTrue(KnockbackBumpFx.Step(t, 0.032f, 10f, true), "위험도가 높아 아주 빠르게 날아도 부딪힘은 보인다");
        }

        [Test]
        public void Bump_SmallSnapAtLowSpeed_NotABump()
        {
            var t = new KnockbackBumpFx.Track();
            KnockbackBumpFx.Step(t, 0f, 8f, true);
            KnockbackBumpFx.Step(t, 0.016f, 48f, true);
            Assert.IsFalse(KnockbackBumpFx.Step(t, 0.032f, 8f, true), "0.8 m 보정 순간 이동(48 m/s로 읽힘) 뒤 제 속도로 돌아온 것");
        }

        [Test]
        public void Bump_MyBodyUsesDrawnTick()
        {
            Assert.AreEqual(49, KnockbackBumpFx.FlyingCheckTick(mine: true, elapsed: 1.0, interval: 0.02, remoteTick: 7));
            Assert.AreEqual(7, KnockbackBumpFx.FlyingCheckTick(mine: false, elapsed: 1.0, interval: 0.02, remoteTick: 7));
        }
    }
}
