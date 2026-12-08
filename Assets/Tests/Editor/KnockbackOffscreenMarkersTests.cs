using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class KnockbackOffscreenMarkersTests
    {
        private const float Margin = 0.06f;

        [Test]
        public void 화면_안이면_표시하지_않는다()
        {
            Assert.IsFalse(KnockbackOffscreenMarkers.TryEdge(new Vector3(0.7f, 0.3f, 10f), 16f / 9f, Margin, out _, out _));
        }

        [Test]
        public void 오른쪽_밖이면_오른쪽_가장자리에_오른쪽을_가리킨다()
        {
            Assert.IsTrue(KnockbackOffscreenMarkers.TryEdge(new Vector3(1.6f, 0.5f, 10f), 16f / 9f, Margin, out var edge, out var degrees));
            Assert.AreEqual(1f - Margin, edge.x, 1e-4f);
            Assert.AreEqual(0.5f, edge.y, 1e-4f);
            Assert.AreEqual(0f, degrees, 1e-3f, "0도 = 오른쪽");
        }

        [Test]
        public void 위쪽_밖이면_위_가장자리에_위를_가리킨다()
        {
            Assert.IsTrue(KnockbackOffscreenMarkers.TryEdge(new Vector3(0.5f, 2f, 10f), 16f / 9f, Margin, out var edge, out var degrees));
            Assert.AreEqual(1f - Margin, edge.y, 1e-4f);
            Assert.AreEqual(90f, degrees, 1e-3f, "90도 = 위");
        }

        [Test]
        public void 대각선_밖은_가장자리_안에_머물고_화면_비율로_각을_잰다()
        {
            Assert.IsTrue(KnockbackOffscreenMarkers.TryEdge(new Vector3(-1f, -1f, 10f), 2f, Margin, out var edge, out var degrees));
            Assert.That(edge.x, Is.InRange(Margin - 1e-4f, 1f - Margin + 1e-4f));
            Assert.That(edge.y, Is.InRange(Margin - 1e-4f, 1f - Margin + 1e-4f));
            //  가로가 세로의 두 배인 화면에서 뷰포트 (-1.5,-1.5) 방향은 픽셀로 (-3,-1.5) → 약 206.6도.
            Assert.AreEqual(180f + Mathf.Atan2(1.5f, 3f) * Mathf.Rad2Deg, degrees, 1e-2f);
        }

        [Test]
        public void 카메라_뒤에_있으면_반대쪽으로_뒤집어_가리킨다()
        {
            //  뒤에 있는 점의 뷰포트 좌표는 좌우·상하가 뒤집혀 나온다.
            Assert.IsTrue(KnockbackOffscreenMarkers.TryEdge(new Vector3(0.7f, 0.5f, -5f), 16f / 9f, Margin, out var edge, out _));
            Assert.Less(edge.x, 0.5f);
        }

        [Test]
        public void 카메라가_선수_몸을_따라갈_때만_화살표를_낸다()
        {
            //  피니시 줌은 빈 물체를 따라간다 — 그때 나를 '화면 밖 선수'로 잘못 가리키지 않는다.
            var me = new GameObject("me").transform;
            var other = new GameObject("other").transform;
            var dummy = new GameObject("focus").transform;
            try
            {
                var bodies = new[] { me, other };
                Assert.IsTrue(KnockbackOffscreenMarkers.FollowsBody(me, bodies));
                Assert.IsFalse(KnockbackOffscreenMarkers.FollowsBody(dummy, bodies));
                Assert.IsFalse(KnockbackOffscreenMarkers.FollowsBody(null, bodies));
            }
            finally
            {
                Object.DestroyImmediate(me.gameObject);
                Object.DestroyImmediate(other.gameObject);
                Object.DestroyImmediate(dummy.gameObject);
            }
        }
    }
}
