using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>장독 와장창 소리 — 클립이 지어지고, 음소거를 따르고, 겹침 상한이 있고, 치우면 정리된다.</summary>
    public class BrickWallAudioTests
    {
        private static BrickWallAudio Make(out List<(AudioClip clip, float vol)> played, ref int frame)
        {
            var list = new List<(AudioClip, float)>();
            var audio = new BrickWallAudio(null);
            audio.play = (c, v, pitch, clack) => list.Add((c, v));
            int f = frame;
            audio.frame = () => f;
            played = list;
            return audio;
        }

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
            audio.Play(BrickWallSfx.Pyong);
            Assert.AreEqual(0, played.Count);
            muted = false;
            audio.Play(BrickWallSfx.Pyong);
            Assert.AreEqual(1, played.Count, "양성 대조");
            audio.Dispose();
        }

        [Test]
        public void 한_프레임에_같은_소리는_한_번_전체는_상한까지()
        {
            int frame = 1;
            var audio = Make(out var played, ref frame);
            audio.Play(BrickWallSfx.Pyong);
            audio.Play(BrickWallSfx.Pyong);
            Assert.AreEqual(1, played.Count, "같은 소리");
            for (var sfx = BrickWallSfx.Mega; sfx <= BrickWallSfx.Heart; sfx++) audio.Play(sfx);
            Assert.AreEqual(BrickWallAudio.MaxPerFrame, played.Count, "상한");
            audio.Dispose();
        }

        [Test]
        public void 프레임이_바뀌면_다시_낼_수_있다()
        {
            var list = new List<(AudioClip, float)>();
            var audio = new BrickWallAudio(null);
            audio.play = (c, v, pitch, clack) => list.Add((c, v));
            int f = 1;
            audio.frame = () => f;
            audio.Play(BrickWallSfx.Pyong);
            f = 2;
            audio.Play(BrickWallSfx.Pyong);
            Assert.AreEqual(2, list.Count);
            audio.Dispose();
        }

        [Test]
        public void 조각_부딪는_소리는_약하면_없고_촘촘하게_겹치지_않는다()
        {
            int frame = 1;
            var audio = Make(out var played, ref frame);
            float now = 10f;
            audio.clock = () => now;
            audio.Clack(true, 0f);
            Assert.AreEqual(0, played.Count, "살짝 구른 것");
            audio.Clack(true, 1f);
            audio.Clack(true, 1f);
            Assert.AreEqual(1, played.Count, "같은 순간 둘째는 안 낸다");
            now += 1f;
            audio.Clack(true, 1f);
            Assert.AreEqual(2, played.Count, "시간이 지나면 다시");
            audio.Dispose();
        }

        [Test]
        public void 치우면_소스와_클립이_정리되고_더_이상_재생하지_않는다()
        {
            var audio = new BrickWallAudio(null);
            var clip = audio.ClipOf(BrickWallSfx.Pyong);
            Assert.IsNotNull(clip);
            audio.Dispose();
            Assert.IsTrue(clip == null, "클립 파괴");
            Assert.IsFalse(audio.HasSource);
            int count = 0;
            audio.play = (c, v, pitch, clack) => count++;
            audio.Play(BrickWallSfx.Pyong);
            Assert.AreEqual(0, count);
            Assert.IsNull(audio.ClipOf(BrickWallSfx.Pyong));
        }
    }
}
