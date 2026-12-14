using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>
    /// 기본 탄 그림 — 빨간 장갑의 주먹이 판정 원보다 조금 크고, 꼬리는 흰 속도선 세 줄(가운데 길고 양옆 짧게) + 옅은 빛 띠.
    /// </summary>
    public class KnockbackShotTrailTests
    {
        const float D = 0.56f;
        static readonly Vector2 Head = new Vector2(10f, 2f);
        static readonly Vector2 Tail = new Vector2(4f, 2f);   // 머리 뒤 6 m, 날아가는 방향 +x

        [Test]
        public void 장갑_주먹은_판정_원보다_조금_크다()
        {
            const float shotRadius = 0.28f;
            float fist = KnockbackShotView.GloveFistRadius(shotRadius);
            Assert.Greater(fist, shotRadius, "주먹이 판정보다 작으면 '피했는데 맞았다'가 된다");
            Assert.LessOrEqual(fist - shotRadius, 0.015f, "1.5 cm보다 크면 쏜 사람이 '맞혔는데 빗나갔다'를 겪는다");
        }

        [Test]
        public void 빛_띠는_머리에서_꼬리까지()
        {
            var s = KnockbackShotTrail.Shape(Head, Tail, D);
            Assert.IsTrue(s.HasGlow);
            Assert.AreEqual(Head, s.GlowHead);
            Assert.AreEqual(Tail, s.GlowTail);
        }

        [Test]
        public void 가운데_선은_장갑_뒤에서_시작해_꼬리까지()
        {
            var s = KnockbackShotTrail.Shape(Head, Tail, D);
            Assert.IsTrue(s.HasCenter);
            Assert.AreEqual(Head.x - D * 0.4f, s.Center.a.x, 1e-4f, "장갑에 가려지지 않게 주먹 뒤에서 시작");
            Assert.AreEqual(Tail.x, s.Center.b.x, 1e-4f);
            Assert.AreEqual(Head.y, s.Center.a.y, 1e-4f);
        }

        [Test]
        public void 양옆_선은_더_뒤에서_시작해_짧고_좌우로_같은_거리()
        {
            var s = KnockbackShotTrail.Shape(Head, Tail, D);
            Assert.IsTrue(s.HasSides);
            Assert.AreEqual(Head.y + D * 0.38f, s.Left.a.y, 1e-4f);
            Assert.AreEqual(Head.y - D * 0.38f, s.Right.a.y, 1e-4f);
            Assert.AreEqual(s.Left.a.x, s.Right.a.x, 1e-4f);
            Assert.Less(s.Left.a.x, s.Center.a.x, "옆 선은 가운데보다 뒤에서 시작");
            float center = s.Center.a.x - s.Center.b.x;
            float side = s.Left.a.x - s.Left.b.x;
            Assert.Less(side, center, "옆 선이 가운데보다 짧다");
            Assert.Greater(s.Left.b.x, Tail.x, "옆 선은 꼬리 끝을 넘지 않는다");
        }

        [Test]
        public void 방향이_바뀌어도_옆_선은_날아가는_방향에_수직()
        {
            var dir = new Vector2(0.6f, -0.8f);
            var s = KnockbackShotTrail.Shape(Vector2.zero, -dir * 5f, D);
            var offset = s.Left.a - s.Right.a;
            Assert.AreEqual(0f, Vector2.Dot(offset, dir), 1e-4f);
            Assert.AreEqual(D * 0.76f, offset.magnitude, 1e-4f);
        }

        [Test]
        public void 막_쏜_짧은_꼬리는_선을_덜_그린다()
        {
            var shortTail = Head - new Vector2(D * 0.5f, 0f);   // 가운데 선 시작(0.4D)보다 길고 옆 선 시작(0.7D)보다 짧다
            var s = KnockbackShotTrail.Shape(Head, shortTail, D);
            Assert.IsTrue(s.HasCenter);
            Assert.IsFalse(s.HasSides, "옆 선이 꼬리 뒤로 삐져나가면 안 된다");

            var tiny = KnockbackShotTrail.Shape(Head, Head - new Vector2(D * 0.2f, 0f), D);
            Assert.IsFalse(tiny.HasCenter);
            Assert.IsFalse(tiny.HasSides);
            Assert.IsTrue(tiny.HasGlow);
        }

        [TestCase(1f, 4f)]
        [TestCase(0.5f, 7f)]
        [TestCase(0f, 10f)]
        public void 사라지는_탄의_꼬리는_멈춘_머리로_줄어든다(float remaining, float expectedTailX)
        {
            var tail = KnockbackShotView.FadingTail(Head, Tail, remaining);
            Assert.AreEqual(expectedTailX, tail.x, 1e-4f, "사라질 때 꼬리가 한 프레임에 꺼지지 않고 머리 쪽으로 줄어든다");
            Assert.AreEqual(Head.y, tail.y, 1e-4f);
        }

        [Test]
        public void 폭탄_불티는_폭탄_색이다()
        {
            Assert.AreEqual(KnockbackShotView.TrailColorOf(true), KnockbackShotView.SparkTintOf(true));
            Assert.AreEqual(KnockbackShotView.TrailColorOf(false), KnockbackShotView.SparkTintOf(false));
        }

        [Test]
        public void 길이가_0이면_아무것도_안_그린다()
        {
            var s = KnockbackShotTrail.Shape(Head, Head, D);
            Assert.IsFalse(s.HasGlow);
            Assert.IsFalse(s.HasCenter);
            Assert.IsFalse(s.HasSides);
        }
    }
}
