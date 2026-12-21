using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>남의 짧은 기절은 서버 확정이 늦게 와서 빙글·별이 거의 안 보였다 — 처음 본 때부터 원래 길이만큼 보여 준다.</summary>
    public class SkydiveLateStunLookTests
    {
        [Test]
        public void 바로_본_기절은_원래대로_끝난다()
        {
            Assert.AreEqual(125, SkydiveStormView.ShownStunEndTick(hitTick: 100, stunEndTick: 125, seenTick: 100));
            Assert.AreEqual(125, SkydiveStormView.ShownStunEndTick(100, 125, 99), "그리는 시각이 한 틱 뒤라 맞은 틱보다 먼저 볼 수 있다");
        }

        [Test]
        public void 늦게_본_기절은_본_때부터_원래_길이만큼()
        {
            Assert.AreEqual(135, SkydiveStormView.ShownStunEndTick(hitTick: 100, stunEndTick: 125, seenTick: 110));
        }

        [Test]
        public void 기절_없는_맞음은_늘리지_않는다()
        {
            Assert.AreEqual(100, SkydiveStormView.ShownStunEndTick(hitTick: 100, stunEndTick: 100, seenTick: 110));
        }

        [Test]
        public void 서버_기절이_끝나도_늘린_만큼은_보인다()
        {
            Assert.IsTrue(SkydiveStormView.StunShown(tick: 130, stunEndTick: 125, lastHitTick: 100, seenHitTick: 100, shownEndTick: 135));
            Assert.IsFalse(SkydiveStormView.StunShown(tick: 135, stunEndTick: 125, lastHitTick: 100, seenHitTick: 100, shownEndTick: 135));
        }

        [Test]
        public void 되감기로_취소된_기절은_늘리지_않는다()
        {
            //  내 몸의 예측 기절이 되감겨 사라지면 맞은 틱도 옛 값으로 돌아간다.
            Assert.IsFalse(SkydiveStormView.StunShown(tick: 110, stunEndTick: 0, lastHitTick: 40, seenHitTick: 100, shownEndTick: 125));
        }

        [Test]
        public void 서버_기절_중에는_늘림과_상관없이_보인다()
        {
            Assert.IsTrue(SkydiveStormView.StunShown(tick: 110, stunEndTick: 125, lastHitTick: 100, seenHitTick: -1, shownEndTick: 0));
        }
    }
}
