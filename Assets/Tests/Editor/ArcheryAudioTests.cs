using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ArcheryAudioTests
    {
        private ArcheryAudio audio;
        private List<(string clip, float volume)> played;

        [SetUp]
        public void SetUp()
        {
            played = new List<(string, float)>();
            audio = new ArcheryAudio { playOneShot = (c, v) => played.Add((c.name, v)), isMuted = () => false };
        }

        [TearDown]
        public void TearDown() => audio.Dispose();

        [Test]
        public void 모든_소리가_들리고_찢어지지_않는다()
        {
            foreach (ArcherySfx sfx in Enum.GetValues(typeof(ArcherySfx)))
            {
                var clip = audio.ClipOf(sfx);
                var data = new float[clip.samples];
                clip.GetData(data, 0);
                float peak = 0f;
                foreach (float x in data)
                {
                    Assert.IsFalse(float.IsNaN(x), sfx.ToString());
                    peak = Mathf.Max(peak, Mathf.Abs(x));
                }
                Assert.Greater(peak, 0.01f, $"{sfx}가 안 들린다");
                Assert.LessOrEqual(peak, 1f, $"{sfx}가 찢어진다");
            }
        }

        [Test]
        public void 한_프레임에_큰_소리부터_네_개까지_같은_소리는_한_번만()
        {
            audio.Play(ArcherySfx.Draw, 0.3f);
            audio.Play(ArcherySfx.Wrong, 0.3f);
            audio.Play(ArcherySfx.Thunk, 0.3f);
            audio.Play(ArcherySfx.Heartbeat, 0.3f);
            audio.Play(ArcherySfx.Release, 0.3f);
            audio.Play(ArcherySfx.Release, 1f);
            audio.LateTick();

            Assert.AreEqual(ArcheryAudio.MaxPerFrame, played.Count);
            Assert.AreEqual(("ArcherySfx_Release", 1f), played[0]);
            Assert.IsFalse(played.Exists(p => p.clip == "ArcherySfx_Draw"), "분위기 소리가 맞은 소리를 밀어냈다");
        }

        [Test]
        public void 소리를_끄면_안_난다()
        {
            audio.isMuted = () => true;
            audio.Play(ArcherySfx.Release);
            audio.LateTick();
            Assert.IsEmpty(played);
        }
    }
}
