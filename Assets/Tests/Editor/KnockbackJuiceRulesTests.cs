using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>사건 → 연출 표(spec §5): 누가·얼마나 가까운가에 따라 소리·글자·흔들림이 갈린다.</summary>
    public class KnockbackJuiceRulesTests
    {
        private static KnockbackCues Cues(KnockbackFx fx, KnockbackThemeKind kind = KnockbackThemeKind.Arcade, float d = 5f, int pick = 0)
            => KnockbackJuiceRules.CuesFor(fx, kind, d, pick);

        private static KnockbackFx Hit(bool mine, bool aboutMe = false, bool big = false)
            => new KnockbackFx(KnockbackFxKind.Hit, Vector3.zero, "a", "b", mine, aboutMe, big, amount: 8);

        [Test]
        public void Hit_MyShot_HitWordAndRing26()
        {
            var c = Cues(Hit(true), pick: 1);
            Assert.IsTrue(c.HasPop("팡!"));
            Assert.AreEqual(2.6f, c.Rings[0].R1);
            Assert.AreEqual(16, c.Bursts[0].Count);
            Assert.IsTrue(c.HasPop("+8%"));
            Assert.AreEqual(1f, c.Sounds[0].volume);
        }

        [Test]
        public void Hit_Others_NoWord_Ring18_VolumeNear()
        {
            var c = Cues(Hit(false), d: 12f);
            Assert.IsFalse(c.HasPop("뿅!") || c.HasPop("팡!") || c.HasPop("빵!"));
            Assert.IsTrue(c.HasPop("+8%"));
            Assert.AreEqual(1.8f, c.Rings[0].R1);
            Assert.AreEqual(7, c.Bursts[0].Count);
            Assert.AreEqual(KnockbackAudio.Near(false, 12f), c.Sounds[0].volume, 1e-5f);
            Assert.Less(c.Sounds[0].volume, 1f);
            Assert.AreEqual(0f, c.Shake);
        }

        [Test]
        public void Hit_Big_AddsBigSoundAndWord()
        {
            var c = Cues(Hit(true, big: true));
            Assert.IsTrue(c.HasSound(KnockbackSfx.HitBig));
            Assert.IsTrue(c.HasPop("크게 날아간다!"));
            Assert.IsFalse(Cues(Hit(true)).HasSound(KnockbackSfx.HitBig));
        }

        [Test]
        public void Hurt_Me_Shake04_Glow()
        {
            var c = Cues(Hit(false, aboutMe: true));
            Assert.AreEqual(0.4f, c.Shake);
            Assert.IsTrue(c.HurtGlow);
            Assert.IsTrue(c.HasSound(KnockbackSfx.Hurt));
            Assert.AreEqual("b", c.FlashId);
            Assert.AreEqual(16, c.Bursts[0].Count);
        }

        [Test]
        public void Blast_Within9m_Shake05_Else012_WordOnlyNear()
        {
            var fx = new KnockbackFx(KnockbackFxKind.Blast, Vector3.zero, "a");
            var near = Cues(fx, d: 8.9f);
            var far = Cues(fx, d: 9.1f);
            Assert.AreEqual(0.5f, near.Shake);
            Assert.AreEqual(0.12f, far.Shake);
            Assert.IsTrue(near.HasPop("대폭발!"));
            Assert.IsFalse(far.HasPop("대폭발!"));
            Assert.AreEqual(1f, far.Sounds[0].volume, "폭발 소리는 거리로 줄지 않는다");
            Assert.AreEqual(60, near.Bursts[0].Count);
            Assert.AreEqual(2, Cues(fx, KnockbackThemeKind.Lava).Bursts.Count, "용암은 갈색 파편 더");
        }

        [Test]
        public void Super_Slam_Within10m_Shake06()
        {
            var fx = new KnockbackFx(KnockbackFxKind.SuperSlam, Vector3.zero, "a", mine: true);
            Assert.AreEqual(0.6f, Cues(fx, d: 9.9f).Shake);
            Assert.AreEqual(0.15f, Cues(fx, d: 10.1f).Shake);
            Assert.IsTrue(Cues(fx).HasPop("뿅!!"));
            Assert.AreEqual(4f, Cues(fx).Rings[1].R1);
        }

        [Test]
        public void CrateLanded_Within8m_Shake02_WordWithin16m()
        {
            var fx = new KnockbackFx(KnockbackFxKind.CrateLanded, Vector3.zero);
            Assert.AreEqual(0.2f, Cues(fx, d: 7.9f).Shake);
            Assert.AreEqual(0f, Cues(fx, d: 8.1f).Shake);
            Assert.IsTrue(Cues(fx, d: 15.9f).HasPop("선물 상자!"));
            Assert.IsFalse(Cues(fx, d: 16.1f).HasPop("선물 상자!"));
            Assert.IsTrue(Cues(fx, KnockbackThemeKind.Lava, 3f).HasPop("보급 상자!"));
            var announce = new KnockbackFx(KnockbackFxKind.CrateAnnounced, Vector3.zero);
            Assert.IsTrue(Cues(announce, d: 15f).HasSound(KnockbackSfx.CrateWhistle));
            Assert.IsFalse(Cues(announce, d: 17f).HasSound(KnockbackSfx.CrateWhistle));
        }

        [Test]
        public void ItemPicked_Mine_WordPerKind()
        {
            string Word(int kind, KnockbackThemeKind t = KnockbackThemeKind.Arcade)
                => Cues(new KnockbackFx(KnockbackFxKind.ItemPicked, Vector3.zero, "me", mine: true, itemKind: kind), t).Pops[0].Text;
            Assert.AreEqual("속도 UP!", Word(1));
            Assert.AreEqual("사거리 UP!", Word(2));
            Assert.AreEqual("탄 +1!", Word(3));
            Assert.AreEqual("산탄 획득!", Word(6));
            Assert.AreEqual("방패 획득!", Word(7));
            Assert.AreEqual("무지개탄 장전!", Word(5));
            Assert.AreEqual("용암탄 장전!", Word(5, KnockbackThemeKind.Lava));
        }

        [Test]
        public void ItemPicked_Others_NoWordNoSound()
        {
            var c = Cues(new KnockbackFx(KnockbackFxKind.ItemPicked, Vector3.zero, "you", itemKind: 1));
            Assert.AreEqual(0, c.Pops.Count);
            Assert.AreEqual(0, c.Sounds.Count);
            Assert.AreEqual(14, c.Bursts[0].Count, "불꽃은 모두");
        }

        [Test]
        public void Plain_HitWordIsPuk_NoHotWord()
        {
            Assert.IsTrue(Cues(Hit(true), KnockbackThemeKind.Plain, pick: 5).HasPop("퍽!"));
            Assert.IsNull(KnockbackJuiceLook.Plain.HotWord);
            var hazard = KnockbackHazardFx.CuesFor(true, Vector3.zero, KnockbackThemeKind.Plain, 0f);
            Assert.AreEqual(0, hazard.Pops.Count);
            Assert.IsTrue(hazard.HasSound(KnockbackSfx.Sizzle));
        }

        [Test]
        public void ShotFired_Mine8_Others4_FlashShooter()
        {
            var mine = Cues(new KnockbackFx(KnockbackFxKind.ShotFired, Vector3.zero, "me", mine: true, direction: Vector2.right));
            var other = Cues(new KnockbackFx(KnockbackFxKind.ShotFired, Vector3.zero, "you", direction: Vector2.right), d: 30f);
            Assert.AreEqual(8, mine.Bursts[0].Count);
            Assert.AreEqual(4, other.Bursts[0].Count);
            Assert.AreEqual("me", mine.FlashId);
            Assert.AreEqual(0.06f, mine.FlashSeconds, 1e-5f);
            Assert.Less(other.Sounds[0].volume, mine.Sounds[0].volume);
        }
    
        [Test]
        public void Juice_ShieldBlocked_Text()
        {
            var mine = Cues(new KnockbackFx(KnockbackFxKind.ShieldBlocked, Vector3.zero, "me", "you", mine: true));
            Assert.IsTrue(mine.HasPop("막음!"), "내 탄이 막혀도 보인다");
            Assert.IsTrue(mine.HasSound(KnockbackSfx.Block));
            var me = Cues(new KnockbackFx(KnockbackFxKind.ShieldBlocked, Vector3.zero, "you", "me", aboutMe: true));
            Assert.IsTrue(me.HasPop("막음!"), "내 방패가 막았다");
            Assert.AreEqual(0f, me.Shake, "막았으면 흔들리지 않는다");
            Assert.IsFalse(me.HurtGlow);
            var others = Cues(new KnockbackFx(KnockbackFxKind.ShieldBlocked, Vector3.zero, "a", "b"));
            Assert.IsFalse(others.HasPop("막음!"), "남끼리는 글자 없이 고리만");
            Assert.AreEqual(1, others.Rings.Count);
        }

        [Test]
        public void Juice_ItemToGauge_Text()
        {
            var mine = Cues(new KnockbackFx(KnockbackFxKind.ItemToGauge, Vector3.zero, "me", mine: true, itemKind: (int)KnockbackItemKind.Speed, amount: 15));
            Assert.IsTrue(mine.HasPop("+15"));
            Assert.IsFalse(mine.HasPop("속도 UP!"), "올라가지 않았으니 UP 글자는 없다");
            var others = Cues(new KnockbackFx(KnockbackFxKind.ItemToGauge, Vector3.zero, "a", itemKind: (int)KnockbackItemKind.Speed, amount: 15));
            Assert.IsFalse(others.HasPop("+15"));
        }

        [Test]
        public void Juice_ItemToGauge_ShowsActualGain()
        {
            Assert.IsTrue(Cues(new KnockbackFx(KnockbackFxKind.ItemToGauge, Vector3.zero, "me", mine: true, amount: 9)).HasPop("+9"),
                "100에서 멈춘 만큼만");
            var full = Cues(new KnockbackFx(KnockbackFxKind.ItemToGauge, Vector3.zero, "me", mine: true, amount: 0));
            Assert.IsTrue(full.HasPop("가득!"), "이미 가득이면 +0 대신");
            Assert.IsFalse(full.HasPop("+0"));
        }

        [Test]
        public void Juice_GaugeAndBlockWords_AboveHeadLabel()
        {
            //  머리 위 위험도 숫자(몸 위 2.7 m)와 겹치지 않게 그 위에 띄운다.
            var gauge = Cues(new KnockbackFx(KnockbackFxKind.ItemToGauge, Vector3.zero, "me", mine: true, amount: 15));
            var block = Cues(new KnockbackFx(KnockbackFxKind.ShieldBlocked, Vector3.zero, "a", "me", aboutMe: true));
            Assert.Greater(gauge.Pops[0].At.y, 3.1f);
            Assert.Greater(block.Pops[0].At.y, 3.1f);
        }
}
}
