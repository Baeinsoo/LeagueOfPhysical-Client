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

        private NetworkIndicatorViewModel Make() => new NetworkIndicatorViewModel(() => level, () => causes, () => rttMs, showPing, () => now);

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

        //  아이콘은 누를 수 없다(오른쪽 화면은 날갯짓·발사 자리) — 단계가 올라갈 때 원인 한 줄이 2초 저절로 뜬다.
        [Test]
        public void Rise_ShowsMessageForTwoSeconds()
        {
            level = NetworkQualityLevel.None;
            var vm = Make();
            now = 0;
            vm.Tick();
            Assert.IsNull(vm.Message);
            level = NetworkQualityLevel.Warning;
            causes = NetworkQualityCause.HighPing;
            now = 1;
            vm.Tick();
            Assert.AreEqual("핑이 높아요", vm.Message);
            now = 2.9;
            vm.Tick();
            Assert.AreEqual("핑이 높아요", vm.Message, "같은 단계가 이어지는 동안 다시 켜지 않고 2초만");
            now = 3.01;
            vm.Tick();
            Assert.IsNull(vm.Message);
        }

        [Test]
        public void RiseToCritical_ShowsAgain_DropDoesNot()
        {
            level = NetworkQualityLevel.Warning;
            causes = NetworkQualityCause.HighPing;
            var vm = Make();
            now = 0;
            vm.Tick();
            now = 5;
            vm.Tick();
            Assert.IsNull(vm.Message);
            level = NetworkQualityLevel.Critical;
            causes = NetworkQualityCause.InputLate;
            vm.Tick();
            Assert.AreEqual("입력이 서버에 늦게 도착하고 있어요", vm.Message);
            now = 8;
            level = NetworkQualityLevel.Warning;
            vm.Tick();
            Assert.IsNull(vm.Message, "내려갈 땐 띄우지 않는다");
        }

        [Test]
        public void PingText_BeforeFirstPong_IsDashes()
        {
            rttMs = 0;
            Assert.AreEqual("--ms", Make().PingText);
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
