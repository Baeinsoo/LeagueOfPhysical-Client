using System.Text.RegularExpressions;
using LOP.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LOP.Tests
{
    public class KnockbackThemeTests
    {
        [Test]
        public void For_KnownIds_GiveTheirKind()
        {
            Assert.AreEqual(KnockbackThemeKind.Plain, KnockbackTheme.For(0).Kind);
            Assert.AreEqual(KnockbackThemeKind.Lava, KnockbackTheme.For(1).Kind);
            Assert.AreEqual(KnockbackThemeKind.Arcade, KnockbackTheme.For(2).Kind);
        }

        [Test]
        public void For_UnknownId_IsNull()
        {
            Assert.IsNull(KnockbackTheme.For(3));
            Assert.IsNull(KnockbackTheme.For(-1));
        }

        [Test]
        public void Provider_UnknownId_FallsBackToPlainWithError()
        {
            LogAssert.Expect(LogType.Error, new Regex("맵 25의 9"));
            Assert.AreEqual(KnockbackThemeKind.Plain, KnockbackConfigProvider.ThemeOrPlain(9, 25).Kind);
        }

        [Test]
        public void Provider_KnownId_NoError()
        {
            Assert.AreEqual(KnockbackThemeKind.Arcade, KnockbackConfigProvider.ThemeOrPlain(2, 25).Kind);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void ArcadePillarKind_SameSeed_SameKinds_AndAllFiveDifferentInARow()
        {
            for (ulong seed = 0; seed < 12; seed++)
            {
                var seen = new bool[5];
                for (int i = 0; i < 5; i++)
                {
                    int k = KnockbackTheme.ArcadePillarKind(i, seed);
                    Assert.AreEqual(k, KnockbackTheme.ArcadePillarKind(i, seed));
                    Assert.That(k, Is.InRange(0, 4));
                    seen[k] = true;
                }
                CollectionAssert.DoesNotContain(seen, false, $"씨앗 {seed}: 기둥 다섯이 다섯 종을 하나씩");
            }
            // 씨앗이 시작 종류를 바꾼다.
            Assert.AreNotEqual(KnockbackTheme.ArcadePillarKind(0, 0), KnockbackTheme.ArcadePillarKind(0, 1));
            Assert.AreEqual(KnockbackTheme.ArcadePillarKind(0, 0), KnockbackTheme.ArcadePillarKind(0, 5));
        }

        [Test]
        public void ArcadePillarKind_HugeSeed_StaysInRange()
        {
            Assert.That(KnockbackTheme.ArcadePillarKind(3, ulong.MaxValue), Is.InRange(0, 4));
        }

        [Test]
        public void RainbowTile_FollowsFormula()
        {
            // (x−z)·0.035 + t·0.07 = 0 → 색상 0(빨강 쪽), 밝기 0.70.
            var c = KnockbackTheme.RainbowTile(0, 0, 0f);
            var expected = KnockbackTheme.FromHsl(0f, 0.9f, 0.70f);
            Assert.AreEqual(expected.r, c.r, 1e-4f);
            Assert.AreEqual(expected.g, c.g, 1e-4f);
            // 체크 무늬의 다른 칸은 밝기만 0.76.
            var odd = KnockbackTheme.RainbowTile(1, 0, 0f);
            var oddExpected = KnockbackTheme.FromHsl(0.035f, 0.9f, 0.76f);
            Assert.AreEqual(oddExpected.r, odd.r, 1e-4f);
            Assert.AreEqual(oddExpected.b, odd.b, 1e-4f);
            // 시간이 흐르면 색이 바뀐다.
            Assert.AreNotEqual(c, KnockbackTheme.RainbowTile(0, 0, 3f));
        }

        [Test]
        public void HazardWave_PeaksAndTroughs()
        {
            // sin(π/2)=1 → 1, sin(0)=0 → 0.
            Assert.AreEqual(1f, KnockbackTheme.HazardWave(Mathf.PI / 2f / 0.9f, 0f), 1e-4f);
            Assert.AreEqual(0f, KnockbackTheme.HazardWave(0f, 0f), 1e-6f);
        }

        [Test]
        public void FromHsl_PrimaryColors()
        {
            var red = KnockbackTheme.FromHsl(0f, 1f, 0.5f);
            Assert.AreEqual(1f, red.r, 1e-4f); Assert.AreEqual(0f, red.g, 1e-4f); Assert.AreEqual(0f, red.b, 1e-4f);
            var cyan = KnockbackTheme.FromHsl(0.5f, 1f, 0.5f);
            Assert.AreEqual(0f, cyan.r, 1e-4f); Assert.AreEqual(1f, cyan.g, 1e-4f); Assert.AreEqual(1f, cyan.b, 1e-4f);
        }

        [Test]
        public void Hex_ReadsChannels()
        {
            var c = KnockbackTheme.Hex(0xFF8000);
            Assert.AreEqual(1f, c.r, 1e-4f); Assert.AreEqual(128f / 255f, c.g, 1e-4f); Assert.AreEqual(0f, c.b, 1e-4f);
        }

        [Test]
        public void FallFx_CrossedDown_OnlyGoingDownThroughLevel()
        {
            Assert.IsTrue(KnockbackFallFxView.CrossedDown(-3f, -4f, -3.5f));
            Assert.IsFalse(KnockbackFallFxView.CrossedDown(-4f, -3f, -3.5f), "올라갈 땐 아님");
            Assert.IsFalse(KnockbackFallFxView.CrossedDown(-4f, -5f, -3.5f), "이미 아래");
            Assert.IsFalse(KnockbackFallFxView.CrossedDown(0f, -1f, -3.5f), "아직 위");
        }

        [Test]
        public void ZoneRingColor_PlainIsRed_ArcadeCycles_BlinkDimsAlpha()
        {
            var plain = KnockbackZoneView.RingColor(KnockbackTheme.Plain(), 0f, false);
            Assert.AreEqual(new Color(1f, 0.15f, 0.15f, 1f), plain);
            Assert.AreEqual(0.35f, KnockbackZoneView.RingColor(KnockbackTheme.Lava(), 0f, true).a, 1e-6f);
            var lava = KnockbackZoneView.RingColor(KnockbackTheme.Lava(), 5f, false);
            Assert.AreEqual(KnockbackTheme.Hex(0xFF8A2A), lava);
            var arcade = KnockbackTheme.Arcade();
            Assert.AreNotEqual(KnockbackZoneView.RingColor(arcade, 0f, false), KnockbackZoneView.RingColor(arcade, 1f, false));
        }

        // 금 가는 바닥(21·22)은 테마 전과 똑같이 보여야 한다 — 지운 상수값을 그대로 박아 둔다.
        [Test]
        public void Plain_KeepsOldLook()
        {
            var t = KnockbackTheme.Plain();
            Assert.AreEqual(0.4f, t.TileThickness);
            Assert.AreEqual((Color32)new Color32(0xE9, 0xC4, 0x6A, 0xFF), (Color32)t.TileA);
            Assert.AreEqual((Color32)new Color32(0xD4, 0xAE, 0x52, 0xFF), (Color32)t.TileB);
            Assert.AreEqual((Color32)new Color32(0xE0, 0x3A, 0x30, 0xFF), (Color32)t.Warning);
            Assert.AreEqual((Color32)new Color32(0xFF, 0x5A, 0x1F, 0xFF), (Color32)t.HazardA);
            Assert.AreEqual((Color32)new Color32(0xE6, 0x4A, 0x14, 0xFF), (Color32)t.HazardB);
            Assert.AreEqual((Color32)new Color32(0xFF, 0xF4, 0xE0, 0xFF), (Color32)t.CollapseWarning);
            Assert.AreEqual(new Color(1f, 0.15f, 0.15f), t.CurrentRing);
            Assert.AreEqual(new Color(1f, 0.8f, 0.2f, 0.45f), t.SuperWindup);
            Assert.AreEqual(new Color(1f, 0.95f, 0.6f, 0.8f), t.SuperSlam);
            Assert.IsFalse(t.RainbowFloor);
            Assert.IsFalse(t.AnimatedHazard);
            Assert.IsFalse(t.RainbowShots);
            Assert.IsFalse(t.BombRing);
        }

        [Test]
        public void PaintSlot_SameSlotSameColor_AndStaysInRange()
        {
            var arcade = KnockbackTheme.Arcade();
            var lava = KnockbackTheme.Lava();
            for (float s = 0f; s < 20f; s += 0.37f)
            for (int x = -12; x <= 12; x += 3)
            for (int z = -12; z <= 12; z += 5)
            {
                int n = KnockbackFloorView.PaintSlot(arcade, KnockbackFloorView.TileLook.Normal, x, z, 5f, s);
                Assert.That(n, Is.InRange(0, KnockbackFloorView.HueSteps * 2 - 1));
                int h = KnockbackFloorView.PaintSlot(arcade, KnockbackFloorView.TileLook.Hazard, x, z, 5f, s);
                Assert.That(h, Is.InRange(100, 100 + 3 * KnockbackFloorView.WaveSteps - 1));
                int l = KnockbackFloorView.PaintSlot(lava, KnockbackFloorView.TileLook.Hazard, x, z, 5f, s);
                Assert.That(l, Is.InRange(200, 200 + KnockbackFloorView.WaveSteps - 1));
            }
            // 오락실 체크 무늬: 이웃 칸은 같은 색상 단계라도 밝기가 달라야 한다.
            int a = KnockbackFloorView.PaintSlot(arcade, KnockbackFloorView.TileLook.Normal, 0, 0, 0f, 0f);
            int b = KnockbackFloorView.PaintSlot(arcade, KnockbackFloorView.TileLook.Normal, 1, 0, 0f, 0f);
            Assert.AreNotEqual(a & 1, b & 1);
            Assert.AreNotEqual(KnockbackFloorView.SlotColor(arcade, a), KnockbackFloorView.SlotColor(arcade, a ^ 1));
            // 용암 위험 칸의 양 끝 단계는 두 주황 그대로.
            Assert.AreEqual(lava.HazardA, KnockbackFloorView.SlotColor(lava, 200));
            Assert.AreEqual(lava.HazardB, KnockbackFloorView.SlotColor(lava, 200 + KnockbackFloorView.WaveSteps - 1));
        }

        // 오락실 바닥은 처음 시안 그대로(사용자 12-06) — 탄은 바닥을 누르지 않고 테두리로 떼어 낸다. 테두리는 오락실만.
        [Test]
        public void ArcadeFloor_KeepsFirstLook_AndShotsGetOutline()
        {
            Assert.AreEqual(0.9f, KnockbackTheme.RainbowSaturation);
            Assert.AreEqual(0.70f, KnockbackTheme.RainbowLightEven);
            Assert.AreEqual(0.76f, KnockbackTheme.RainbowLightOdd);
            Assert.AreEqual(0.07f, KnockbackTheme.RainbowHue(0, 0, 1f), 1e-5f);
            Assert.That(KnockbackTheme.Arcade().ShotOutline.a, Is.GreaterThan(0f));
            Assert.AreEqual(0f, KnockbackTheme.Plain().ShotOutline.a);
            Assert.AreEqual(0f, KnockbackTheme.Lava().ShotOutline.a);
        }

        // 위험 지대가 가운데 무지개 바닥보다 화려하면 시선이 판 밖으로 간다(사용자 12-06) — 네온 물결의 색 진하기(최대−최소 채널)를 묶는다.
        [Test]
        public void ArcadeHazard_IsToneDown_FloorUntouched()
        {
            var arcade = KnockbackTheme.Arcade();
            float maxChroma = 0f;
            for (int slot = 100; slot < 100 + 3 * KnockbackFloorView.WaveSteps; slot++)
            {
                var c = KnockbackFloorView.SlotColor(arcade, slot);
                maxChroma = Mathf.Max(maxChroma, Mathf.Max(c.r, Mathf.Max(c.g, c.b)) - Mathf.Min(c.r, Mathf.Min(c.g, c.b)));
            }
            Assert.That(maxChroma, Is.LessThan(0.4f), "위험 지대 네온이 너무 진하다");
            Assert.That(maxChroma, Is.GreaterThan(0.2f), "물결 색이 다 빠지면 위험 지대로 안 읽힌다");
            // 안전 칸(슬롯 0 = 색상 칸 0의 짝수 칸)은 처음 시안 색 그대로 — 위험 지대 톤 다운이 번지지 않았나.
            Assert.AreEqual(KnockbackTheme.FromHsl(0.5f / KnockbackFloorView.HueSteps, 0.9f, 0.70f), KnockbackFloorView.SlotColor(arcade, 0));
        }
    }
}
