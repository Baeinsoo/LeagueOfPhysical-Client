using System.Collections.Generic;
using LOP.UI;
using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>탄 없음 딸깍(spec §5): 탄 0에 쏘면 내 귀에만 딸깍, 발사 입력은 그대로 넘긴다.</summary>
    public class KnockbackEmptyClickTests
    {
        private sealed class FakeSound : IKnockbackSound
        {
            public readonly List<KnockbackSfx> Played = new List<KnockbackSfx>();
            public void Play(KnockbackSfx sfx, float volume = 1f) => Played.Add(sfx);
        }

        [Test]
        public void Fire_NoAmmo_PlaysEmpty()
        {
            var sound = new FakeSound();
            float sent = float.NaN;
            KnockbackPadViewModel.Fire(30f, 0, y => sent = y, sound);
            CollectionAssert.AreEqual(new[] { KnockbackSfx.Empty }, sound.Played);
            Assert.AreEqual(30f, sent, "발사 입력은 그대로");

            KnockbackPadViewModel.Fire(40f, 2, y => sent = y, sound);
            KnockbackPadViewModel.Fire(50f, -1, y => sent = y, sound);
            Assert.AreEqual(1, sound.Played.Count, "탄이 있거나 총이 없으면 소리 없음");
            Assert.AreEqual(50f, sent);
        }
    }
}
