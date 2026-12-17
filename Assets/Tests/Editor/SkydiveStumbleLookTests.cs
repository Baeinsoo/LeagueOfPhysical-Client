using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>엉덩방아 몸 모양 — 쿵 납작 → 튀어 오름 → 제자리.</summary>
    public class SkydiveStumbleLookTests
    {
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
        public void 새로_맞은_틱만_글을_띄운다()
        {
            Assert.IsTrue(SkydiveStormView.ShouldPop(lastHitTick: 100, shownHitTick: 40, nowTick: 102), "새로 맞음");
            Assert.IsFalse(SkydiveStormView.ShouldPop(100, 100, 102), "이미 띄운 것");
            Assert.IsFalse(SkydiveStormView.ShouldPop(-1, 100, 102), "맞은 적 없음");
            Assert.IsTrue(SkydiveStormView.ShouldPop(98, 100, 103), "되감기로 맞은 틱이 조금 앞당겨짐 — 다시 띄운다");
            Assert.IsFalse(SkydiveStormView.ShouldPop(40, 100, 103), "되감기로 옛 사건이 되돌아옴 — 지난 글을 또 띄우지 않는다");
        }
    }
}
