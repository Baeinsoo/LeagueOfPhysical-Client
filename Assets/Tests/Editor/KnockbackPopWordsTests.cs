using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>튀는 글자(spec §5): 16칸 풀, 넘치면 가장 오래된 칸, 시안 글자 크기·색, 튀어 오르는 모양.</summary>
    public class KnockbackPopWordsTests
    {
        [Test]
        public void PopWords_Pool_Reuses()
        {
            var words = new KnockbackPopWords(KnockbackTheme.Lava());
            for (int i = 0; i < KnockbackPopWords.Capacity; i++) words.Show(Vector3.zero, "w" + i, KnockbackPopStyle.Hit);
            Assert.AreEqual("w0", words.SlotAt(0).Text);
            words.Show(Vector3.one, "w16", KnockbackPopStyle.Small);
            Assert.AreEqual("w16", words.SlotAt(0).Text, "17번째는 가장 오래된 자리");
            Assert.AreEqual("w1", words.SlotAt(1).Text);
            Assert.AreEqual(Vector3.one, words.SlotAt(0).World);
            words.ShowScreen("장외!", 1f);
            Assert.IsTrue(words.SlotAt(1).OnScreen);
            Assert.AreEqual(KnockbackPopStyle.Big, words.SlotAt(1).Style);
        }

        [Test]
        public void Style_SizesAndColors_FromMockup()
        {
            Assert.AreEqual(30f * 1080f / 585f, KnockbackPopWords.FontPx(KnockbackPopStyle.Hit), 1e-3f);
            Assert.Less(KnockbackPopWords.FontPx(KnockbackPopStyle.Small), KnockbackPopWords.FontPx(KnockbackPopStyle.Hot));
            Assert.AreEqual(KnockbackTheme.Hex(0x6FF3FF), KnockbackPopWords.ColorOf(KnockbackPopStyle.Hot, KnockbackThemeKind.Arcade));
            Assert.AreEqual(KnockbackTheme.Hex(0xFFB347), KnockbackPopWords.ColorOf(KnockbackPopStyle.Hot, KnockbackThemeKind.Lava));
        }

        [Test]
        public void Curve_Overshoots_ThenFades()
        {
            Assert.AreEqual(0.4f, KnockbackPopWords.Curve(KnockbackPopStyle.Hit, 0f).scale, 1e-4f);
            Assert.AreEqual(1.2f, KnockbackPopWords.Curve(KnockbackPopStyle.Hit, 0.18f).scale, 1e-4f);
            Assert.AreEqual(0f, KnockbackPopWords.Curve(KnockbackPopStyle.Hit, 1f).alpha, 1e-4f);
            Assert.AreEqual(1f, KnockbackPopWords.Curve(KnockbackPopStyle.Big, 0.5f).alpha, 1e-4f, "큰 글자는 끝까지 남는다");
        }

        [Test]
        public void Glow_HurtFlashesThenOff_EdgeAlphaRises()
        {
            var glow = new KnockbackScreenGlow();
            glow.FlashHurt(10f);
            Assert.AreEqual(0.55f, glow.Hurt(10.2f), 1e-5f);
            Assert.AreEqual(0f, glow.Hurt(10.41f));
            glow.OnHazard = true;
            Assert.AreEqual(0.7f, glow.Heat, 1e-5f);
            Assert.AreEqual(0f, KnockbackScreenGlow.EdgeAlpha(0.3f, false));
            Assert.AreEqual(1f, KnockbackScreenGlow.EdgeAlpha(1f, false), 1e-5f);
        }
    }
}
