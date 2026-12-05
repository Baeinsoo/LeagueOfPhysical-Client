using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>벽 허물기 소리 — 클립이 지어지고, 음소거를 따르고, 콤보 화음이 오르고, 겹침 상한이 있고, 치우면 정리된다.</summary>
    public class BrickWallAudioTests
    {
        private static BrickWallAudio Make(out List<(AudioClip clip, float vol)> played, ref int frame)
        {
            var list = new List<(AudioClip, float)>();
            var audio = new BrickWallAudio(null);
            audio.playOneShot = (c, v) => list.Add((c, v));
            int f = frame;
            audio.frame = () => f;
            played = list;
            return audio;
        }

        private static BrickWallFxEvent Ev(BrickWallFxKind kind, bool mine, bool junk = false)
            => new BrickWallFxEvent { Kind = kind, Mine = mine, Junk = junk, EntityId = "x" };

        [Test]
        public void 모든_소리_클립이_길이가_있고_무음이_아니다()
        {
            var audio = new BrickWallAudio(null);
            foreach (BrickWallSfx sfx in Enum.GetValues(typeof(BrickWallSfx)))
            {
                var clip = audio.ClipOf(sfx);
                Assert.IsNotNull(clip, sfx.ToString());
                Assert.Greater(clip.samples, 0, sfx + " 길이");
                var data = new float[clip.samples];
                clip.GetData(data, 0);
                float peak = 0f;
                foreach (var v in data) peak = Mathf.Max(peak, Mathf.Abs(v));
                Assert.Greater(peak, 0.001f, sfx + " 무음");
            }
            audio.Dispose();
        }

        [Test]
        public void 음소거면_재생하지_않고_풀리면_재생한다()
        {
            int frame = 1;
            var audio = Make(out var played, ref frame);
            bool muted = true;
            audio.isMuted = () => muted;
            audio.OnFx(Ev(BrickWallFxKind.Hit, true));
            Assert.AreEqual(0, played.Count);
            muted = false;
            audio.OnFx(Ev(BrickWallFxKind.Hit, true));
            Assert.AreEqual(1, played.Count, "양성 대조");
            audio.Dispose();
        }

        [Test]
        public void 콤보_화음_높이가_단계마다_오른다()
        {
            float prev = 0f;
            for (int tier = 0; tier <= 6; tier++)
            {
                var parts = BrickWallAudio.Recipe(BrickWallSfx.Combo0 + tier);
                float root = parts[0].Freq;
                Assert.Greater(root, prev, "단계 " + tier);
                prev = root;
            }
            Assert.AreEqual(0, BrickWallAudio.TierIndex(3));
            Assert.AreEqual(5, BrickWallAudio.TierIndex(30));
            Assert.AreEqual(6, BrickWallAudio.TierIndex(40));
            Assert.AreEqual(-1, BrickWallAudio.TierIndex(4));
        }

        [Test]
        public void 콤보_단계가_아닌_숫자에선_소리가_없다()
        {
            int frame = 1;
            var audio = Make(out var played, ref frame);
            audio.PlayComboTier(4);
            Assert.AreEqual(0, played.Count);
            audio.PlayComboTier(5);
            Assert.AreEqual(1, played.Count);
            Assert.AreSame(audio.ClipOf(BrickWallSfx.Combo1), played[0].clip);
            audio.Dispose();
        }

        [Test]
        public void 한_프레임에_같은_소리는_한_번_전체는_상한까지()
        {
            int frame = 1;
            var audio = Make(out var played, ref frame);
            audio.Play(BrickWallSfx.Hit);
            audio.Play(BrickWallSfx.Hit);
            Assert.AreEqual(1, played.Count, "같은 소리");
            audio.Play(BrickWallSfx.Crack);
            audio.Play(BrickWallSfx.Junk);
            audio.Play(BrickWallSfx.Clang);
            Assert.AreEqual(BrickWallAudio.MaxPerFrame, played.Count, "상한");
            audio.Dispose();
        }

        [Test]
        public void 프레임이_바뀌면_다시_낼_수_있다()
        {
            var list = new List<(AudioClip, float)>();
            var audio = new BrickWallAudio(null);
            audio.playOneShot = (c, v) => list.Add((c, v));
            int f = 1;
            audio.frame = () => f;
            audio.Play(BrickWallSfx.Hit);
            f = 2;
            audio.Play(BrickWallSfx.Hit);
            Assert.AreEqual(2, list.Count);
            audio.Dispose();
        }

        [Test]
        public void 남의_일은_일부만_작게_낸다()
        {
            int frame = 1;
            var audio = Make(out var played, ref frame);
            audio.OnFx(Ev(BrickWallFxKind.Hit, false));
            audio.OnFx(Ev(BrickWallFxKind.Break, false));
            audio.OnFx(Ev(BrickWallFxKind.Finish, false));
            Assert.AreEqual(0, played.Count, "남의 맞힘·깨짐·완주는 조용히");
            audio.OnFx(Ev(BrickWallFxKind.Miss, false));
            Assert.AreEqual(1, played.Count);
            Assert.AreEqual(BrickWallAudio.FarVolume, played[0].vol, 1e-4f);
            Assert.AreSame(audio.ClipOf(BrickWallSfx.ClangFar), played[0].clip);
            audio.OnFx(Ev(BrickWallFxKind.TowerLand, false));
            Assert.AreEqual(2, played.Count);
            Assert.AreSame(audio.ClipOf(BrickWallSfx.ThudFar), played[1].clip, "남의 탑 쿵은 작은 소리");
            audio.Dispose();
        }

        [Test]
        public void 내_일은_종류마다_알맞은_소리()
        {
            int frame = 1;
            var audio = Make(out var played, ref frame);
            audio.OnFx(Ev(BrickWallFxKind.Hit, true, junk: true));
            Assert.AreSame(audio.ClipOf(BrickWallSfx.Junk), played[0].clip);
            audio.OnFx(Ev(BrickWallFxKind.Stun, true));
            Assert.AreSame(audio.ClipOf(BrickWallSfx.Boing), played[1].clip);
            audio.OnFx(Ev(BrickWallFxKind.TowerLand, true));
            Assert.AreSame(audio.ClipOf(BrickWallSfx.Thud), played[2].clip, "입장 때 내 탑 쿵");
            audio.Dispose();
        }

        [Test]
        public void 치우면_소스와_클립이_정리되고_더_이상_재생하지_않는다()
        {
            var audio = new BrickWallAudio(null);
            var clip = audio.ClipOf(BrickWallSfx.Hit);
            Assert.IsNotNull(clip);
            audio.Dispose();
            Assert.IsTrue(clip == null, "클립 파괴");
            Assert.IsFalse(audio.HasSource);
            int count = 0;
            audio.playOneShot = (c, v) => count++;
            audio.Play(BrickWallSfx.Hit);
            Assert.AreEqual(0, count);
            Assert.IsNull(audio.ClipOf(BrickWallSfx.Hit));
        }
    }
}
