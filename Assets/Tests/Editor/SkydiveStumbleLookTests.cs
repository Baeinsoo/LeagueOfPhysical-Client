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
        public void 늦게_본_엉덩방아는_쿵부터_빨리_감는다()
        {
            //  남의 엉덩방아는 서버 확정 뒤에 처음 보인다(스펙 §8.8) — 0.5초 중 0.2초가 지나 납작한 순간을 이미 지났다.
            float from = SkydiveStumbleLook.CatchUpFrom(0.4f);
            Assert.AreEqual(0.4f, from, 1e-6f);
            Assert.AreEqual(0f, SkydiveStumbleLook.Shown(0.4f, from), 1e-6f, "처음 본 순간은 쿵 직전부터");
            float atSquash = from + SkydiveStumbleLook.SquashAt / 2f;
            Assert.AreEqual(SkydiveStumbleLook.SquashAt, SkydiveStumbleLook.Shown(atSquash, from), 1e-5f, "납작한 순간을 건너뛰지 않는다");
            Assert.AreEqual(0.9f, SkydiveStumbleLook.Shown(0.9f, from), 1e-6f, "따라잡으면 실제 진행 그대로");
        }

        [Test]
        public void 제때_본_엉덩방아와_너무_늦게_본_것은_따라잡지_않는다()
        {
            Assert.AreEqual(0f, SkydiveStumbleLook.CatchUpFrom(0f), "내 몸은 맞은 틱에 본다");
            Assert.AreEqual(0f, SkydiveStumbleLook.CatchUpFrom(0.8f), "끝나 가는 것(재접속 등)은 그 자리부터");
            Assert.AreEqual(0.55f, SkydiveStumbleLook.Shown(0.55f, 0f), 1e-6f);
        }

        [Test]
        public void 납작한_도중에_서버가_맞은_틱을_한두_틱_옮겨도_다시_쿵하지_않는다()
        {
            //  리뷰 I-1: 되감기가 LastHitTick을 바꿀 때마다 따라잡기를 새로 잡으면, 튀어 오른 몸이 다시 납작해졌다.
            Assert.AreEqual(0f, SkydiveStumbleLook.NextFrom(alreadySquashing: true, currentFrom: 0f, firstSeen: 0.3f),
                            "이미 보이던 엉덩방아는 따라잡기를 새로 잡지 않는다");
            Assert.AreEqual(0.2f, SkydiveStumbleLook.NextFrom(alreadySquashing: true, currentFrom: 0.2f, firstSeen: 0.5f), 1e-6f);
            Assert.AreEqual(0.4f, SkydiveStumbleLook.NextFrom(alreadySquashing: false, currentFrom: 0f, firstSeen: 0.4f), 1e-6f,
                            "양성 대조 — 처음 보는 엉덩방아는 따라잡는다");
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
