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
        public void 흔들림은_0_3초_뒤_0이고_6cm를_넘지_않는다()
        {
            Assert.AreEqual(Vector3.zero, ArcheryBullseyeFx.ShakeOffset(0.3f, 0.3f, 0.06f));
            Assert.AreEqual(Vector3.zero, ArcheryBullseyeFx.ShakeOffset(-1f, 0.3f, 0.06f));
            for (float t = 0f; t < 0.3f; t += 0.005f)
            {
                var o = ArcheryBullseyeFx.ShakeOffset(t, 0.3f, 0.06f);
                Assert.LessOrEqual(Mathf.Abs(o.x), 0.06f + 1e-5f);
                Assert.LessOrEqual(Mathf.Abs(o.y), 0.06f + 1e-5f);
                Assert.AreEqual(0f, o.z);
            }
            Assert.Greater(ArcheryBullseyeFx.ShakeOffset(0.02f, 0.3f, 0.06f).magnitude, 0f);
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
