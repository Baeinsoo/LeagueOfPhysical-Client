using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>남의 짧은 기절은 서버 확정이 늦게 와서 빙글·별이 거의 안 보였다 — 처음 본 때부터 원래 길이만큼 보여 준다.</summary>
    public class SkydiveLateStunLookTests
    {
        [Test]
        public void 남의_새_맞음은_처음_본_틱부터_센다()
        {
            Assert.AreEqual(110, SkydiveStormView.StunSeenTick(mine: false, hitTick: 100, previousHitTick: 40, nowTick: 110));
            Assert.AreEqual(100, SkydiveStormView.StunSeenTick(false, 100, 40, 99), "그리는 시각이 한 틱 뒤라 맞은 틱보다 먼저 볼 수 있다");
        }

        [Test]
        public void 내_몸은_늦게_봐도_늘리지_않는다()
        {
            //  되감기로 맞은 틱이 100→101로 옮겨 스냅 도착 틱(115)에 다시 보여도, 내 기절은 원래 끝에 끝나야 한다(리뷰 1).
            Assert.AreEqual(101, SkydiveStormView.StunSeenTick(mine: true, hitTick: 101, previousHitTick: 100, nowTick: 115));
        }

        [Test]
        public void 되감겨_돌아온_옛_맞음은_늘리지_않는다()
        {
            //  100의 예측 맞음이 취소돼 옛 기절(70)로 돌아갔다 — 이미 끝난 기절을 다시 그리지 않는다(리뷰 2).
            long seen = SkydiveStormView.StunSeenTick(mine: false, hitTick: 70, previousHitTick: 100, nowTick: 115);
            Assert.IsFalse(SkydiveStormView.StunShown(tick: 116, stunEndTick: 95, lastHitTick: 70, seenHitTick: 70, seenTick: seen));
        }

        [Test]
        public void 서버_기절이_끝나도_늦은_만큼은_보인다()
        {
            Assert.IsTrue(SkydiveStormView.StunShown(tick: 130, stunEndTick: 125, lastHitTick: 100, seenHitTick: 100, seenTick: 110));
            Assert.IsFalse(SkydiveStormView.StunShown(tick: 135, stunEndTick: 125, lastHitTick: 100, seenHitTick: 100, seenTick: 110));
        }

        [Test]
        public void 같은_맞음의_기절이_짧아지면_늘린_끝도_줄어든다()
        {
            //  끝이 125→110으로 줄면 길이 10 — 처음 본 110부터 120까지만(리뷰 4).
            Assert.IsFalse(SkydiveStormView.StunShown(tick: 121, stunEndTick: 110, lastHitTick: 100, seenHitTick: 100, seenTick: 110));
        }

        [Test]
        public void 기절_없는_맞음은_늘리지_않는다()
        {
            Assert.IsFalse(SkydiveStormView.StunShown(tick: 105, stunEndTick: 100, lastHitTick: 100, seenHitTick: 100, seenTick: 110));
        }

        [Test]
        public void 되감기로_취소된_기절은_늘리지_않는다()
        {
            Assert.IsFalse(SkydiveStormView.StunShown(tick: 110, stunEndTick: 0, lastHitTick: 40, seenHitTick: 100, seenTick: 100));
        }

        [Test]
        public void 서버_기절_중에는_늘림과_상관없이_보인다()
        {
            Assert.IsTrue(SkydiveStormView.StunShown(tick: 110, stunEndTick: 125, lastHitTick: 100, seenHitTick: -1, seenTick: 0));
        }
    }
}
