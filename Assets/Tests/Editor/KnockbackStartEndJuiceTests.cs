using LOP.UI;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>시작·원 공개·장외·끝 연출(spec §5): 문구·반응·시작 카메라.</summary>
    public class KnockbackStartEndJuiceTests
    {
        private static KoAnnouncement Ko(bool killerMe, bool victimMe, bool self = false, bool chain = false, int streak = 1)
            => new KoAnnouncement(self ? null : "A", null, "B", null, chain, streak, killerMe, victimMe);

        [Test]
        public void ZoneReveal_ShowsBanner()
        {
            Assert.AreEqual("다음 원 공개 — 6초 뒤 바깥 불이 꺼진다", KnockbackHudViewModel.RevealBanner(KnockbackThemeKind.Arcade, false));
            Assert.AreEqual("마지막 원 — 전부 용암이 된다", KnockbackHudViewModel.RevealBanner(KnockbackThemeKind.Lava, true));
            Assert.AreEqual(3f, KnockbackHudViewModel.RevealSeconds);
        }

        [Test]
        public void Ko_Mine_BigTextAndPunch()
        {
            var mine = KnockbackKoJuice.ReactTo(Ko(true, false, chain: true));
            Assert.AreEqual("연쇄 장외!", mine.BigWord);
            Assert.IsTrue(mine.Punch);
            Assert.AreEqual(KnockbackSfx.KoMine, mine.Sound);

            var other = KnockbackKoJuice.ReactTo(Ko(false, false));
            Assert.IsNull(other.BigWord);
            Assert.IsFalse(other.Punch);
            Assert.AreEqual(KnockbackSfx.Ko, other.Sound);

            var fell = KnockbackKoJuice.ReactTo(Ko(false, true));
            Assert.AreEqual(KnockbackSfx.KoMine, fell.Sound, "내가 떨어져도 화음");
            Assert.IsNull(fell.BigWord);
        }

        [Test]
        public void KoLine_MineIsGold_SelfUsesThemePlace()
        {
            StringAssert.StartsWith("<mark=", KnockbackHudViewModel.KoLine(Ko(true, false)));
            Assert.AreEqual("A > B 장외!", KnockbackHudViewModel.KoLine(Ko(false, false)));
            Assert.AreEqual("B 선수, 스스로 무대 밖으로", KnockbackHudViewModel.KoLine(Ko(false, false, self: true), KnockbackThemeKind.Arcade));
        }

        [Test]
        public void IntroCamera_BeforeStart_Far()
        {
            Assert.AreEqual(1f, KnockbackIntroCamera.TargetBlend(3.0));
            Assert.AreEqual(0f, KnockbackIntroCamera.TargetBlend(2.0));
            Assert.AreEqual(KnockbackIntroCamera.FarDistance, KnockbackIntroCamera.DistanceFor(1f, 16f).Value, 1e-4f);
            Assert.AreEqual(KnockbackIntroCamera.FarDistance, KnockbackIntroCamera.DistanceFor(1f, 22f).Value, 1e-4f, "평소 줌이 바뀌어도 멀리 본 거리는 같다");
            Assert.Greater(KnockbackIntroCamera.FarDistance, 43f);
            float b = KnockbackIntroCamera.Step(1f, 0f, 0.1f, false);
            Assert.AreEqual(0.84f, b, 1e-4f, "카운트다운 중엔 초당 1.6 비율");
        }

        [Test]
        public void IntroCamera_AfterStart_Null()
        {
            float b = 0.5f;
            for (int i = 0; i < 60; i++) b = KnockbackIntroCamera.Step(b, 0f, 1f / 60f, true);
            Assert.IsNull(KnockbackIntroCamera.DistanceFor(b, 20f), "출발 1초 안에 카메라를 돌려준다");
        }

        [Test]
        public void MatchEnd_TimesOut_AtServerRule()
        {
            Assert.IsFalse(KnockbackMatchEnd.TimedOut(1100, 100, 1000), "서버도 > 로 잰다");
            Assert.IsTrue(KnockbackMatchEnd.TimedOut(1101, 100, 1000));
            Assert.IsFalse(KnockbackMatchEnd.TimedOut(99999, 100, 0), "시간 상한 없음");
            Assert.IsFalse(KnockbackMatchEnd.TimedOut(99999, long.MaxValue, 1000), "출발 전");
        }

        [Test]
        public void MatchEnd_FiresOnce()
        {
            var end = new KnockbackMatchEnd();
            int count = 0;
            end.Ended += () => count++;
            end.Signal();
            end.Signal();
            Assert.AreEqual(1, count, "마지막 장외 뒤 유예 중 또 떨어져도 징·팡파르는 한 번");
            Assert.IsTrue(end.HasEnded);
        }

        [Test]
        public void Spectate_SelfKo_DoesNotBlameAnyone()
        {
            StringAssert.Contains("떨어뜨린 선수", KnockbackHudViewModel.SpectateTextFor(knockedByOther: true));
            StringAssert.DoesNotContain("떨어뜨린", KnockbackHudViewModel.SpectateTextFor(knockedByOther: false));
        }

        [Test]
        public void Listener_Spectating_UsesCameraTarget()
        {
            var at = new Vector3(3f, 0f, 4f);
            Assert.AreEqual(5f, KnockbackJuice.ListenerDistance(at, Vector3.zero, null), 1e-5f);
            Assert.AreEqual(5f, KnockbackJuice.ListenerDistance(at, null, Vector3.zero), 1e-5f, "몸이 없으면 카메라가 보는 곳에서 잰다");
            Assert.Greater(KnockbackJuice.ListenerDistance(at, null, null), 100f);
        }

        [Test]
        public void StartLook_DrumGongDuel()
        {
            var played = new System.Collections.Generic.List<KnockbackSfx>();
            var look = new KnockbackRaceStartLook(new SoundSpy(played));
            look.Beat();
            look.Go();
            CollectionAssert.AreEqual(new[] { KnockbackSfx.Drum, KnockbackSfx.Gong }, played);
            Assert.AreEqual("결투 시작!", look.GoText);
            Assert.IsTrue(look.Animated, "박자 소리는 움직이는 모양일 때만 난다");
        }

        private sealed class SoundSpy : IKnockbackSound
        {
            private readonly System.Collections.Generic.List<KnockbackSfx> played;
            public SoundSpy(System.Collections.Generic.List<KnockbackSfx> played) => this.played = played;
            public void Play(KnockbackSfx sfx, float volume = 1f) => played.Add(sfx);
        }
    }
}
