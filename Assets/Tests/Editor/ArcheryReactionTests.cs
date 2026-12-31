using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ArcheryReactionTests
    {
        private const float None = float.NegativeInfinity;

        [Test]
        public void 명중_10점_뒤_0_9초_안에만_뛴다()
        {
            Assert.Greater(ArcheryReaction.PoseAt(10.1f, 10f).Lift, 0f);
            Assert.AreEqual(ArcheryReactionCue.Cheer, ArcheryReaction.CueAt(10.1f, 10f));
            Assert.AreEqual(0f, ArcheryReaction.PoseAt(10.95f, 10f).Lift);
            Assert.AreEqual(0f, ArcheryReaction.PoseAt(10f, None).Lift);
            Assert.AreEqual(ArcheryReactionCue.None, ArcheryReaction.CueAt(10f, None));
        }

        [Test]
        public void 뛰는_높이는_0_25m를_넘지_않는다()
        {
            for (float t = 0f; t < 0.9f; t += 0.01f)
            {
                Assert.LessOrEqual(ArcheryReaction.PoseAt(t, 0f).Lift, 0.25f + 1e-5f);
                Assert.LessOrEqual(ArcheryReaction.Jumping(t).Lift, 0.25f + 1e-5f);
            }
        }

        [Test]
        public void 화면은_잠깐만_기울고_폭이_남은_시간만큼_줄어든다()
        {
            Assert.AreEqual(0f, ArcheryBullseyeFx.RollDegrees(0.16f, 0.16f, 2.9f));
            Assert.AreEqual(0f, ArcheryBullseyeFx.RollDegrees(-1f, 0.16f, 2.9f));
            float peak = 0f;
            for (float t = 0f; t < 0.16f; t += 0.002f)
            {
                float roll = Mathf.Abs(ArcheryBullseyeFx.RollDegrees(t, 0.16f, 2.9f));
                Assert.LessOrEqual(roll, (0.16f - t) * 2.9f + 1e-5f);
                peak = Mathf.Max(peak, roll);
            }
            Assert.Greater(peak, 0.3f, "안 보일 만큼 약하다");
        }

        [Test]
        public void 번쩍임은_0_1초_동안만()
        {
            Assert.Greater(ArcheryBullseyeFx.FlashAlpha(0f, 0.1f, 0.6f), 0f);
            Assert.AreEqual(0f, ArcheryBullseyeFx.FlashAlpha(0.1f, 0.1f, 0.6f));
            Assert.AreEqual(0f, ArcheryBullseyeFx.FlashAlpha(-0.01f, 0.1f, 0.6f));
        }
    }
}
