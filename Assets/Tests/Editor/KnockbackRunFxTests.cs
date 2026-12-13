using LOP;
using NUnit.Framework;
using UnityEngine;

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

        //  ── 리뷰(PR #133) ──

        [Test]
        public void 프리팹을_다시_만들어도_달리기_빠르기_배수가_남는다()
        {
            //  ChibiPrefabBuilder가 상태 묶음을 지우고 새로 만든다 — 손으로 고친 것은 사라진다.
            var c = new UnityEditor.Animations.AnimatorController();
            c.AddLayer("Base Layer");
            var run = c.layers[0].stateMachine.AddState("Run");

            LOP.CharacterEditor.ChibiPrefabBuilder.AddRunSpeed(c, run);

            Assert.IsTrue(run.speedParameterActive);
            Assert.AreEqual(KnockbackRunFxView.RunSpeedParameter, run.speedParameter);
            var p = System.Array.Find(c.parameters, x => x.name == KnockbackRunFxView.RunSpeedParameter);
            Assert.IsNotNull(p);
            Assert.AreEqual(1f, p.defaultFloat, "기본 1 — 다른 모드는 그대로");
        }

        [Test]
        public void 애니가_뼈를_안_쓴_프레임엔_숙임을_다시_쌓지_않는다()
        {
            //  화면 밖이면 애니메이터가 뼈를 안 쓴다(CullUpdateTransforms) — 지난번 쓴 자세가 그대로 남아 있다.
            var pose = Quaternion.Euler(10f, 0f, 0f);
            var written = Quaternion.Euler(20f, 0f, 0f);

            Assert.AreEqual(pose, KnockbackRunFxView.SpineBase(written, written, pose), "남은 것은 지난번 쓴 자세 — 애니 자세로 되돌린다");
            var animated = Quaternion.Euler(3f, 0f, 0f);
            Assert.AreEqual(animated, KnockbackRunFxView.SpineBase(animated, written, pose), "애니가 새로 썼으면 그 자세");
        }

        [Test]
        public void 남의_몸은_맞기_전_걷던_모습이면_날림이_아니다()
        {
            //  스냅이 오면 끝 틱이 바로 바뀌지만, 남의 몸은 뒤처진 시각으로 그려져 아직 맞기 전이다.
            var config = KnockbackServerCorrectionHandlerTests.Config;
            var body = new KnockbackBody { KnockbackEndTick = 1000, DamagePercent = 0 };
            long start = 1000 - config.Ticks(config.StunBase);

            Assert.IsFalse(KnockbackRunFxView.IsFlying(false, start - 5, body, config), "맞기 전");
            Assert.IsTrue(KnockbackRunFxView.IsFlying(false, start + 1, body, config), "양성 대조 — 날아가는 중");
            Assert.IsTrue(KnockbackRunFxView.IsFlying(true, start - 5, body, config), "내 몸은 예측 시각이라 시작 틱을 안 본다");
        }
    }
}
