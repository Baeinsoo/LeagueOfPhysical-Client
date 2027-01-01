using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>탈것 표정 고르기(spec 2026-12-18 §4.1) — 우선순위·문턱 차이·최소 유지·깜빡임·결승 치비.</summary>
    public class FlappyMountFaceRulesTests
    {
        private const float Dt = 1f / 60f;
        private const float MaxFall = 11.25f;
        private const float Flap = 10.125f;

        private static MountFaceInput In(float vy = 0f, bool stunned = false, bool dashing = false, bool beforeStart = false,
                                         bool finished = false, int placement = 0, int racers = 8, bool diveOn = true)
            => new MountFaceInput
            {
                Stunned = stunned, Dashing = dashing, BeforeStart = beforeStart, Finished = finished, DiveOn = diveOn,
                Placement = placement, Racers = racers, Vy = vy, Dt = Dt, MaxFallSpeed = MaxFall, FlapImpulse = Flap, DiveMinFallRatio = 0.75f,
            };

        private static MountFaceLook Run(MountFaceState s, MountFaceInput input, float seconds)
        {
            var look = default(MountFaceLook);
            for (float t = 0f; t < seconds - 1e-5f; t += Dt) look = FlappyMountFaceRules.Step(s, input);
            return look;
        }

        private static MountFaceState Fresh() => new MountFaceState(blinkSeed: 7);

        [Test]
        public void 평상시는_보통_얼굴()
        {
            var look = FlappyMountFaceRules.Step(Fresh(), In());
            Assert.AreEqual(MountFace.Normal, look.Face);
            Assert.AreEqual(ChibiExpression.Normal, look.Chibi);
            Assert.AreEqual(0f, look.JawDeg);
        }

        [Test]
        public void 기절에_들어가면_충격_뒤_0점28초에_기절_얼굴()
        {
            var s = Fresh();
            Run(s, In(), 0.5f);
            var first = FlappyMountFaceRules.Step(s, In(stunned: true));
            Assert.AreEqual(MountFace.Shock, first.Face);
            Assert.AreEqual(38f, first.JawDeg);
            Assert.AreEqual(ChibiExpression.Surprise, first.Chibi);
            Assert.AreEqual(MountFace.Shock, Run(s, In(stunned: true), 0.2f).Face, "0.28초 전엔 아직 충격");
            var later = Run(s, In(stunned: true), 0.1f);
            Assert.AreEqual(MountFace.Dizzy, later.Face);
            Assert.AreEqual(24f, later.JawDeg);
            Assert.AreEqual(-16f, later.JawTwistDeg);
            Assert.AreEqual(ChibiExpression.Dizzy, later.Chibi);
        }

        //  열차에 매달려 펄럭이는 동안은 계속 놀란 얼굴이다.
        [Test]
        public void 놀란_얼굴을_더_끌_수_있다()
        {
            var s = Fresh();
            Run(s, In(), 0.5f);
            var hit = In(stunned: true);
            hit.ExtraShock = 0.5f;
            Assert.AreEqual(MountFace.Shock, Run(s, hit, 0.7f).Face);
            Assert.AreEqual(MountFace.Dizzy, Run(s, hit, 0.2f).Face);
        }

        [Test]
        public void 처음_볼_때_이미_기절이면_충격_없이_기절()
        {
            Assert.AreEqual(MountFace.Dizzy, FlappyMountFaceRules.Step(Fresh(), In(stunned: true)).Face);
        }

        [Test]
        public void 기절이_부스트보다_먼저()
        {
            var s = Fresh();
            Run(s, In(), 0.2f);
            Assert.AreEqual(MountFace.Shock, FlappyMountFaceRules.Step(s, In(stunned: true, dashing: true)).Face);
        }

        [Test]
        public void 부스트면_부스트_얼굴()
        {
            var look = FlappyMountFaceRules.Step(Fresh(), In(dashing: true, vy: -10f));
            Assert.AreEqual(MountFace.Boost, look.Face);
            Assert.AreEqual(40f, look.JawDeg);
            Assert.AreEqual(ChibiExpression.Surprise, look.Chibi);
        }

        [Test]
        public void 다이브_속도로_떨어지면_당황하다가_집중()
        {
            var s = Fresh();
            Assert.AreEqual(MountFace.Panic, Run(s, In(vy: -0.8f * MaxFall), 0.2f).Face, "처음엔 당황");
            var look = Run(s, In(vy: -0.8f * MaxFall), 0.4f);
            Assert.AreEqual(MountFace.Focus, look.Face, "다이브 속도에서 잠시 뒤 계획대로");
            Assert.AreEqual(ChibiExpression.Surprise, look.Chibi);
        }

        //  원조 물리로 높이를 지키며 날면(0.6초마다 날갯짓) 한 주기 끝에 최고 낙하의 0.9배까지 떨어진다 — 평범한 비행이 당황·집중으로 보이면 안 된다.
        [Test]
        public void 평범하게_날면_평상시만()
        {
            var s = Fresh();
            float vy = 0f, since = 0.6f;   // 첫 프레임부터 날갯짓
            for (int i = 0; i < 60 * 6; i++)
            {
                since += Dt;
                if (since >= 0.6f) { vy = Flap; since = 0f; }
                else vy = UnityEngine.Mathf.Max(-MaxFall, vy - 33.75f * Dt);
                var look = FlappyMountFaceRules.Step(s, In(vy: vy));
                Assert.That(look.Face, Is.EqualTo(MountFace.Normal).Or.EqualTo(MountFace.Blink), "프레임 " + i + " vy " + vy);
                Assert.AreEqual(ChibiExpression.Normal, look.Chibi);
            }
        }

        [Test]
        public void 날갯짓을_멈추고_떨어지면_당황()
        {
            var s = Fresh();
            Run(s, In(vy: Flap), 0.05f);
            float vy = Flap;
            MountFaceLook look = default;
            for (float t = 0f; t < 1.0f; t += Dt)
            {
                vy = UnityEngine.Mathf.Max(-MaxFall, vy - 33.75f * Dt);
                look = FlappyMountFaceRules.Step(s, In(vy: vy, diveOn: false));
            }
            Assert.AreEqual(MountFace.Panic, look.Face);
        }

        //  상승 기류는 세로 속도를 천천히 올린다 — 날갯짓으로 세지 않는다(기류를 나와 한 번 탭해도 연타가 아니다).
        [Test]
        public void 상승_기류로_오른_속도는_날갯짓이_아니다()
        {
            var s = Fresh();
            Run(s, In(vy: -3f), 0.5f);
            for (int i = 1; i <= 20; i++) FlappyMountFaceRules.Step(s, In(vy: -3f + 9f * i / 20f));   // 기류로 +6까지
            Run(s, In(vy: 6f), 0.1f);
            Run(s, In(vy: 2f), 0.1f);
            Assert.AreEqual(MountFace.Normal, FlappyMountFaceRules.Step(s, In(vy: Flap)).Face);
        }

        [Test]
        public void 다이브_없는_맵은_끝까지_당황()
        {
            var look = FlappyMountFaceRules.Step(Fresh(), In(vy: -MaxFall, diveOn: false));
            Assert.AreEqual(MountFace.Panic, look.Face);
            Assert.AreEqual(16f, look.JawDeg);
        }

        [Test]
        public void 당황은_0점55에서_들어가고_0점40_아래로_나온다()
        {
            var s = Fresh();
            Assert.AreEqual(MountFace.Normal, Run(s, In(vy: -0.5f * MaxFall), 0.3f).Face, "0.5배는 아직 안 들어간다");
            Assert.AreEqual(MountFace.Panic, Run(s, In(vy: -0.6f * MaxFall), 0.3f).Face);
            Assert.AreEqual(MountFace.Panic, Run(s, In(vy: -0.5f * MaxFall), 0.3f).Face, "0.5배는 아직 안 나온다");
            Assert.AreEqual(MountFace.Normal, Run(s, In(vy: -0.3f * MaxFall), 0.3f).Face);
        }

        [Test]
        public void 한_번_탭은_표정_그대로()
        {
            var s = Fresh();
            Run(s, In(vy: -3f), 0.5f);
            var look = FlappyMountFaceRules.Step(s, In(vy: Flap));
            Assert.AreEqual(MountFace.Normal, look.Face);
        }

        [Test]
        public void 연타면_힘주기_0점25초()
        {
            var s = Fresh();
            Run(s, In(vy: -3f), 0.5f);
            FlappyMountFaceRules.Step(s, In(vy: Flap));
            Run(s, In(vy: 2f), 0.2f);   // 떨어지는 중
            Assert.AreEqual(MountFace.Strain, FlappyMountFaceRules.Step(s, In(vy: Flap)).Face, "0.4초 안 두 번째 날갯짓");
            Assert.AreEqual(MountFace.Strain, Run(s, In(vy: Flap), 0.2f).Face);
            Assert.AreEqual(MountFace.Normal, Run(s, In(vy: Flap), 0.1f).Face, "0.25초 뒤엔 풀린다");
        }

        [Test]
        public void 그린_움직임처럼_속도가_천천히_올라도_날갯짓으로_본다()
        {
            var s = Fresh();
            Run(s, In(vy: -3f), 0.5f);
            var look = default(MountFaceLook);
            for (int i = 1; i <= 6; i++) look = FlappyMountFaceRules.Step(s, In(vy: -3f + 13f * i / 6f));   // 6프레임에 걸쳐 오름(부드럽게 한 그림)
            Assert.AreEqual(MountFace.Normal, look.Face, "한 번의 오름은 한 번의 날갯짓");
            Run(s, In(vy: 2f), 0.15f);
            for (int i = 1; i <= 6; i++) FlappyMountFaceRules.Step(s, In(vy: 2f + 8f * i / 6f));
            Assert.AreEqual(MountFace.Strain, FlappyMountFaceRules.Step(s, In(vy: 10f)).Face);
        }

        [Test]
        public void 당황은_켜지면_0점2초_유지()
        {
            var s = Fresh();
            Run(s, In(), 0.3f);
            Assert.AreEqual(MountFace.Panic, FlappyMountFaceRules.Step(s, In(vy: -0.6f * MaxFall)).Face);
            Assert.AreEqual(MountFace.Panic, Run(s, In(vy: 0f), 0.1f).Face, "켜진 뒤 0.2초 전엔 유지");
            Assert.AreEqual(MountFace.Normal, Run(s, In(vy: 0f), 0.15f).Face, "0.2초 뒤엔 풀린다");
        }

        [Test]
        public void 깜빡임은_가끔_짧게_있다()
        {
            var s = Fresh();
            int blinks = 0;
            bool was = false;
            for (int i = 0; i < 60 * 10; i++)
            {
                bool now = FlappyMountFaceRules.Step(s, In()).Face == MountFace.Blink;
                if (now && was == false) blinks++;
                was = now;
            }
            Assert.That(blinks, Is.InRange(2, 4), "10초에 2.5~4.5초마다");
        }

        [Test]
        public void 깜빡임은_씨앗마다_엇갈린다()
        {
            var a = new MountFaceState(1);
            var b = new MountFaceState(2);
            int same = 0, total = 0;
            for (int i = 0; i < 60 * 20; i++)
            {
                bool ba = FlappyMountFaceRules.Step(a, In()).Face == MountFace.Blink;
                bool bb = FlappyMountFaceRules.Step(b, In()).Face == MountFace.Blink;
                if (ba || bb) { total++; if (ba && bb) same++; }
            }
            Assert.Greater(total, 0);
            Assert.Less(same, total / 2, "두 새가 같이 깜빡이지 않는다");
        }

        [Test]
        public void 출발_전엔_평상시()
        {
            var look = FlappyMountFaceRules.Step(Fresh(), In(beforeStart: true, vy: -MaxFall, dashing: true));
            Assert.AreEqual(MountFace.Normal, look.Face);
            Assert.AreEqual(ChibiExpression.Normal, look.Chibi);
        }

        [TestCase(3, 5, ChibiExpression.Normal)]   // 가운데 등수는 보통
        [TestCase(4, 5, ChibiExpression.Despair)]
        [TestCase(1, 8, ChibiExpression.Cheer)]
        [TestCase(3, 8, ChibiExpression.Normal)]
        [TestCase(4, 8, ChibiExpression.Normal)]
        [TestCase(5, 8, ChibiExpression.Despair)]
        [TestCase(0, 8, ChibiExpression.Normal)]
        public void 결승_뒤_치비는_등수로(int placement, int racers, ChibiExpression expected)
        {
            var look = FlappyMountFaceRules.Step(Fresh(), In(finished: true, placement: placement, racers: racers, vy: -MaxFall));
            Assert.AreEqual(expected, look.Chibi);
            Assert.AreEqual(MountFace.Normal, look.Face);
        }
    }
}
