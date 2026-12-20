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
        private bool inPlay = true;

        private NetworkIndicatorViewModel Make() => new NetworkIndicatorViewModel(() => level, () => rttMs, showPing, () => inPlay);

        //  생성자가 둘이라 [Inject]가 없으면 VContainer가 인자 많은 쪽(Func들)을 골라 풀지 못한다 — 12-19 매크로에서 판 접속이 끊겼다.
        [Test]
        public void MonitorConstructor_IsTheInjectionPoint()
        {
            var ctor = typeof(NetworkIndicatorViewModel).GetConstructor(
                new[] { typeof(NetworkQualityMonitor), typeof(GameFramework.Runner.IRunner), typeof(MatchLoadingViewModel), typeof(SpectateState) });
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

        //  핑은 게임 화면과 수명을 같이한다 — 로딩판이 덮는 동안·판이 끝난 뒤·남을 관전하는 동안엔 숨긴다(사용자 12-20).
        [Test]
        public void PingHidden_OutsidePlay_EvenWithPrefOn()
        {
            showPing = true;
            inPlay = false;
            var vm = Make();
            Assert.IsFalse(vm.PingVisible);
            inPlay = true;
            Assert.IsTrue(vm.PingVisible, "같은 VM이 게임 화면이 뜨면 보인다");
        }

        [Test]
        public void InPlay_WithGameUi_NotWhileLoadingOrSpectating()
        {
            const GameFramework.Runner.RunnerState Playing = GameFramework.Runner.RunnerState.Playing;
            Assert.IsTrue(NetworkIndicatorViewModel.InPlay(Playing, loading: false, spectating: false), "카운트다운 포함 — 출발 틱을 보지 않는다");
            Assert.IsFalse(NetworkIndicatorViewModel.InPlay(Playing, loading: true, spectating: false), "로딩판이 아직 덮고 있다");
            Assert.IsFalse(NetworkIndicatorViewModel.InPlay(Playing, loading: false, spectating: true), "남을 보는 중");
            Assert.IsFalse(NetworkIndicatorViewModel.InPlay(GameFramework.Runner.RunnerState.Initialized, false, false), "판이 아직 안 섰다");
            Assert.IsFalse(NetworkIndicatorViewModel.InPlay(GameFramework.Runner.RunnerState.GameOver, false, false), "판 끝");
        }

        //  관전 화면(RaceSpectateView)이 열린 동안만 관전 중 — 레이스·넉백·스카이다이브·카드러시·말 활쏘기가 이 화면을 쓴다.
        //  창이 실제로 열고 닫히는 길(OnOpen/OnClose)로 확인한다(PR #179 리뷰 #1).
        [Test]
        public void SpectateState_FollowsSpectateViewOpenClose()
        {
            var state = new SpectateState();
            var view = new RaceSpectateView(null, state);
            var uxml = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/RaceSpectate/RaceSpectateView.uxml");
            view.Initialize(uxml.Instantiate());
            Assert.IsFalse(state.Spectating);
            view.OnOpen();
            Assert.IsTrue(state.Spectating, "관전 화면이 열렸다");
            view.OnClose();
            Assert.IsFalse(state.Spectating, "관전 화면이 닫혔다");
        }

        //  피하기는 관전 화면 없이 탈락하면 "관전 중"이 된다 — 그때도 핑을 숨긴다(PR #179 리뷰 #2).
        [Test]
        public void Dodge_EliminatedMeansSpectating()
        {
            Assert.IsTrue(DodgePadViewModel.Spectating(known: true, eliminatedTick: 120));
            Assert.IsFalse(DodgePadViewModel.Spectating(known: true, eliminatedTick: -1), "아직 살아 있다");
            Assert.IsFalse(DodgePadViewModel.Spectating(known: false, eliminatedTick: 120), "내 상태를 아직 모른다");
        }

        //  신호 막대 넷과 색 — 80ms 아래 초록 4칸, 150ms 아래 노랑 3칸(150은 경고가 켜지는 핑), 그 위 빨강 2칸, 경고 중이면 빨강 1칸.
        [TestCase(46, false, 4, PingTone.Good)]
        [TestCase(79.4, false, 4, PingTone.Good)]
        [TestCase(80, false, 3, PingTone.Fair)]
        [TestCase(149, false, 3, PingTone.Fair)]
        [TestCase(150, false, 2, PingTone.Bad)]
        [TestCase(400, false, 2, PingTone.Bad)]
        [TestCase(40, true, 1, PingTone.Bad)]
        [TestCase(0, false, 0, PingTone.None)]
        [TestCase(0, true, 0, PingTone.None)]
        public void PingSignal_BarsAndTone(double ms, bool alert, int bars, PingTone tone)
        {
            var s = NetworkIndicatorViewModel.SignalFor(ms, alert);
            Assert.AreEqual(bars, s.Bars);
            Assert.AreEqual(tone, s.Tone);
        }

        [Test]
        public void Signal_FollowsLiveValues()
        {
            rttMs = 46;
            var vm = Make();
            Assert.AreEqual(PingTone.Good, vm.Signal.Tone);
            level = NetworkQualityLevel.Warning;
            Assert.AreEqual(1, vm.Signal.Bars, "경고가 켜지면 같은 VM이 바로 1칸");
        }

        //  핑 칸: 반투명 알약 안에 신호 막대 넷 + 숫자.
        [Test]
        public void Layout_PingPill_HasFourBarsAndNumber()
        {
            var root = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/NetworkIndicator/NetworkIndicator.uxml").Instantiate();
            var pill = root.Q("net-pill");
            Assert.IsNotNull(pill);
            Assert.IsNotNull(pill.Q("net-ping"));
            for (int i = 0; i < 4; i++)
            {
                Assert.IsNotNull(pill.Q("net-bar-" + i), "net-bar-" + i);
            }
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
