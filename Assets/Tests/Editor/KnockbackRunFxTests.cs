using LOP;
using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>
    /// 빨라지면 다리도 빨라지고, 기본보다 빠를 때만 앞으로 숙이며 먼지·바람을 남긴다(사용자 12-13: "걷기는 그대론데 속도만 빨라져 어색").
    /// 남의 속도 아이템 단계는 클라에 오지 않아서, 그려지는 실제 속도를 기본 걷기 속도로 나눈 비율로 판단한다.
    /// </summary>
    public class KnockbackRunFxTests
    {
        private const float Base = 6f;

        [TestCase(6f, 1f)]          // 기본 속도 — 지금과 같은 빠르기
        [TestCase(7.08f, 1.18f)]    // 속도 3단계(+18%)
        [TestCase(4.2f, 0.7f)]      // 위험 지대(×0.7)
        [TestCase(30f, 1.6f)]       // 위 한계
        [TestCase(0.5f, 0.5f)]      // 아래 한계
        public void 다리_빠르기는_기본_속도에_대한_비율이다(float speed, float expected)
        {
            Assert.AreEqual(expected, KnockbackRunFxView.RunRate(speed, Base), 1e-3f);
        }

        [Test]
        public void 기본_속도를_모르면_다리_빠르기는_그대로다()
        {
            Assert.AreEqual(1f, KnockbackRunFxView.RunRate(9f, 0f));
        }

        [TestCase(1f, 0f)]
        [TestCase(1.02f, 0f)]       // 흔들림 — 연출 없음
        [TestCase(0.7f, 0f)]        // 느려진 건 빠름이 아니다
        [TestCase(1.18f, 1f)]       // 3단계에서 가장 진하다
        [TestCase(1.5f, 1f)]
        public void 빠름_정도는_기본보다_빠른_만큼(float ratio, float expected)
        {
            Assert.AreEqual(expected, KnockbackRunFxView.Fastness(ratio), 1e-3f);
        }

        [Test]
        public void 속도_1단계부터_빠름이_보인다()
        {
            float one = KnockbackRunFxView.Fastness(1.06f);
            Assert.Greater(one, 0f);
            Assert.Less(one, KnockbackRunFxView.Fastness(1.12f), "단계가 오를수록 진하다");
        }

        [Test]
        public void 빠를_때만_앞으로_숙인다()
        {
            Assert.AreEqual(0f, KnockbackRunFxView.LeanDegrees(0f));
            Assert.Greater(KnockbackRunFxView.LeanDegrees(0.3f), 0f);
            Assert.AreEqual(KnockbackRunFxView.MaxLeanDegrees, KnockbackRunFxView.LeanDegrees(1f), 1e-3f);
        }

        [Test]
        public void 속도_비율은_흔들려도_부드럽게_따라간다()
        {
            //  남의 몸은 그려진 이동으로 속도를 재서 프레임마다 흔들린다 — 한 프레임에 목표로 튀지 않는다.
            float r = KnockbackRunFxView.Smooth(1f, 1.5f, 1f / 60f);
            Assert.Greater(r, 1f);
            Assert.Less(r, 1.1f);
            Assert.AreEqual(1.5f, KnockbackRunFxView.Smooth(1f, 1.5f, 5f), 1e-3f, "오래 지나면 목표에 닿는다");
        }
    }
}
