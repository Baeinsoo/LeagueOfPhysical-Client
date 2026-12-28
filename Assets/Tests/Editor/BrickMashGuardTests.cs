using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>큰 장독 연타가 다음 문제로 새지 않는지.</summary>
    public class BrickMashGuardTests
    {
        private BrickMashGuard guard;

        [SetUp] public void SetUp() => guard = new BrickMashGuard();

        private bool Blocked(float time, bool big = false)
        {
            guard.Press(time, big);
            return guard.Blocks;
        }

        [Test]
        public void 큰_장독을_안_쳤으면_빠르게_눌러도_안_막는다()
        {
            Assert.IsFalse(Blocked(0f));
            Assert.IsFalse(Blocked(0.1f));
        }

        [Test]
        public void 큰_장독은_연타해도_안_막는다()
        {
            for (int i = 0; i < 16; i++) Assert.IsFalse(Blocked(i * 0.1f, true));
        }

        [TestCase(0.08f)]
        [TestCase(0.15f)]
        [TestCase(0.25f)]
        public void 깨진_뒤_이어진_연타는_한도까지_모두_막는다(float gap)
        {
            Blocked(5f, true);
            for (float t = gap; t < BrickMashGuard.MaxSeconds - 0.01f; t += gap) Assert.IsTrue(Blocked(5f + t), $"{t:0.00}초 뒤");
        }

        [Test]
        public void 연타가_이어지다_손이_멈추면_그다음은_답이다()
        {
            Blocked(5f, true);
            Assert.IsTrue(Blocked(5.15f));
            Assert.IsTrue(Blocked(5.3f));
            Assert.IsFalse(Blocked(5.65f), "0.35초 쉬었다");
            Assert.IsFalse(Blocked(5.75f), "한 번 풀리면 다음 큰 장독까지 안 막는다");
        }

        [Test]
        public void 연타하던_손을_바로_멈췄으면_첫_답부터_받는다()
        {
            Blocked(5f, true);
            Assert.IsFalse(Blocked(5.5f));
        }

        [Test]
        public void 한도가_지나도_계속_치면_더는_봐주지_않는다()
        {
            Blocked(5f, true);
            for (int i = 1; i < 12; i++) Blocked(5f + i * 0.1f);
            Assert.IsFalse(Blocked(6.25f));
        }
    }
}
