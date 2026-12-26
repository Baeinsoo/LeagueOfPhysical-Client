using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>눈 깜박임 — 몇 초에 한 번 잠깐 감는다. 여럿이 한꺼번에 감지 않는다.</summary>
    public class ChibiBlinkTests
    {
        private const float Step = 1f / 120f;

        private static (int blinks, float closed, float longestOpen) Watch(int seed, float seconds)
        {
            int blinks = 0;
            float closed = 0f, open = 0f, longest = 0f;
            bool was = false;
            for (float t = 0f; t < seconds; t += Step)
            {
                bool now = ChibiBlink.EyesClosed(t, seed);
                if (now) { closed += Step; open = 0f; if (!was) blinks++; }
                else { open += Step; longest = UnityEngine.Mathf.Max(longest, open); }
                was = now;
            }
            return (blinks, closed, longest);
        }

        [TestCase(1)]
        [TestCase(7)]
        [TestCase(12345)]
        [TestCase(-3)]
        public void 일분에_열두_번에서_스물다섯_번_깜박이고_한_번은_짧다(int seed)
        {
            var (blinks, closed, longest) = Watch(seed, 60f);
            Assert.That(blinks, Is.InRange(12, 25));
            Assert.That(closed / blinks, Is.InRange(0.08f, 0.16f), "한 번 감는 시간");
            Assert.Less(longest, 6f, "가장 오래 뜨고 있는 시간");
        }

        [Test]
        public void 사람마다_다른_때에_감는다()
        {
            int together = 0, closedA = 0;
            for (float t = 0f; t < 60f; t += Step)
            {
                if (!ChibiBlink.EyesClosed(t, 1)) continue;
                closedA++;
                if (ChibiBlink.EyesClosed(t, 2)) together++;
            }
            Assert.Greater(closedA, 0);
            Assert.Less(together, closedA / 2);
        }

        [TestCase(ChibiExpression.Normal, true)]
        [TestCase(ChibiExpression.Grin, true)]
        [TestCase(ChibiExpression.Surprise, false)]
        [TestCase(ChibiExpression.Dizzy, false)]
        [TestCase(ChibiExpression.Joy, false)]
        public void 평소_얼굴과_웃는_얼굴에서만_깜박인다(ChibiExpression e, bool want) => Assert.AreEqual(want, ChibiBlink.CanBlink(e));
    }
}
