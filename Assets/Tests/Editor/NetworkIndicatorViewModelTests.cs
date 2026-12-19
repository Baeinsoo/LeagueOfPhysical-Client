using GameFramework.Netcode;
using LOP.UI;
using NUnit.Framework;

namespace LOP.Tests
{
    public class NetworkIndicatorViewModelTests
    {
        private NetworkQualityLevel level;
        private NetworkQualityCause causes;
        private double rttMs = 59.4;
        private bool showPing;
        private double now;

        private NetworkIndicatorViewModel Make() => new NetworkIndicatorViewModel(() => level, () => causes, () => rttMs, () => showPing, () => now);

        //  생성자가 둘이라 [Inject]가 없으면 VContainer가 인자 많은 쪽(Func들)을 골라 풀지 못한다 — 12-19 매크로에서 판 접속이 끊겼다.
        [Test]
        public void MonitorConstructor_IsTheInjectionPoint()
        {
            var ctor = typeof(NetworkIndicatorViewModel).GetConstructor(new[] { typeof(NetworkQualityMonitor) });
            Assert.IsNotNull(ctor);
            Assert.IsTrue(ctor.IsDefined(typeof(VContainer.InjectAttribute), false));
        }

        [Test]
        public void None_HidesIcon()
        {
            level = NetworkQualityLevel.None;
            var vm = Make();
            Assert.IsFalse(vm.IconVisible);
            Assert.AreEqual("", vm.LevelClass);
        }

        [Test]
        public void Warning_ShowsWarnClass()
        {
            level = NetworkQualityLevel.Warning;
            var vm = Make();
            Assert.IsTrue(vm.IconVisible);
            Assert.AreEqual("net--warn", vm.LevelClass);
        }

        [Test]
        public void Critical_ShowsCritClass()
        {
            level = NetworkQualityLevel.Critical;
            Assert.AreEqual("net--crit", Make().LevelClass);
        }

        [Test]
        public void PingText_Rounds()
        {
            rttMs = 59.4;
            showPing = true;
            var vm = Make();
            Assert.IsTrue(vm.PingVisible);
            Assert.AreEqual("59ms", vm.PingText);
        }

        [Test]
        public void PingHidden_WhenPrefOff()
        {
            showPing = false;
            Assert.IsFalse(Make().PingVisible);
        }

        [Test]
        public void Tap_ShowsMessageForTwoSeconds()
        {
            level = NetworkQualityLevel.Warning;
            causes = NetworkQualityCause.HighPing;
            var vm = Make();
            Assert.IsNull(vm.Message);
            now = 0;
            vm.Tap();
            now = 1.9;
            Assert.AreEqual("핑이 높아요", vm.Message);
            now = 2.01;
            Assert.IsNull(vm.Message);
        }

        [Test]
        public void Tap_WhenNormal_ShowsNothing()
        {
            level = NetworkQualityLevel.None;
            var vm = Make();
            vm.Tap();
            Assert.IsNull(vm.Message);
        }

        [Test]
        public void MessageFor_Priority()
        {
            Assert.AreEqual("입력이 서버에 늦게 도착하고 있어요", NetworkIndicatorViewModel.MessageFor(NetworkQualityCause.InputLate | NetworkQualityCause.HighPing));
            Assert.AreEqual("서버 응답이 늦게 오고 있어요", NetworkIndicatorViewModel.MessageFor(NetworkQualityCause.IncomingLate | NetworkQualityCause.PingJitter));
            Assert.AreEqual("연결이 불안정해요", NetworkIndicatorViewModel.MessageFor(NetworkQualityCause.PingJitter));
        }
    }
}
