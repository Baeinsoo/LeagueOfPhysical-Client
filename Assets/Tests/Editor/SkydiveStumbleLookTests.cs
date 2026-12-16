using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>엉덩방아 몸 모양(쿵 납작 → 튀어 오름 → 제자리)과 떨어지는 동안의 경계 표시 색.</summary>
    public class SkydiveStumbleLookTests
    {
        private static SkydiveConfig Config() => new SkydiveConfig(
            spreadFallSpeed: 60f, diveFallSpeed: 90f, glideFallSpeed: 6f,
            spreadMoveSpeed: 12f, diveMoveSpeed: 9f, glideMoveSpeed: 14f,
            spreadTurnAccel: 22f, diveTurnAccel: 6f, glideTurnAccel: 18f,
            fallApproach: 29f, postureRate: 4f,
            bodyRadius: 0.4f, bodyHeight: 1.8f, groundY: 0f,
            staminaMax: 150f, glideDrain: 20f, groundRecover: 40f,
            groundMoveSpeed: 4f, groundAccel: 100f, jumpPower: 11f, poseClearance: 5f, fallBrake: 150f,
            glideWindLag: 0.2f, spreadWindLag: 2.06f, diveWindLag: 3.1f,
            landingLethalSpeed: 30f, restitution: 0f, downedSeconds: 1f,
            landingStumbleSpeed: 18f, stumbleSeconds: 0.5f);

        [Test]
        public void 시작과_끝은_원래_모양()
        {
            Assert.AreEqual(Vector3.one, SkydiveStumbleLook.Squash(0f));
            Assert.AreEqual(1f, SkydiveStumbleLook.Squash(1f).y, 0.02f);
            Assert.AreEqual(1f, SkydiveStumbleLook.Squash(1f).x, 0.02f);
        }

        [Test]
        public void 쿵_순간_납작하고_옆으로_퍼진다()
        {
            var s = SkydiveStumbleLook.Squash(SkydiveStumbleLook.SquashAt);
            Assert.Less(s.y, 0.6f);
            Assert.Greater(s.x, 1.2f);
            Assert.AreEqual(s.x, s.z, 1e-4f);
        }

        [Test]
        public void 그다음_한_번_길쭉하게_튀어_오른다()
        {
            float tallest = 0f;
            for (float k = SkydiveStumbleLook.SquashAt; k <= 1f; k += 0.01f) tallest = Mathf.Max(tallest, SkydiveStumbleLook.Squash(k).y);
            Assert.Greater(tallest, 1.05f);
            Assert.Less(tallest, 1.2f, "튀어 오름은 과하지 않게");
        }

        [Test]
        public void 경계_표시는_속도_칸을_따른다()
        {
            var c = Config();
            Assert.AreEqual(SkydiveLandingWarning.None, SkydiveStumbleLook.Warning(6f, false, c), "활공");
            Assert.AreEqual(SkydiveLandingWarning.None, SkydiveStumbleLook.Warning(18f, false, c));
            Assert.AreEqual(SkydiveLandingWarning.Stumble, SkydiveStumbleLook.Warning(18.5f, false, c));
            Assert.AreEqual(SkydiveLandingWarning.Stumble, SkydiveStumbleLook.Warning(30f, false, c));
            Assert.AreEqual(SkydiveLandingWarning.Lethal, SkydiveStumbleLook.Warning(30.5f, false, c));
            Assert.AreEqual(SkydiveLandingWarning.Lethal, SkydiveStumbleLook.Warning(60f, false, c));
        }

        [Test]
        public void 땅에_서_있으면_표시가_없다()
        {
            Assert.AreEqual(SkydiveLandingWarning.None, SkydiveStumbleLook.Warning(60f, true, Config()));
        }
    }
}
