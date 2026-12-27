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
            audio.Play(ArcherySfx.Pop, 0.3f);
            audio.Play(ArcherySfx.Plate, 0.3f);
            audio.Play(ArcherySfx.Melon, 0.3f);
            audio.Play(ArcherySfx.Balloon, 0.3f);
            audio.Play(ArcherySfx.Release, 0.3f);
            audio.Play(ArcherySfx.Release, 1f);
            audio.LateTick();

            Assert.AreEqual(ArcheryAudio.MaxPerFrame, played.Count);
            Assert.AreEqual(("ArcherySfx_Release", 1f), played[0]);
            Assert.IsFalse(played.Exists(p => p.clip == "ArcherySfx_Pop"), "분위기 소리가 맞은 소리를 밀어냈다");
        }

        [Test]
        public void 소리를_끄면_안_난다()
        {
            audio.isMuted = () => true;
            audio.Play(ArcherySfx.Release);
            audio.LateTick();
            Assert.IsEmpty(played);
        }

        //  과녁 표에 새 종류가 생기면 여기 소리도 골라야 한다.
        [TestCase("WaterBalloon", ArcherySfx.Balloon)]
        [TestCase("Watermelon", ArcherySfx.Melon)]
        [TestCase("Plate", ArcherySfx.Plate)]
        [TestCase("Rocket", ArcherySfx.Rocket)]
        [TestCase("GoldenBell", ArcherySfx.Bell)]
        [TestCase("Pinata", ArcherySfx.Pinata)]
        [TestCase("AppleManApple", ArcherySfx.Crunch)]
        [TestCase(null, ArcherySfx.Thunk)]
        public void 과녁마다_제_소리(string code, ArcherySfx expected)
        {
            Assert.AreEqual(expected, ArcherySoundRules.HitOf(code, isTrap: false));
            Assert.AreEqual(ArcherySfx.Wrong, ArcherySoundRules.HitOf(code, isTrap: true));
        }

        [Test]
        public void 이어_맞힐수록_음이_올라가고_다섯_번째에서_멈춘다()
        {
            Assert.IsNull(ArcherySoundRules.ComboOf(0));
            Assert.IsNull(ArcherySoundRules.ComboOf(1));
            Assert.AreEqual(ArcherySfx.Combo1, ArcherySoundRules.ComboOf(2));
            Assert.AreEqual(ArcherySfx.Combo4, ArcherySoundRules.ComboOf(5));
            Assert.AreEqual(ArcherySfx.Combo4, ArcherySoundRules.ComboOf(12));
            Assert.AreEqual(ArcherySfx.Suction, ArcherySoundRules.HitOf("AppleManBody", isTrap: true));
        }

        [Test]
        public void 관중은_대박에_환호하고_금지물에_야유한다()
        {
            Assert.IsNull(ArcherySoundRules.CrowdOf(false, false));
            Assert.AreEqual(ArcherySfx.Cheer, ArcherySoundRules.CrowdOf(false, true));
            Assert.AreEqual(ArcherySfx.Boo, ArcherySoundRules.CrowdOf(true, false));
        }
    }
}
