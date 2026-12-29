using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ArcheryComicRulesTests
    {
        [Test]
        public void 사건마다_그림_칸과_자리와_놀람()
        {
            var bull = ArcheryComicFx.For(ArcheryComicEvent.Bull);
            CollectionAssert.AreEqual(new[] { 0, 5 }, bull.Cells);
            Assert.AreEqual(ArcheryComicAnchor.ShooterHead, bull.Anchor);
            Assert.AreEqual(0f, bull.SurpriseSeconds);

            var robin = ArcheryComicFx.For(ArcheryComicEvent.RobinHood);
            CollectionAssert.AreEqual(new[] { 2 }, robin.Cells);
            Assert.AreEqual(0.9f, robin.SurpriseSeconds, 1e-4f);

            var chicken = ArcheryComicFx.For(ArcheryComicEvent.Chicken);
            CollectionAssert.AreEqual(new[] { 2, 3 }, chicken.Cells);
            Assert.AreEqual(0.9f, chicken.SurpriseSeconds, 1e-4f);

            CollectionAssert.AreEqual(new[] { 4, 3 }, ArcheryComicFx.For(ArcheryComicEvent.Miss).Cells);

            var crowd = ArcheryComicFx.For(ArcheryComicEvent.CrowdHit);
            CollectionAssert.AreEqual(new[] { 1 }, crowd.Cells);
            Assert.AreEqual(ArcheryComicAnchor.Point, crowd.Anchor);
        }

        [Test]
        public void 이펙트는_톡_튀어나와_머물다_흐려진다()
        {
            Assert.AreEqual(0f, ArcheryComicFx.ScaleAt(0f), 1e-4f);
            Assert.AreEqual(1.15f, ArcheryComicFx.ScaleAt(0.08f), 1e-3f);
            Assert.AreEqual(1f, ArcheryComicFx.ScaleAt(0.12f), 1e-3f);
            Assert.AreEqual(1f, ArcheryComicFx.AlphaAt(0.5f), 1e-4f);
            Assert.AreEqual(0.5f, ArcheryComicFx.AlphaAt(0.9f - 0.125f), 1e-3f);
            Assert.AreEqual(0f, ArcheryComicFx.AlphaAt(0.9f), 1e-4f);
        }

        [Test]
        public void 컷인은_들어와_머물다_나간다()
        {
            Assert.AreEqual(1f, ArcheryCutInTimeline.SlideX(0f), 1e-4f);
            Assert.AreEqual(0f, ArcheryCutInTimeline.SlideX(0.12f), 1e-4f);
            Assert.AreEqual(0f, ArcheryCutInTimeline.SlideX(0.5f), 1e-4f);
            Assert.AreEqual(-1f, ArcheryCutInTimeline.SlideX(0.95f), 1e-4f);
            Assert.AreEqual(1f, ArcheryCutInTimeline.Freeze(0.5f), 1e-4f);
            Assert.AreEqual(0f, ArcheryCutInTimeline.Freeze(0.95f), 1e-4f);
            Assert.Greater(ArcheryCutInTimeline.Shake(0.15f).magnitude, 0f);
            Assert.AreEqual(Vector2.zero, ArcheryCutInTimeline.Shake(0.4f));
            Assert.IsTrue(ArcheryCutInTimeline.IsActive(0.3f));
            Assert.IsFalse(ArcheryCutInTimeline.IsActive(0.95f));
            Assert.IsFalse(ArcheryCutInTimeline.IsActive(-0.01f));
        }

        [Test]
        public void 우승_컷인에_외침과_거창한_이름이_있다()
        {
            Assert.IsNotEmpty(ArcheryGrandTitles.SurvivorShout);
            Assert.IsNotEmpty(ArcheryGrandTitles.SurvivorName(n => n - 1));
            string glyphs = ArcheryGrandTitles.AllGlyphs();
            Assert.AreEqual(glyphs.Length, glyphs.Distinct().Count());
            StringAssert.Contains("생", glyphs);
        }

        [Test]
        public void 사건_대사는_셋_이상()
        {
            foreach (var line in new[] { ArcheryLine.Bull, ArcheryLine.RobinHood, ArcheryLine.Chicken, ArcheryLine.CrowdHit, ArcheryLine.Comeback, ArcheryLine.NoHit, ArcheryLine.Pop, ArcheryLine.Danger })
            {
                Assert.GreaterOrEqual(ArcheryCommentary.PoolSize(line), 3, line.ToString());
            }
        }
    }
}
