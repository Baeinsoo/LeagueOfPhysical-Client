using NUnit.Framework;
using Fixture = LOP.Tests.FlappyCorrectionFixture;

namespace LOP.Tests
{
    public class FlappyServerCorrectionHandlerTests
    {
        [Test]
        public void 예측은_대시_중인데_서버는_아니면_틀리다()
        {
            Assert.IsFalse(FlappyServerCorrectionHandler.DashMatches(
                predictedDashRemaining: 0.1f, snapDashEndTick: 0, tick: 1000));
        }

        [Test]
        public void 서버는_대시_중인데_예측은_아니면_틀리다()
        {
            Assert.IsFalse(FlappyServerCorrectionHandler.DashMatches(
                predictedDashRemaining: 0f, snapDashEndTick: 1008, tick: 1000));
        }

        [Test]
        public void 둘_다_대시_중이면_남은_시간이_달라도_맞는다()
        {
            //  켜짐꺼짐만 본다 — 남은 시간의 미세한 차이는 다음 틱 시뮬이 좁힌다(스턴과 같은 관례).
            Assert.IsTrue(FlappyServerCorrectionHandler.DashMatches(
                predictedDashRemaining: 0.02f, snapDashEndTick: 1008, tick: 1000));
        }

        [Test]
        public void 둘_다_대시가_아니면_맞는다()
        {
            Assert.IsTrue(FlappyServerCorrectionHandler.DashMatches(
                predictedDashRemaining: 0f, snapDashEndTick: 0, tick: 1000));
        }

        [Test]
        public void 이미_지난_끝틱은_대시가_아닌_것으로_본다()
        {
            //  스냅이 늦게 도착하면 끝틱이 이미 지나 있다 — 그때는 대시가 끝난 것이다.
            Assert.IsTrue(FlappyServerCorrectionHandler.DashMatches(
                predictedDashRemaining: 0f, snapDashEndTick: 990, tick: 1000));
        }

        [Test]
        public void 쓸_수_있는_칸_수가_다르면_틀리다()
        {
            //  알갱이 경계에서 클라만 한 알 더 먹어 한 칸이 찼다고 믿는 경우 — 버튼은 켜졌는데 서버에선 안 나간다.
            Assert.IsFalse(FlappyServerCorrectionHandler.DashStacksMatch(predictedCharge: 1.06f, snapCharge: 0.99f));
        }

        [Test]
        public void 칸_경계를_아주_조금_사이에_두면_되돌리지_않는다()
        {
            //  다이브는 매 틱 조금씩 차서 칸 경계를 넘는 앵커 틱마다 한 틱 몫(0.005 안팎) 어긋날 수 있다 — 그때마다 되돌리면
            //  버튼·글자가 깜빡인다(재리뷰 10-23). 아주 작은 차이는 다음 틱 시뮬이 좁힌다.
            Assert.IsTrue(FlappyServerCorrectionHandler.DashStacksMatch(predictedCharge: 1.004f, snapCharge: 0.998f));
        }

        [Test]
        public void 깊은_낙하의_한_틱_몫만큼_어긋나도_되돌리지_않는다()
        {
            float oneTick = 2.2f * Fixture.TickInterval;
            Assert.IsTrue(FlappyServerCorrectionHandler.DashStacksMatch(predictedCharge: 1.002f, snapCharge: 1.002f - oneTick));
        }

        [Test]
        public void 되돌릴_때_이어_떨어진_틱도_서버_것으로_덮는다()
        {
            var handler = Fixture.Handler(Fixture.NeverHit, out _, out var bird);
            bird.Add(new FlappyDash { DiveTicks = 5 });
            var snap = Fixture.Snap(bird.Id, Fixture.SnapTick);
            snap.diveTicks = 31;

            handler.ApplyAuthoritative(bird, snap, Fixture.TickInterval);

            Assert.AreEqual(31, bird.Get<FlappyDash>().DiveTicks);
        }

        [Test]
        public void 교정_비교에_칸_수가_실제로_물려_있다()
        {
            //  정적 함수만 시험하면 Matches에서 그 줄을 지워도 초록이다 — 저장된 예측과 스냅을 실제로 맞대 본다.
            var handler = Fixture.Handler(Fixture.NeverHit, out var world, out var bird);
            bird.Add(new FlappyDash { Charge = 1.2f });
            world.SaveState(Fixture.SnapTick);

            var oneStack = Fixture.Snap(bird.Id, Fixture.SnapTick);
            oneStack.dashCharge = 1.9f;
            var noStack = Fixture.Snap(bird.Id, Fixture.SnapTick);
            noStack.dashCharge = 0.9f;

            Assert.IsTrue(handler.Matches(Fixture.SnapTick, oneStack));
            Assert.IsFalse(handler.Matches(Fixture.SnapTick, noStack));
        }

