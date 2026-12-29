using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ArcheryShootOffResultTrackerTests
    {
        //  구독은 Initialize 때만 한다 — 시험은 의존 없이 메서드를 직접 부른다.
        private static ArcheryShootOffResultTracker Tracker() => new ArcheryShootOffResultTracker(null, null, null);

        private static ArcheryRoundResultEvent Result(params ArcheryRoundPlacement[] p)
            => new ArcheryRoundResultEvent(2, 1, new List<ArcheryRoundPlacement>(p));

        private static ArcheryRoundPlacement P(string id, bool hit, float d, int rank)
            => new ArcheryRoundPlacement(id, hit, new Vector2(d, 0f), d, rank, 0);

        [Test]
        public void 결과는_순위_순으로_정리된다()
        {
            var t = Tracker();
            t.OnRoundResult(Result(P("c", true, 0.3f, 2), P("a", true, 0.1f, 0), P("b", true, 0.2f, 1)), 5f);
            Assert.AreEqual("a", t.ByRank[0].ShooterId);
            Assert.AreEqual("c", t.ByRank[2].ShooterId);
            Assert.AreEqual(1, t.Version);
        }

        [Test]
        public void 마지막_10점_시각을_사람마다_기억한다()
        {
            var t = Tracker();
            t.OnHit(new ArcheryTargetHitEvent("a", 100L, 10), 3f);
            t.OnHit(new ArcheryTargetHitEvent("b", 101L, 9), 3f);
            Assert.AreEqual(3f, t.BullAtOf("a"));
            Assert.AreEqual(float.NegativeInfinity, t.BullAtOf("b"));
        }

        [Test]
        public void 결과가_없으면_안_보인다()
        {
            Assert.IsFalse(Tracker().IsShowing(0d));
        }
    }
}
