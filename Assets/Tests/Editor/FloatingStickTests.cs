using LOP.UI;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class FloatingStickTests
    {
        private const float Radius = 80f;
        private const float Unlimited = float.PositiveInfinity;

        private static readonly Vector2 Anchor = new Vector2(100f, 100f);

        [Test]
        public void 원_안에서는_중심이_그대로다()
        {
            var origin = Anchor;
            var stick = FloatingStick.Follow(ref origin, Anchor, new Vector2(140f, 100f), Radius, Unlimited);

            Assert.AreEqual(new Vector2(100f, 100f), origin);
            Assert.AreEqual(0.5f, stick.x, 1e-5f);
            Assert.AreEqual(0f, stick.y, 1e-5f);
        }

        [Test]
        public void 원_밖으로_나가면_중심이_손가락을_따라온다()
        {
            var origin = Anchor;
            var stick = FloatingStick.Follow(ref origin, Anchor, new Vector2(240f, 100f), Radius, Unlimited);

            Assert.AreEqual(160f, origin.x, 1e-4f, "손가락에서 반지름만큼 뒤로 끌려온다");
            Assert.AreEqual(1f, stick.x, 1e-5f);
        }

        [Test]
        public void 끌려온_뒤_반대로_꺾으면_바로_반대_입력이다()
        {
            //  폰에서 겪은 유격: 오른쪽으로 크게 밀었다가 조금만 왼쪽으로 돌아와도 왼쪽이어야 한다.
            var origin = Anchor;
            FloatingStick.Follow(ref origin, Anchor, new Vector2(240f, 100f), Radius, Unlimited);

            var stick = FloatingStick.Follow(ref origin, Anchor, new Vector2(150f, 100f), Radius, Unlimited);

            Assert.Less(stick.x, 0f, "중심(160)보다 왼쪽이면 왼쪽 입력");
        }

        [Test]
        public void 중심은_처음_누른_자리에서_한도까지만_끌려간다()
        {
            var origin = Anchor;
            var stick = FloatingStick.Follow(ref origin, Anchor, new Vector2(500f, 100f), Radius, Radius);

            Assert.AreEqual(180f, origin.x, 1e-4f, "처음 자리(100)에서 반경(80)까지만");
            Assert.AreEqual(1f, stick.x, 1e-5f, "한도에 걸려도 끝까지 민 입력");
            Assert.AreEqual(0f, stick.y, 1e-5f);
        }

        [Test]
        public void 한도에_걸린_뒤에도_방향은_손가락_쪽이다()
        {
            var origin = Anchor;
            var finger = new Vector2(500f, 400f);
            var stick = FloatingStick.Follow(ref origin, Anchor, finger, Radius, Radius);

            Vector2 want = (finger - origin).normalized;
            Assert.AreEqual(1f, stick.magnitude, 1e-4f);
            Assert.AreEqual(want.x, stick.x, 1e-4f);
            Assert.AreEqual(want.y, stick.y, 1e-4f);
        }

        [Test]
        public void 고정이면_중심이_움직이지_않는다()
        {
            var origin = Anchor;
            var stick = FloatingStick.Follow(ref origin, Anchor, new Vector2(300f, 100f), Radius, 0f);

            Assert.AreEqual(Anchor, origin);
            Assert.AreEqual(1f, stick.x, 1e-5f);
        }

        [Test]
        public void 엄지를_오래_휘저어도_중심이_한도_밖으로_흘러가지_않는다()
        {
            //  폰에서 겪은 쏠림: 오른쪽 위로 미는 동작을 되풀이하면 중심이 화면 가운데까지 끌려갔다.
            var origin = Anchor;
            for (int i = 0; i < 200; i++)
            {
                var finger = origin + new Vector2(Mathf.Cos(i * 0.3f), Mathf.Sin(i * 0.3f)) * 120f + new Vector2(40f, -40f);
                FloatingStick.Follow(ref origin, Anchor, finger, Radius, Radius);
                Assert.LessOrEqual((origin - Anchor).magnitude, Radius + 1e-3f, $"{i}번째");
            }
        }
    }
}