        [Test]
        public void 칸_수가_같으면_소수점이_달라도_맞는다()
        {
            Assert.IsTrue(FlappyServerCorrectionHandler.DashStacksMatch(predictedCharge: 1.4f, snapCharge: 1.1f));
            Assert.IsTrue(FlappyServerCorrectionHandler.DashStacksMatch(predictedCharge: 0.2f, snapCharge: 0.9f));
        }

        [Test]
        public void 둘_다_안_멈췄으면_맞는다()
        {
            Assert.IsTrue(FlappyServerCorrectionHandler.StunMatches(
                predictedStun: 0f, predictedInvuln: 0f, snapStunEnd: 0, snapInvulnEnd: 0, tick: 10));
        }

        [Test]
        public void 서버는_멈췄는데_내가_안_멈췄으면_틀리다()
        {
            Assert.IsFalse(FlappyServerCorrectionHandler.StunMatches(
                predictedStun: 0f, predictedInvuln: 0f, snapStunEnd: 50, snapInvulnEnd: 0, tick: 10));
        }

        [Test]
        public void 내가_멈췄는데_서버는_안_멈췄으면_틀리다()
        {
            Assert.IsFalse(FlappyServerCorrectionHandler.StunMatches(
                predictedStun: 0.4f, predictedInvuln: 0f, snapStunEnd: 0, snapInvulnEnd: 0, tick: 10));
        }

        [Test]
        public void 무적_여부가_달라도_틀리다()
        {
            Assert.IsFalse(FlappyServerCorrectionHandler.StunMatches(
                predictedStun: 0f, predictedInvuln: 0f, snapStunEnd: 0, snapInvulnEnd: 30, tick: 10));
        }

        [Test]
        public void 종료틱이_이미_지났으면_안_멈춘_것이다()
        {
            //  같은 값이라도 틱이 지나면 뜻이 뒤집힌다 — 비교는 반드시 같은 시점 기준이어야 한다.
            Assert.IsTrue(FlappyServerCorrectionHandler.StunMatches(
                predictedStun: 0f, predictedInvuln: 0f, snapStunEnd: 50, snapInvulnEnd: 0, tick: 50));
        }

        // ApplyAuthoritative가 얼마나 오래 얼릴지 정하는 계산이다 — 부호와 경계를 틀리면
        // "멈춰야 하는데 안 멈춘다"가 아니라 "멈추는 시간 자체가 잘못된다"로 새서 더 눈에 띈다.

        [Test]
        public void 남은_틱만큼_초로_바뀐다()
        {
            // 끝나는 틱이 지금 틱보다 10틱 앞이고 한 틱이 0.02초면 정확히 0.2초가 남아야 한다.
            Assert.AreEqual(0.2f, FlappyTickDuration.RemainingSeconds(
                endTick: 20, tick: 10, deltaTime: 0.02f), 1e-4f);
        }

        [Test]
        public void 종료틱과_지금틱이_같으면_0이다()
        {
            // 경계값 — 막 끝난 순간이지 한 틱 더 남은 게 아니다. 여기서 하나 밀리면(한 틱분 초가
            // 남는 쪽으로) 다음 틱에도 계속 얼어 있는 것처럼 보인다.
            Assert.AreEqual(0f, FlappyTickDuration.RemainingSeconds(
                endTick: 10, tick: 10, deltaTime: 0.02f), 1e-4f);
        }

        [Test]
        public void 종료틱이_지금틱보다_과거면_음수_대신_0이다()
        {
            // 경계를 넘어 이미 지난 경우 — 뺄셈 결과가 음수가 나올 수 있는데, 그걸 그대로
            // 돌려주면 "음수 초만큼 얼어 있다"는 값이 새 나간다. 클램프로 막는다.
            Assert.AreEqual(0f, FlappyTickDuration.RemainingSeconds(
                endTick: 5, tick: 10, deltaTime: 0.02f), 1e-4f);
        }

        [Test]
        public void 종료틱이_0이면_안_멈춘_것이라_0이다()
        {
            // 0은 와이어 계약상 "그 상태가 아님"이다 — 과거 케이스와 같은 코드 경로를 타지만,
            // 그 사실 자체가 계약을 지킨다는 걸 보여 주려 별도로 남겨 둔다.
            Assert.AreEqual(0f, FlappyTickDuration.RemainingSeconds(
                endTick: 0, tick: 10, deltaTime: 0.02f), 1e-4f);
        }

