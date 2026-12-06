using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Wave = LOP.FlappySynth.Wave;
using Filter = LOP.FlappySynth.Filter;

namespace LOP.Tests
{
    /// <summary>넉백 효과음(spec §5): 시안 조리법 그대로, 테마별 세트, 거리 크기, 한 프레임 4개·같은 소리 한 번.</summary>
    public class KnockbackAudioTests
    {
        private KnockbackAudio audio;
        private readonly List<(AudioClip clip, float volume)> played = new List<(AudioClip, float)>();
        private int frame;

        [SetUp]
        public void SetUp()
        {
            played.Clear();
            frame = 0;
            audio = new KnockbackAudio(KnockbackTheme.Arcade());
            audio.playOneShot = (c, v) => played.Add((c, v));
            audio.frame = () => frame;
            audio.isMuted = () => false;
        }

        [TearDown]
        public void TearDown() => audio.Dispose();

        [Test]
        public void Recipe_ArcadeShot_MatchesMockup()
        {
            var parts = KnockbackAudio.Recipe(KnockbackSfx.Shot, KnockbackThemeKind.Arcade);
            Assert.AreEqual(2, parts.Length);
            Assert.AreEqual(Wave.Square, parts[0].Wave);
            Assert.AreEqual(520f, parts[0].Freq);
            Assert.AreEqual(0.08f, parts[0].Duration, 1e-6f);
            Assert.AreEqual(3f, parts[0].Slide, 1e-4f);
            Assert.AreEqual(0.03f, parts[1].When, 1e-6f);
        }

        [Test]
        public void Recipe_LavaHit_MatchesMockup()
        {
            var parts = KnockbackAudio.Recipe(KnockbackSfx.Hit, KnockbackThemeKind.Lava);
            Assert.AreEqual(Wave.Sine, parts[0].Wave);
            Assert.AreEqual(140f, parts[0].Freq);
            Assert.AreEqual(55f / 140f, parts[0].Slide, 1e-4f);
            Assert.IsTrue(parts[1].IsNoise);
            Assert.AreEqual(Filter.LowPass, parts[1].Filter);
            Assert.AreEqual(2400f, parts[1].Freq);
        }

        [Test]
        public void Recipe_PlainUsesLavaSet_ArcadeDiffers()
        {
            Assert.AreEqual(KnockbackAudio.Recipe(KnockbackSfx.Shot, KnockbackThemeKind.Lava)[0].Freq,
                            KnockbackAudio.Recipe(KnockbackSfx.Shot, KnockbackThemeKind.Plain)[0].Freq);
            Assert.AreNotEqual(KnockbackAudio.Recipe(KnockbackSfx.Shot, KnockbackThemeKind.Lava)[0].Freq,
                               KnockbackAudio.Recipe(KnockbackSfx.Shot, KnockbackThemeKind.Arcade)[0].Freq);
        }

        [Test]
        public void Recipe_EveryValue_NonEmpty_AllThemes([Values] KnockbackThemeKind theme)
        {
            foreach (KnockbackSfx sfx in Enum.GetValues(typeof(KnockbackSfx)))
            {
                var data = FlappySynth.Render(KnockbackAudio.Recipe(sfx, theme), 1);
                Assert.Greater(data.Length, 100, sfx.ToString());
                float peak = 0f;
                foreach (var x in data) peak = Mathf.Max(peak, Mathf.Abs(x));
                Assert.Greater(peak, 0.001f, sfx.ToString());
                Assert.LessOrEqual(peak, 1f, sfx.ToString());
            }
        }

        [Test]
        public void Near_Me_IsOne() => Assert.AreEqual(1f, KnockbackAudio.Near(true, 50f));

        [Test]
        public void Near_Others_ScaleAndFloor()
        {
            Assert.AreEqual(0.6f, KnockbackAudio.Near(false, 0f), 1e-6f);
            Assert.AreEqual(0.3f, KnockbackAudio.Near(false, 12f), 1e-6f);
            Assert.AreEqual(0.072f, KnockbackAudio.Near(false, 100f), 1e-6f);
        }

        [Test]
        public void Play_CapsPerFrame()
        {
            audio.Play(KnockbackSfx.Hit);
            audio.Play(KnockbackSfx.Hit);
            audio.LateTick();
            Assert.AreEqual(1, played.Count, "같은 프레임 같은 소리는 한 번");
            audio.Play(KnockbackSfx.Shot);
            audio.Play(KnockbackSfx.Bump);
            audio.Play(KnockbackSfx.Ko);
            audio.Play(KnockbackSfx.Blast);
            audio.Play(KnockbackSfx.Pick);
            audio.LateTick();
            Assert.AreEqual(5, played.Count, "한 프레임 4개까지");
            frame++;
            audio.Play(KnockbackSfx.Hit, 0.3f);
            audio.LateTick();
            Assert.AreEqual(6, played.Count);
            Assert.AreEqual(0.3f, played[5].volume, 1e-6f);
        }

        [Test]
        public void Play_MineWinsOverFaintOthers()
        {
            //  먼 남의 쏨이 먼저 와도 내 쏨(크기 1)이 묻히지 않는다.
            audio.Play(KnockbackSfx.Shot, 0.07f);
            audio.Play(KnockbackSfx.Shot, 1f);
            audio.Play(KnockbackSfx.Bump, 0.1f);
            audio.Play(KnockbackSfx.Ko, 0.1f);
            audio.Play(KnockbackSfx.Blast, 0.1f);
            audio.Play(KnockbackSfx.Hurt, 1f);
            audio.LateTick();
            Assert.AreEqual(4, played.Count);
            Assert.AreEqual(1f, played[0].volume, 1e-6f);
            Assert.AreEqual(1f, played[1].volume, 1e-6f, "4칸 다툼에서 내 소리가 이긴다");
        }

        [Test]
        public void Play_Muted_Silent()
        {
            audio.isMuted = () => true;
            audio.Play(KnockbackSfx.Hit);
            audio.LateTick();
            Assert.AreEqual(0, played.Count);
        }
    }
}
