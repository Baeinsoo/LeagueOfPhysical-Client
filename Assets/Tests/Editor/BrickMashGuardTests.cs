using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>큰 장독 연타가 다음 문제로 새지 않는지.</summary>
    public class BrickMashGuardTests
    {
        private BrickMashGuard guard;

        [SetUp] public void SetUp() => guard = new BrickMashGuard();

        private bool Blocked(float time, bool big = false) => guard.Press(time, big);

        //  열여섯 번을 0.13초 간격으로 쳐서 깬다. 마지막으로 친 때를 돌려준다.
        private float Mash(float from)
        {
            for (int i = 0; i < 16; i++) Assert.IsFalse(Blocked(from + i * 0.13f, true), "큰 장독은 안 막는다");
            return from + 15 * 0.13f;
        }

        [Test]
        public void 큰_장독을_안_쳤으면_빠르게_눌러도_안_막는다()
        {
            Assert.IsFalse(Blocked(5f));
            Assert.IsFalse(Blocked(5.1f));
        }

        [TestCase(0.08f)]
        [TestCase(0.13f)]
        [TestCase(0.2f)]
        public void 깨진_뒤_이어진_연타는_한도까지_모두_막는다(float gap)
        {
            float end = Mash(5f);
            for (float t = gap; t < BrickMashGuard.MaxSeconds - 0.01f; t += gap) Assert.IsTrue(Blocked(end + t), $"{t:0.00}초 뒤");
        }

        [TestCase(0.25f)]
        [TestCase(0.3f)]
        public void 천천히_연타하던_사람도_그_박자가_이어지면_막는다(float gap)
        {
            for (int i = 0; i < 16; i++) Blocked(5f + i * gap, true);
            float end = 5f + 15 * gap;
            for (float t = gap; t < BrickMashGuard.MaxSeconds - 0.01f; t += gap) Assert.IsTrue(Blocked(end + t), $"{t:0.00}초 뒤");
        }

        [Test]
        public void 천천히_연타했어도_손을_멈췄다_누른_답은_받는다()
        {
            for (int i = 0; i < 16; i++) Blocked(5f + i * 0.3f, true);
            Assert.IsFalse(Blocked(5f + 15 * 0.3f + 0.5f));
        }

        [Test]
        public void 깨진_직후에_느려진_마지막_한두_번도_막는다()
        {
            float end = Mash(5f);
            Assert.IsTrue(Blocked(end + 0.3f), "0.3초 만에는 읽고 누를 수 없다");
        }

        [Test]
        public void 연타를_줄이다_읽고_누른_답은_받는다()
        {
            float end = Mash(5f);
            Assert.IsTrue(Blocked(end + 0.2f));
            Assert.IsTrue(Blocked(end + 0.4f));
            Assert.IsFalse(Blocked(end + 0.65f), "0.25초 쉬었다");
            Assert.IsFalse(Blocked(end + 0.75f), "한 번 풀리면 다음 큰 장독까지 안 막는다");
        }

        [Test]
        public void 한도가_지나도_계속_치면_더는_봐주지_않는다()
        {
            float end = Mash(5f);
            for (int i = 1; i < 12; i++) Blocked(end + i * 0.1f);
            Assert.IsFalse(Blocked(end + 1.25f));
        }
    }
}