        //  ── 여기부터는 static 헬퍼가 아니라 핸들러 자체(Matches / ApplyAuthoritative)를 돌린다.
        //  헬퍼만 검사하면 "계산은 맞는데 부르는 쪽이 엉뚱한 값을 넘긴다"를 못 잡는다. 실제로
        //  ApplyAuthoritative가 기준 틱을 snap.tick 대신 클라의 현재 틱으로 바꿔도 이 파일은
        //  통째로 초록이었다 — 아래 테스트들이 그 구멍을 막는다.
        //  (그 실수 자체는 이제 구조적으로 불가능하다: 핸들러가 러너를 안 받아 클라의 현재 틱에
        //   손이 닿지 않는다. 그래도 "스냅의 틱을 기준으로 쓴다"는 계약은 여기서 계속 지킨다.)

        [Test]
        public void 저장이_없는_틱은_비교하지_않고_통과시킨다()
        {
            //  앵커 틱 기록이 없으면 "그때 내가 뭘 예측했는지"를 모른다. 모르는 걸 불일치로 단정하면
            //  매치 시작 직후처럼 기록이 아직 없는 구간에서 매 틱 되돌리게 된다.
            var handler = Fixture.Handler(Fixture.NeverHit, out _, out var bird);

            //  SaveState를 한 번도 부르지 않았다 → 그 틱 기록이 없다.
            Assert.IsTrue(handler.Matches(10, Fixture.Snap(bird.Id, tick: 10, stunEndTick: 50)));
        }

        [Test]
        public void 서버는_멈췄다는데_내_예측은_안_멈췄으면_되돌린다()
        {
            var handler = Fixture.Handler(Fixture.NeverHit, out var world, out var bird);
            world.Tick(10, 0.02f);
            world.SaveState(10);
            Assert.AreEqual(0f, bird.Get<FlappyStun>().StunRemaining, 1e-4f);   // 예측: 안 멈춤

            Assert.IsFalse(handler.Matches(10, Fixture.Snap(bird.Id, tick: 10, stunEndTick: 50)));
        }

        [Test]
        public void 내_예측은_멈췄는데_서버는_안_멈췄다면_되돌린다()
        {
            var handler = Fixture.Handler(Fixture.AlwaysHit, out var world, out var bird);
            world.Tick(10, 0.02f);
            world.SaveState(10);
            Assert.Greater(bird.Get<FlappyStun>().StunRemaining, 0f);   // 예측: 멈춤

            Assert.IsFalse(handler.Matches(10, Fixture.Snap(bird.Id, tick: 10, stunEndTick: 0)));
        }

        [Test]
        public void 둘_다_멈췄다고_보면_되돌리지_않는다()
        {
            var handler = Fixture.Handler(Fixture.AlwaysHit, out var world, out var bird);
            world.Tick(10, 0.02f);
            world.SaveState(10);

            Assert.IsTrue(handler.Matches(10, Fixture.Snap(bird.Id, tick: 10, stunEndTick: 50)));
        }

        [Test]
        public void 남은_시간은_스냅_자신의_틱에서_되계산한다()
        {
            //  기준 시점은 스냅이 찍힌 틱이어야 한다. 클라 시계는 서버보다 ~9틱 앞서 달리므로,
            //  기준을 클라의 현재 틱(=109)으로 잡으면 같은 스냅이 0.8초가 아니라 0.62초로 읽힌다
            //  — 스턴이 매번 0.18초씩 짧아지는데 화면상으론 "가끔 덜 멈춘다" 정도로만 보인다.
            var handler = Fixture.Handler(Fixture.NeverHit, out _, out var bird);

            handler.ApplyAuthoritative(bird, Fixture.Snap(bird.Id, tick: FlappyCorrectionFixture.SnapTick, stunEndTick: 140, invulnEndTick: 170), FlappyCorrectionFixture.TickInterval);

            //  (140 − 100) × 0.02 = 0.8초.
            Assert.AreEqual(0.8f, bird.Get<FlappyStun>().StunRemaining, 1e-4f);
            //  (170 − 100) × 0.02 = 1.4초.
            Assert.AreEqual(1.4f, bird.Get<FlappyStun>().InvulnRemaining, 1e-4f);
        }

