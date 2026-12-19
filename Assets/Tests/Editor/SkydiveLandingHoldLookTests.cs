using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>서버 반죽을 기다리며 멈춘 남의 몸은 닿은 자세 그대로 보인다 — 일어서지 않는다(스펙 §8.6).</summary>
    public class SkydiveLandingHoldLookTests
    {
        [Test]
        public void 멈춘_동안은_쓰러진_몸처럼_바로_똑바로_선다()
        {
            //  낙하 자세(다이브는 머리가 아래)로 굳히면 땅에 머리가 묻힌다(촬영으로 확인). 반죽 장면도 똑바로 선 자세에서 시작하므로 이어진다.
            Assert.AreEqual(0f, PostureTiltView.StepPitch(150f, 90f, downed: false, held: true, maxDelta: 10f));
        }

        [Test]
        public void 멈추지_않았으면_목표_각도로_다가간다()
        {
            Assert.AreEqual(140f, PostureTiltView.StepPitch(150f, 0f, downed: false, held: false, maxDelta: 10f), "양성 대조");
        }

        [Test]
        public void 쓰러지면_멈춤과_상관없이_똑바로()
        {
            Assert.AreEqual(0f, PostureTiltView.StepPitch(150f, 90f, downed: true, held: true, maxDelta: 10f));
        }

        [Test]
        public void 멈춘_동안_애니메이터를_세우고_풀리면_원래_빠르기로()
        {
            var go = new GameObject("body");
            try
            {
                var animator = go.AddComponent<Animator>();
                animator.speed = 1.3f;
                var freeze = new PostureTiltView.AnimatorFreeze();

                freeze.Set(animator, true);
                Assert.AreEqual(0f, animator.speed);
                freeze.Set(animator, true);
                freeze.Set(animator, false);
                Assert.AreEqual(1.3f, animator.speed, 1e-6f, "두 번 걸어도 원래 빠르기를 잃지 않는다");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void 멈춘_채_몸이_바뀌면_옛_몸을_되돌린다()
        {
            var a = new GameObject("a"); var b = new GameObject("b");
            try
            {
                var first = a.AddComponent<Animator>(); var second = b.AddComponent<Animator>();
                var freeze = new PostureTiltView.AnimatorFreeze();
                freeze.Set(first, true);
                freeze.Set(second, true);
                Assert.AreEqual(1f, first.speed, "풀에 돌아간 옛 몸이 멈춘 채 남지 않는다");
                Assert.AreEqual(0f, second.speed);
                freeze.Release();
                Assert.AreEqual(1f, second.speed);
            }
            finally
            {
                Object.DestroyImmediate(a); Object.DestroyImmediate(b);
            }
        }
    }
}
