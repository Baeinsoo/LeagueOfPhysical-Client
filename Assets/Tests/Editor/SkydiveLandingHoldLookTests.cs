using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>서버 반죽을 기다리며 멈춘 남의 몸은 닿은 자세 그대로, 쓰러지면 그 자세에서 돌며 눌린다(스펙 §8.6).</summary>
    public class SkydiveLandingHoldLookTests
    {
        [Test]
        public void 멈춘_동안은_닿을_때_자세_그대로_둔다()
        {
            //  일어서면 "떨어짐 → 섬 → 반죽"으로 두 번 바뀐다(사용자). 다이브 자세로 둬도 머리끝만 땅에 0.2m 들어간다(두 클라 측정).
            Assert.AreEqual(150f, PostureTiltView.StepPitch(150f, 0f, held: true, deltaTime: 0.02f));
        }

        [Test]
        public void 멈추지_않았으면_목표_각도로_다가간다()
        {
            Assert.AreEqual(140f, PostureTiltView.StepPitch(150f, 0f, held: false, deltaTime: 0.02f), "양성 대조 — 초당 500도");
        }

        [Test]
        public void 쓰러지면_닿은_자세에서_그림_시간만큼_돌고_되감지_않는다()
        {
            //  한 프레임에 똑바로 서면 "다이브 → 섬 → 납작"이 보인다 — 그림 시간 0.02마다 40도.
            float pitch = PostureTiltView.DownedPitch(165f, 0f, 0.02f);
            Assert.AreEqual(125f, pitch, 1e-3f, "아직 기울어 있다");
            Assert.AreEqual(125f, PostureTiltView.DownedPitch(pitch, 0.02f, 0.02f), "그림이 멈추면 몸도 멈춘다");
            Assert.AreEqual(125f, PostureTiltView.DownedPitch(pitch, 0.07f, 0.02f), "그림 시간이 뒤로 가도 다시 기울지 않는다");
            Assert.AreEqual(0f, PostureTiltView.DownedPitch(pitch, 0.02f, 0.1f), "땅 쾅 컷(0.1)이면 다 섰다");
            Assert.AreEqual(0f, PostureTiltView.DownedPitch(-15f, 0f, 0.1f), "뒤로 기운 패러세일도");
        }

        [Test]
        public void 천천히_일어서는_경계를_넘는_한_프레임은_앞뒤를_나눠_돈다()
        {
            //  0 → 0.1을 한 프레임에: 경계 0.045 앞은 빠르게(90도), 뒤는 천천히(27.5도).
            Assert.AreEqual(165f - 90f - 27.5f, PostureTiltView.DownedPitch(165f, 0f, 0.1f, slowFrom: 0.045f), 1e-3f);
        }

        [Test]
        public void 기운_채로는_누르지_않고_똑바로_설수록_다_누른다()
        {
            //  눌림은 몸 그림 축으로 걸린다 — 기운 몸을 누르면 엉뚱한 쪽으로 늘어난다(두 클라 촬영).
            var flat = new Vector3(2f, 0.1f, 2f);
            Assert.AreEqual(Vector3.one, PostureTiltView.SquashWhileTurning(flat, 165f, downed: true), "머리 아래 다이브");
            Assert.AreEqual(Vector3.one, PostureTiltView.SquashWhileTurning(flat, 90f, downed: true), "엎드림");
            Assert.AreEqual(Vector3.Lerp(Vector3.one, flat, 0.5f), PostureTiltView.SquashWhileTurning(flat, 45f, downed: true));
            Assert.AreEqual(Vector3.Lerp(Vector3.one, flat, 0.5f), PostureTiltView.SquashWhileTurning(flat, -45f, downed: true), "패러세일은 뒤로 기운다");
            Assert.AreEqual(flat, PostureTiltView.SquashWhileTurning(flat, 0f, downed: true), "똑바로면 장면 그대로");
        }

        [Test]
        public void 엉덩방아_눌림은_기울기와_상관없이_그대로다()
        {
            //  쓰러지지 않은 몸의 눌림은 엉덩방아다(SkydiveStormView) — 다이브로 착지하면 각이 천천히(초당 500도) 돌아와 가중을 걸면 "쿵 납작"이 사라진다(리뷰).
            var stumble = new Vector3(1.4f, 0.5f, 1.4f);
            Assert.AreEqual(stumble, PostureTiltView.SquashWhileTurning(stumble, 120f, downed: false));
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