        [Test]
        public void 서버가_안_멈췄다고_하면_예측해_둔_스턴을_지운다()
        {
            //  덮어쓰기가 "0으로 되돌리기"까지 해야 한다 — 안 그러면 서버가 푼 스턴이 클라에만 남는다.
            var handler = Fixture.Handler(Fixture.NeverHit, out _, out var bird);
            bird.Get<FlappyStun>().StunRemaining = 0.5f;
            bird.Get<FlappyStun>().InvulnRemaining = 0.5f;

            handler.ApplyAuthoritative(bird, Fixture.Snap(bird.Id, tick: FlappyCorrectionFixture.SnapTick, stunEndTick: 0, invulnEndTick: 0), FlappyCorrectionFixture.TickInterval);

            Assert.AreEqual(0f, bird.Get<FlappyStun>().StunRemaining, 1e-4f);
            Assert.AreEqual(0f, bird.Get<FlappyStun>().InvulnRemaining, 1e-4f);
        }

        [Test]
        public void 스턴이_없는_엔티티에는_아무_일도_안_한다()
        {
            //  FlapWang처럼 FlappyStun을 안 붙이는 캐릭터가 같은 배치에 섞여 와도 터지면 안 된다.
            var handler = Fixture.Handler(Fixture.NeverHit, out _, out _);
            var plain = new GameFramework.World.Entity("no-stun");

            Assert.DoesNotThrow(() => handler.ApplyAuthoritative(plain, Fixture.Snap("no-stun", tick: FlappyCorrectionFixture.SnapTick, stunEndTick: 140), FlappyCorrectionFixture.TickInterval));
        }

        //  ── 남의 새(외삽·보간) 전용: ApplyRemoteDash. GameEntityMessageHandler.ApplyRemoteSnapState가
        //  부르는 화면용 값이라 시뮬 경로(ApplyAuthoritative)와는 별개로 검사한다.

        [Test]
        public void 대시_끝틱이_미래면_남은시간이_채워진다()
        {
            var dash = new FlappyDash();
            var snap = new EntitySnap { entityId = "bird-1", tick = 100, dashEndTick = 140 };

            FlappyServerCorrectionHandler.ApplyRemoteDash(dash, snap, FlappyCorrectionFixture.TickInterval);

            float expected = FlappyTickDuration.RemainingSeconds(140, 100, FlappyCorrectionFixture.TickInterval);
            Assert.Greater(dash.DashRemaining, 0f);
            Assert.AreEqual(expected, dash.DashRemaining, 1e-4f);
        }

        [Test]
        public void 대시_끝틱이_0이면_남은시간도_0이다()
        {
            var dash = new FlappyDash();
            var snap = new EntitySnap { entityId = "bird-1", tick = 100, dashEndTick = 0 };

            FlappyServerCorrectionHandler.ApplyRemoteDash(dash, snap, FlappyCorrectionFixture.TickInterval);

            Assert.AreEqual(0f, dash.DashRemaining, 1e-4f);
        }

        [Test]
        public void 연속_수가_다르면_되돌린다()
        {
            //  고비 보상이 이 수에서 나온다 — 하나만 달라도 고비가 서버와 다른 날갯짓에 걸린다(spec 2026-10-27 §4).
            var handler = Fixture.Handler(Fixture.NeverHit, out var world, out var bird);
            bird.Add(new FlappyFlapCombo { Count = 12 });
            world.SaveState(Fixture.SnapTick);

            var same = Fixture.Snap(bird.Id, Fixture.SnapTick);
            same.flapCombo = 12;
            var behind = Fixture.Snap(bird.Id, Fixture.SnapTick);
            behind.flapCombo = 11;

            Assert.IsTrue(handler.Matches(Fixture.SnapTick, same));
            Assert.IsFalse(handler.Matches(Fixture.SnapTick, behind));
        }

        [Test]
        public void 권위_값으로_연속_수를_덮는다()
        {
            var handler = Fixture.Handler(Fixture.NeverHit, out _, out var bird);
            var combo = new FlappyFlapCombo { Count = 12 };
            bird.Add(combo);
            var snap = Fixture.Snap(bird.Id, Fixture.SnapTick);
            snap.flapCombo = 4;

            handler.ApplyAuthoritative(bird, snap, Fixture.TickInterval);

            Assert.AreEqual(4, combo.Count);
        }

