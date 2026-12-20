using GameFramework.Netcode;
using LOP.UI;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    public class NetworkIndicatorViewModelTests
    {
        private NetworkQualityLevel level;
        private double rttMs = 59.4;
        private bool showPing;

        private NetworkIndicatorViewModel Make() => new NetworkIndicatorViewModel(() => level, () => rttMs, showPing);

        //  생성자가 둘이라 [Inject]가 없으면 VContainer가 인자 많은 쪽(Func들)을 골라 풀지 못한다 — 12-19 매크로에서 판 접속이 끊겼다.
        [Test]
        public void MonitorConstructor_IsTheInjectionPoint()
        {
            var ctor = typeof(NetworkIndicatorViewModel).GetConstructor(new[] { typeof(NetworkQualityMonitor) });
            Assert.IsNotNull(ctor);
            Assert.IsTrue(ctor.IsDefined(typeof(VContainer.InjectAttribute), false));
        }

        [Test]
        public void None_HidesAlert()
        {
            level = NetworkQualityLevel.None;
            Assert.IsFalse(Make().AlertVisible);
        }

        //  브롤스타즈처럼 빨간 경고 하나 — 경고·심각을 나누지 않는다(사용자 12-20).
        [Test]
        public void Warning_And_Critical_ShowTheSameAlert()
        {
            level = NetworkQualityLevel.Warning;
            Assert.IsTrue(Make().AlertVisible);
            level = NetworkQualityLevel.Critical;
            Assert.IsTrue(Make().AlertVisible);
        }

        [Test]
        public void Alert_DoesNotDependOnPingPref()
        {
            level = NetworkQualityLevel.Warning;
            showPing = false;
            var vm = Make();
            Assert.IsFalse(vm.PingVisible);
            Assert.IsTrue(vm.AlertVisible);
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
        public void PingText_BeforeFirstPong_IsDashes()
        {
            rttMs = 0;
            Assert.AreEqual("--ms", Make().PingText);
        }

        //  숨 쉬듯 살짝 커졌다 작아진다 — 크기만 바꾸고 자리는 그대로.
        [Test]
        public void AlertScale_BreathesGently()
        {
            Assert.AreEqual(1f, NetworkIndicatorViewModel.AlertScale(0), 1e-4);
            float min = 2, max = 0;
            for (double t = 0; t < 2; t += 0.01)
            {
                float s = NetworkIndicatorViewModel.AlertScale(t);
                min = System.Math.Min(min, s);
                max = System.Math.Max(max, s);
            }
            Assert.Greater(max, 1.05f, "실제로 커진다");
            Assert.Less(max, 1.11f);
            Assert.Less(min, 0.95f, "실제로 작아진다");
            Assert.Greater(min, 0.89f);
        }

        //  구석 막대 아이콘·원인 문구는 없앴다. 경고는 화면 가운데 위 한 자리(net-alert)에만 뜬다.
        [Test]
        public void Layout_HasCenterAlert_NoCornerIconOrMessage()
        {
            var root = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/NetworkIndicator/NetworkIndicator.uxml").Instantiate();
            Assert.IsNotNull(root.Q("net-alert"));
            Assert.IsNotNull(root.Q("net-ping"));
            Assert.IsNull(root.Q("net-icon"));
            Assert.IsNull(root.Q("net-message"));
        }

        //  리뷰 #1~#3(PR #174): 넉백 장외 자막·레이스 막 배너·활쏘기 안내판이 같은 Window 층에 나중에 열려 경고를 덮었다.
        //  경고가 늘 보여야 하므로 HUD 창(Window)보다 위, "다시 연결 중"(System)보다는 아래 층에 둔다.
        [Test]
        public void Layer_IsAboveHudWindows_BelowSystem()
        {
            var layer = new NetworkIndicatorView(null).Layer;
            Assert.Greater(layer, UILayer.Window);
            Assert.Less(layer, UILayer.System);
        }

        //  연결 경고는 판 스코프(GameLifetimeScope)가 모든 게임에 한 번 연다. 모드 HUD가 같이 여는 창 묶음에 또 있으면 두 장이 겹친다.
        [Test]
        public void CommonHudWindows_DoesNotOpenNetworkIndicator()
        {
            var wm = new RecordingWindowManager();
            LOP.CommonHudWindows.Open(wm);
            Assert.Contains(typeof(DebugHudView), wm.Opened, "양성 대조 — 디버그 HUD는 연다");
            CollectionAssert.DoesNotContain(wm.Opened, typeof(NetworkIndicatorView));
        }

        private sealed class RecordingWindowManager : IWindowManager
        {
            public readonly System.Collections.Generic.List<System.Type> Opened = new System.Collections.Generic.List<System.Type>();
            public T Open<T>() where T : UIView { Opened.Add(typeof(T)); return null; }
            public System.IDisposable RegisterViewFactory<T>(System.Func<T> factory) where T : UIView => null;
            public void Close(UIView view) { }
            public bool Back() => false;
            public Cysharp.Threading.Tasks.UniTask<TResult> OpenModalAsync<TView, TResult>() where TView : UIView, IResultView<TResult> => default;
        }
    }
}
