using LOP.UI;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class FloatingStickTests
    {
        private const float Radius = 80f;

        [Test]
        public void 원_안에서는_중심이_그대로다()
        {
            var origin = new Vector2(100f, 100f);
            var stick = FloatingStick.Follow(ref origin, new Vector2(140f, 100f), Radius);

            Assert.AreEqual(new Vector2(100f, 100f), origin);
            Assert.AreEqual(0.5f, stick.x, 1e-5f);
            Assert.AreEqual(0f, stick.y, 1e-5f);
        }

        [Test]
        public void 원_밖으로_나가면_중심이_손가락을_따라온다()
        {
            var origin = new Vector2(100f, 100f);
            var stick = FloatingStick.Follow(ref origin, new Vector2(240f, 100f), Radius);

            Assert.AreEqual(160f, origin.x, 1e-4f, "손가락에서 반지름만큼 뒤로 끌려온다");
            Assert.AreEqual(1f, stick.x, 1e-5f);
        }

        [Test]
        public void 끌려온_뒤_반대로_꺾으면_바로_반대_입력이다()
        {
            //  폰에서 겪은 유격: 오른쪽으로 크게 밀었다가 조금만 왼쪽으로 돌아와도 왼쪽이어야 한다.
            var origin = new Vector2(100f, 100f);
            FloatingStick.Follow(ref origin, new Vector2(240f, 100f), Radius);

            var stick = FloatingStick.Follow(ref origin, new Vector2(150f, 100f), Radius);

            Assert.Less(stick.x, 0f, "중심(160)보다 왼쪽이면 왼쪽 입력");
        }
    }
}