        [Test]
        public void 서버가_날갯짓_하나를_못_받았으면_보정_뒤_서버와_같은_날갯짓에서_보상을_맞는다()
        {
            //  11-02 표 — 예측은 101~120틱 스무 번을 다 받아 110틱에 10번째(0.06칸), 120틱에 20번째(0.07칸)를 맞아 합 0.13칸이다.
            //  서버는 한 번을 늦게 받아 116틱에 15번이다. 보정(되돌리기 → 서버 값 덮기 → 재생, Reconciler와 같은 순서)이
            //  끝나면 19번·0.06칸이고, 다음 날갯짓(121틱)이 서버와 같은 20번째다.
            var handler = Fixture.HandlerWithCombo(out var world, out var bird);
            var combo = bird.Get<FlappyFlapCombo>();
            var dash = bird.Get<FlappyDash>();
            var input = bird.Get<InputBuffer>();
            void Live(long t)
            {
                input.Current = new InputCommand { Jump = true };
                world.Tick(t, Fixture.TickInterval);
                world.SaveState(t);
            }
            for (long t = 101; t <= 120; t++)
            {
                Live(t);
            }
            Assert.AreEqual(20, combo.Count);
            Assert.AreEqual(0.13f, dash.Charge, 1e-4f);

            var snap = Fixture.Snap(bird.Id, 116);
            snap.flapCombo = 15;
            snap.dashCharge = 0.06f;
            Assert.IsFalse(handler.Matches(116, snap), "수가 갈렸다 — 되돌린다");
            Assert.IsTrue(world.LoadState(116));
            handler.ApplyAuthoritative(bird, snap, Fixture.TickInterval);
            for (long t = 117; t <= 120; t++)
            {
                Live(t);
            }

            Assert.AreEqual(19, combo.Count);
            Assert.AreEqual(0.06f, dash.Charge, "예측이 먼저 받은 20번째 칸은 서버 수로 다시 세며 사라진다");
            Live(121);
            Assert.AreEqual(20, combo.Count);
            Assert.AreEqual(0.13f, dash.Charge, 1e-4f, "서버와 같은 날갯짓에서 한 번");
        }

        //  M4 — 표 끝(150, 0.23칸) 앞뒤에서 서버 값으로 덮고 재생해도 보상은 정확히 한 번(또는 0번)이다.
        private static void LiveFrom(FlappyServerCorrectionHandler handler, FlappyWorld world, GameFramework.World.Entity bird,
                                     long from, long to)
        {
            var input = bird.Get<InputBuffer>();
            for (long t = from; t <= to; t++)
            {
                input.Current = new InputCommand { Jump = true };
                world.Tick(t, Fixture.TickInterval);
                world.SaveState(t);
            }
        }

        [Test]
        public void 서버가_149라고_덮으면_재생은_150에서_꼭_한_번_준다()
        {
            var handler = Fixture.HandlerWithCombo(out var world, out var bird);
            var combo = bird.Get<FlappyFlapCombo>();
            var dash = bird.Get<FlappyDash>();
            combo.Count = 140;
            LiveFrom(handler, world, bird, 101, 115);   //  예측: 110틱에 150(0.23칸), 115틱에 155
            Assert.AreEqual(155, combo.Count);
            Assert.AreEqual(0.23f, dash.Charge, 1e-4f);

            var snap = Fixture.Snap(bird.Id, 108);
            snap.flapCombo = 149;   //  서버는 한 번 더 받아 108틱에 이미 149
            snap.dashCharge = 0f;
            Assert.IsFalse(handler.Matches(108, snap));
            Assert.IsTrue(world.LoadState(108));
            handler.ApplyAuthoritative(bird, snap, Fixture.TickInterval);
            LiveFrom(handler, world, bird, 109, 109);
            Assert.AreEqual(150, combo.Count);
            Assert.AreEqual(0.23f, dash.Charge, 1e-4f, "서버 수로 150이 되는 109틱에서");
            LiveFrom(handler, world, bird, 110, 115);

            Assert.AreEqual(156, combo.Count);
            Assert.AreEqual(0.23f, dash.Charge, 1e-4f, "예측이 110틱에 받았던 것과 겹쳐 두 번 받지 않는다");
        }

        [Test]
        public void 서버가_151이라고_덮으면_재생은_150_보상을_다시_주지_않는다()
        {
            var handler = Fixture.HandlerWithCombo(out var world, out var bird);
            var combo = bird.Get<FlappyFlapCombo>();
            var dash = bird.Get<FlappyDash>();
            combo.Count = 140;
            LiveFrom(handler, world, bird, 101, 115);

            var snap = Fixture.Snap(bird.Id, 108);
            snap.flapCombo = 151;   //  서버는 150을 이미 지났고 그 칸도 이미 받았다
            snap.dashCharge = 0.23f;
            Assert.IsTrue(world.LoadState(108));
            handler.ApplyAuthoritative(bird, snap, Fixture.TickInterval);
            LiveFrom(handler, world, bird, 109, 115);

            Assert.AreEqual(158, combo.Count);
            Assert.AreEqual(0.23f, dash.Charge, 1e-4f, "재생 동안 150을 다시 지나지 않으니 0번 — 0.46이면 두 번 준 것");
        }
    }
}
