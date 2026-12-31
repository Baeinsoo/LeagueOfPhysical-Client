using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ArcheryStartAimTests
    {
        [Test]
        public void 과녁_쪽_방향은_유니티_요_각도()
        {
            Assert.AreEqual(0f, ArcheryStartAim.YawToward(Vector3.zero, new Vector3(0f, 1f, 20f)), 1e-3f);
            Assert.AreEqual(-4.574f, ArcheryStartAim.YawToward(new Vector3(1.6f, 0f, 0f), new Vector3(0f, 1f, 20f)), 1e-2f);
        }

        [Test]
        public void 라운드를_시작하면_과녁에서_반지름만큼_빗긴_곳을_겨눈다()
        {
            var eye = new Vector3(0f, 1.4f, 0f);
            var center = new Vector3(0f, 2.15f, 20f);
            Vector2 straight = ArcheryStartAim.For(eye, center, 1.55f, Vector2.zero);
            Assert.AreEqual(0f, straight.x, 1e-3f);
            Assert.AreEqual(2.148f, straight.y, 1e-2f);

            Vector2 off = ArcheryStartAim.For(eye, center, 1.55f, new Vector2(2f, -1f));
            Assert.AreEqual(8.86f, off.x, 0.05f);
            Assert.AreEqual(2.148f - 4.43f, off.y, 0.05f);
            Assert.Less(off.x, ScriptableObject.CreateInstance<ArcheryFeelSettings>().wideFov * 0.5f, "과녁이 화면 밖이다");
        }

        [Test]
        public void 새_과녁으로_나눠_돌고_다_더하면_제_각이다()
        {
            var total = new Vector2(12f, -5f);
            Vector2 sum = Vector2.zero;
            float at = 0f;
            while (at < ArcheryStartAim.TurnSeconds)
            {
                Vector2 step = ArcheryStartAim.TurnStep(total, at, at + 1f / 60f);
                Assert.Less(step.magnitude, total.magnitude * 0.1f, "한 프레임에 튀지 않는다");
                sum += step;
                at += 1f / 60f;
            }
            Assert.AreEqual(total.x, sum.x, 1e-3f);
            Assert.AreEqual(total.y, sum.y, 1e-3f);
        }
    }
}
