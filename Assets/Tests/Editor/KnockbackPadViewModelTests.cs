using System;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class KnockbackPadViewModelTests
    {
        [TestCase(5L, 10L, true)]
        [TestCase(9L, 10L, true)]
        [TestCase(10L, 10L, false)]
        [TestCase(11L, 10L, false)]
        [TestCase(0L, long.MinValue, false)]
        public void 날림_중인지는_끝_틱_전만(long tick, long endTick, bool expected)
        {
            Assert.AreEqual(expected, LOP.UI.KnockbackPadViewModel.IsStunnedAt(tick, endTick));
        }

        [TestCase(5L, 10L, true, true)]
        [TestCase(10L, 10L, true, false)]
        [TestCase(10L, 10L, false, true)]
        [TestCase(5L, 10L, false, true)]
        public void 날림_중이거나_떨어지는_중이면_행동_불가(long tick, long endTick, bool grounded, bool expected)
        {
            Assert.AreEqual(expected, LOP.UI.KnockbackPadViewModel.CannotAct(tick, endTick, grounded));
        }

        [Test]
        public void 키보드_대각선은_길이_1()
        {
            var v = LOP.UI.KnockbackPadViewModel.Combine(true, false, false, true);
            Assert.AreEqual(1f, v.magnitude, 1e-4f);
            Assert.AreEqual(0.707f, v.x, 1e-3f);
            Assert.AreEqual(0.707f, v.y, 1e-3f);
        }

        [Test]
        public void 아무것도_안_누르면_0()
        {
            Assert.AreEqual(Vector2.zero, LOP.UI.KnockbackPadViewModel.Combine(false, false, false, false));
        }

        static readonly System.Collections.Generic.List<Vector2> None = new System.Collections.Generic.List<Vector2>();

        [Test]
        public void 자동_조준은_가장_가까운_적()
        {
            var enemies = new System.Collections.Generic.List<Vector2> { new Vector2(0f, 8f), new Vector2(3f, 0f) };
            float? yaw = LOP.UI.KnockbackPadViewModel.AutoAimYaw(Vector2.zero, enemies, 15f);
            Assert.IsTrue(yaw.HasValue);
            Assert.AreEqual(90f, yaw.Value, 1e-3f);   // +x가 90도 — 가까운 쪽(3, 0)
        }

        //  팀전은 몸싸움으로 아군이 붙어 다녀 가장 가까운 몸이 아군인 일이 흔하다 — 서버는 아군을 통과시킨다.
        [Test]
        public void 자동_조준은_가까운_아군보다_먼_적을_고른다()
        {
            var bodies = new System.Collections.Generic.List<Vector2> { new Vector2(3f, 0f), new Vector2(0f, 8f) };
            var teams = new System.Collections.Generic.List<int> { 1, 2 };
            float? yaw = LOP.UI.KnockbackPadViewModel.AutoAimYaw(Vector2.zero, bodies, teams, 1, 15f);
            Assert.IsTrue(yaw.HasValue);
            Assert.AreEqual(0f, yaw.Value, 1e-3f);   // 먼 적(0, 8) 쪽
        }

        [Test]
        public void 자동_조준_개인전은_가장_가까운_몸_그대로()
        {
            var bodies = new System.Collections.Generic.List<Vector2> { new Vector2(3f, 0f), new Vector2(0f, 8f) };
            var teams = new System.Collections.Generic.List<int> { 0, 0 };
            Assert.AreEqual(90f, LOP.UI.KnockbackPadViewModel.AutoAimYaw(Vector2.zero, bodies, teams, 0, 15f).Value, 1e-3f);
        }

        [Test]
        public void 자동_조준은_아군만_있으면_쏘지_않는다()
        {
            var bodies = new System.Collections.Generic.List<Vector2> { new Vector2(3f, 0f) };
            var teams = new System.Collections.Generic.List<int> { 2 };
            Assert.IsNull(LOP.UI.KnockbackPadViewModel.AutoAimYaw(Vector2.zero, bodies, teams, 2, 15f));
        }

        [Test]
        public void 자동_조준_0도는_z_앞쪽()
        {
            var enemies = new System.Collections.Generic.List<Vector2> { new Vector2(0f, 5f) };
            Assert.AreEqual(0f, LOP.UI.KnockbackPadViewModel.AutoAimYaw(Vector2.zero, enemies, 15f).Value, 1e-3f);
        }

        [Test]
        public void 사거리_밖이면_없음()
        {
            var enemies = new System.Collections.Generic.List<Vector2> { new Vector2(0f, 20f) };
            Assert.IsNull(LOP.UI.KnockbackPadViewModel.AutoAimYaw(Vector2.zero, enemies, 15f));
            Assert.IsNull(LOP.UI.KnockbackPadViewModel.AutoAimYaw(Vector2.zero, None, 15f));
        }

        [Test]
        public void 짧게_누르면_톡()
        {
            Assert.AreEqual(LOP.UI.KnockbackPadViewModel.TapOrDrag.Tap, LOP.UI.KnockbackPadViewModel.Classify(0.1f));
        }

        [Test]
        public void 끌면_조준()
        {
            Assert.AreEqual(LOP.UI.KnockbackPadViewModel.TapOrDrag.Drag, LOP.UI.KnockbackPadViewModel.Classify(0.5f));
            Assert.AreEqual(LOP.UI.KnockbackPadViewModel.TapOrDrag.Drag, LOP.UI.KnockbackPadViewModel.Classify(0.35f));
        }

        [Test]
        public void 오래_눌러도_안_끌었으면_톡()
        {
            // 브롤스타즈: 2초 눌렀다 안 끌고 떼도 자동 조준으로 쏜다 — 그래서 분류에 누른 시간이 아예 들어가지 않는다.
            Assert.AreEqual(LOP.UI.KnockbackPadViewModel.ReleaseOutcome.Auto, LOP.UI.KnockbackPadViewModel.OutcomeOnRelease(0.1f, 0.1f));
        }

        [Test]
        public void 위로_끌면_화면_위쪽_월드방향()
        {
            var dir = LOP.UI.KnockbackPadViewModel.AimDirection(new Vector2(0f, 1f), 0f);
            Assert.AreEqual(0f, dir.x, 1e-4f);
            Assert.AreEqual(1f, dir.y, 1e-4f);
        }

        [Test]
        public void 오른쪽으로_끌면_월드_양의_x()
        {
            var dir = LOP.UI.KnockbackPadViewModel.AimDirection(new Vector2(1f, 0f), 0f);
            Assert.AreEqual(1f, dir.x, 1e-4f);
            Assert.AreEqual(0f, dir.y, 1e-4f);
        }

        [Test]
        public void 카메라가_90도_돌면_위로_끌기가_월드_x쪽()
        {
            var dir = LOP.UI.KnockbackPadViewModel.AimDirection(new Vector2(0f, 1f), 90f);
            Assert.AreEqual(1f, dir.x, 1e-4f);
            Assert.AreEqual(0f, dir.y, 1e-4f);
        }

        // 발사가 쓰는 yaw와 조준선이 쓰는 yaw는 같은 함수의 결과여야 한다 — 선이 가리킨 곳과 탄이 간 곳이 갈리면 안 된다.
        [Test]
        public void 발사_yaw와_조준선_yaw는_같은_함수()
        {
            var drag = new Vector2(0.6f, 0.8f);
            float? yaw = LOP.UI.KnockbackPadViewModel.AimYaw(drag, 30f);
            var dir = LOP.UI.KnockbackPadViewModel.AimDirection(drag, 30f);
            Assert.IsTrue(yaw.HasValue);
            Assert.AreEqual(LOP.UI.KnockbackPadViewModel.YawOf(dir), yaw.Value, 1e-4f);
            Assert.IsFalse(LOP.UI.KnockbackPadViewModel.AimYaw(Vector2.zero, 30f).HasValue);
        }

        // 표시 상태와 놓을 때의 결과가 모든 경계에서 일치해야 한다.
        //  끌기 경계(DragThreshold 0.35) 바로 아래 0.34, 경계 0.35, 위 0.5.
        [TestCase(0.1f, 0.1f, 1, 3)]
        [TestCase(0.5f, 0.1f, 3, 1)]
        [TestCase(0.5f, 0.5f, 2, 2)]
        [TestCase(0.34f, 0.34f, 1, 3)]
        [TestCase(0.35f, 0.35f, 2, 2)]
        [TestCase(0.9f, 0.34f, 3, 1)]
        public void 조준표시는_놓을_때의_결과와_일치(float max, float cur, int release, int aim)
        {
            Assert.AreEqual(release, (int)LOP.UI.KnockbackPadViewModel.OutcomeOnRelease(max, cur));
            Assert.AreEqual(aim, (int)LOP.UI.KnockbackPadViewModel.AimIndicatorState(max, cur, true));
        }

        [Test]
        public void 조준표시_대상이_없으면_고리_없음()
        {
            Assert.AreEqual(LOP.UI.KnockbackPadViewModel.AimKind.None, LOP.UI.KnockbackPadViewModel.AimIndicatorState(0f, 0f, false));
            // 양성 대조: 같은 입력에 대상이 있으면 고리.
            Assert.AreEqual(LOP.UI.KnockbackPadViewModel.AimKind.AutoTarget, LOP.UI.KnockbackPadViewModel.AimIndicatorState(0f, 0f, true));
        }

        // 탄 +1을 먹으면 칸이 하나 늘고, 3발을 들고 있어도 넷째 칸은 차오른다.
        [Test]
        public void 탄_칸_수와_충전은_탄_더하기를_반영한다()
        {
            Assert.AreEqual(0.5f, LOP.UI.KnockbackPadViewModel.ReloadProgress01Of(3, 4, 110, 100, 20f), 1e-4f, "3/4발이면 넷째 칸이 찬다");
            Assert.AreEqual(0f, LOP.UI.KnockbackPadViewModel.ReloadProgress01Of(4, 4, 110, 100, 20f), "가득이면 0");
            Assert.AreEqual(0f, LOP.UI.KnockbackPadViewModel.ReloadProgress01Of(2, 4, long.MaxValue, 100, 20f), "충전 안 하는 중이면 0");

            var path = System.IO.Path.Combine(UnityEngine.Application.dataPath, "Scripts/UI/KnockbackPad/KnockbackPadViewModel.cs");
            var src = System.IO.File.ReadAllText(path);
            StringAssert.Contains("public int AmmoMax => config.AmmoMaxFor(MyLoadout());", src, "칸 수는 내 장비를 본다");
            StringAssert.DoesNotContain("config.AmmoMax ||", src, "충전 판정도 장비를 본 최대를 쓴다");
            var view = System.IO.File.ReadAllText(System.IO.Path.Combine(UnityEngine.Application.dataPath, "Scripts/UI/KnockbackPad/KnockbackPadView.cs"));
            StringAssert.Contains("_ammoPips.Set(_viewModel.AmmoMax,", view, "칸 수는 매번 장비를 본 최대로 다시 정한다");
        }

        // 발사 경로와 조준선 경로가 같은 방향 함수(AimYaw)를 거치는지 소스로 지킨다 — 한쪽이 자기 식을 쓰기 시작하면 빨강.
        [Test]
        public void 발사와_조준선은_둘_다_AimYaw를_거친다()
        {
            var path = System.IO.Path.Combine(UnityEngine.Application.dataPath, "Scripts/UI/KnockbackPad/KnockbackPadViewModel.cs");
            var src = System.IO.File.ReadAllText(path);
            foreach (var method in new[] { "public void FireTowardScreenDirection(", "public void UpdateAim(" })
            {
                int start = src.IndexOf(method, System.StringComparison.Ordinal);
                Assert.GreaterOrEqual(start, 0, method);
                //  메서드 본문 = 다음 public 선언 앞까지(줄끝이 CRLF여도 같다).
                int end = src.IndexOf("public ", start + method.Length, System.StringComparison.Ordinal);
                if (end < 0) end = src.Length;
                StringAssert.Contains("AimYaw(", src.Substring(start, end - start), method);
            }
        }

        [Test]
        public void 자동_조준_대상_위치는_가장_가까운_적_오프셋()
        {
            var bodies = new System.Collections.Generic.List<Vector2> { new Vector2(0f, 8f), new Vector2(3f, 0f) };
            var offset = LOP.UI.KnockbackPadViewModel.AutoAimOffset(Vector2.zero, bodies, null, 0, 15f);
            Assert.IsTrue(offset.HasValue);
            Assert.AreEqual(new Vector2(3f, 0f), offset.Value);
        }

        // 진동은 "취소 구간에 막 들어간 순간"에만. 들어가 있는 동안 계속 울리면 안 된다.
        [TestCase(2, 3, true)]   // Fire -> Cancel
        [TestCase(3, 3, false)]  // Cancel -> Cancel
        [TestCase(3, 2, false)]  // Cancel -> Fire (나올 때는 안 울림)
        [TestCase(1, 3, false)]  // Auto -> Cancel
        [TestCase(0, 3, false)]  // Nothing -> Cancel
        [TestCase(2, 2, false)]  // Fire -> Fire
        public void 취소_구간에_들어갈_때만_진동한다(int prev, int now, bool expected)
        {
            Assert.AreEqual(expected, LOP.UI.KnockbackPadViewModel.ShouldPulseOnCancelEntry(
                (LOP.UI.KnockbackPadViewModel.ReleaseOutcome)prev, (LOP.UI.KnockbackPadViewModel.ReleaseOutcome)now));
        }

        // 마우스는 PC 클릭 발사 경로가 따로 처리하므로 이동·발사 영역은 터치·펜만 받는다 — 에디터에선 마우스도 손가락처럼.
        [TestCase("mouse", false, false)]
        [TestCase("mouse", true, true)]
        [TestCase("touch", false, true)]
        [TestCase("pen", false, true)]
        public void 조작_영역은_빌드_PC에선_마우스를_받지_않는다(string pointerType, bool mouseActsAsTouch, bool expected)
        {
            Assert.AreEqual(expected, LOP.UI.KnockbackPadViewModel.AcceptsPadPointer(pointerType, mouseActsAsTouch));
        }

        // 탄 막대는 발사 버튼 위 10px 가운데. 버튼을 화면 맨 위로 옮겨도 막대는 화면 안(위 0)에 멈춘다.
        [Test]
        public void 탄_막대는_버튼_위_가운데에_서고_화면_위로_넘어가지_않는다()
        {
            var size = new Vector2(140f, 16f);
            var normal = LOP.UI.KnockbackPadViewModel.AmmoBarTopLeft(new Rect(1000f, 500f, 294f, 294f), size, 10f, 1920f);
            Assert.AreEqual(1077f, normal.x, 1e-3f);
            Assert.AreEqual(474f, normal.y, 1e-3f);

            var top = LOP.UI.KnockbackPadViewModel.AmmoBarTopLeft(new Rect(1000f, -100f, 294f, 294f), size, 10f, 1920f);
            Assert.AreEqual(1077f, top.x, 1e-3f);
            Assert.AreEqual(0f, top.y, 1e-3f);
        }

        // 화면 오른쪽 끝을 눌러 버튼이 반쯤 나가도 막대는 화면 안(오른쪽 끝에 붙음)에 있다. 왼쪽도 0에서 멈춘다.
        [Test]
        public void 탄_막대는_화면_옆으로도_넘어가지_않는다()
        {
            var size = new Vector2(140f, 16f);
            var right = LOP.UI.KnockbackPadViewModel.AmmoBarTopLeft(new Rect(1800f, 500f, 294f, 294f), size, 10f, 1920f);
            Assert.AreEqual(1780f, right.x, 1e-3f);
            var left = LOP.UI.KnockbackPadViewModel.AmmoBarTopLeft(new Rect(-200f, 500f, 294f, 294f), size, 10f, 1920f);
            Assert.AreEqual(0f, left.x, 1e-3f);
        }

        // 빌드 PC의 마우스 클릭은 패드 위(이동 영역 포함)나 빈 화면이면 쏜다. 필살기·다른 UI(나가기·모달) 위 클릭은 그 UI 몫이다.
        [TestCase(false, true, false, true)]   // 패드의 이동·발사 영역 — 예전엔 이동 영역이 막혔다
        [TestCase(true, false, false, true)]   // 받는 UI가 없는 빈 화면
        [TestCase(false, true, true, false)]   // 필살기 버튼
        [TestCase(false, false, false, false)] // 다른 화면의 버튼(나가기·모달·결과)
        public void PC_클릭은_패드나_빈_화면이면_쏘고_다른_UI면_안_쏜다(bool hitNothing, bool hitPad, bool hitSuper, bool expected)
        {
            Assert.AreEqual(expected, LOP.UI.KnockbackPadViewModel.DesktopClickFires(hitNothing, hitPad, hitSuper));
        }

        [Test]
        public void 가운데_원_테두리가_실제로_취소되는_경계와_같다()
        {
            const float dragRadiusPx = 147f;
            float ring = LOP.UI.KnockbackPadViewModel.CenterDotRadius(dragRadiusPx);
            Assert.Greater(ring, 0f);
            //  한 번 밖으로 끈 뒤, 손가락이 고리 바로 안이면 취소, 바로 밖이면 발사.
            Assert.AreEqual(LOP.UI.KnockbackPadViewModel.ReleaseOutcome.Cancel,
                LOP.UI.KnockbackPadViewModel.OutcomeOnRelease(1f, (ring - 0.5f) / dragRadiusPx));
            Assert.AreEqual(LOP.UI.KnockbackPadViewModel.ReleaseOutcome.Fire,
                LOP.UI.KnockbackPadViewModel.OutcomeOnRelease(1f, (ring + 0.5f) / dragRadiusPx));
        }

        //  손잡이 반지름 70, 가운데 원 반지름 51.45 → 손잡이가 18.55px보다 덜 비켜나면 원은 통째로 손잡이 밑이다.
        [TestCase(0f, false)]     // 가만히 — 반투명 손잡이 너머로 비치지 않게 숨긴다
        [TestCase(18f, false)]    // 아직 손잡이 밑
        [TestCase(19f, true)]     // 가장자리가 손잡이 밖으로 나옴
        [TestCase(147f, true)]    // 끝까지 끔
        public void 가운데_원은_손잡이가_비켜나야_보인다(float handleOffsetPx, bool expected)
        {
            Assert.AreEqual(expected, LOP.UI.KnockbackPadViewModel.CenterDotVisible(handleOffsetPx, 70f, LOP.UI.KnockbackPadViewModel.CenterDotRadius(147f)));
        }

        //  브롤스타즈(12-13 측정): 오른쪽 어디를 눌러도 공격이고, 필살기 중심에서 바깥 원(반지름 148) 안이면서 게이지가 찼을 때만 필살기다.
        [TestCase(500f, 500f, true, true, true)]      // 필살기 한가운데
        [TestCase(640f, 500f, true, true, true)]      // 버튼(70)보다 멀어도 바깥 원 안
        [TestCase(660f, 500f, true, true, false)]     // 바깥 원 밖 → 공격
        [TestCase(900f, 200f, true, true, false)]     // 오른쪽 다른 곳 → 공격
        [TestCase(500f, 500f, true, false, false)]    // 게이지가 안 찼으면 필살기 자리도 공격
        [TestCase(500f, 500f, false, true, false)]    // 필살기가 없는 판
        public void 오른쪽_누름은_필살기_원_안에서_찼을_때만_필살기다(float x, float y, bool superShown, bool superReady, bool expectSuper)
        {
            var got = LOP.UI.KnockbackPadViewModel.ClassifyRightPress(new Vector2(x, y), new Vector2(500f, 500f), 148f, superShown, superReady);
            Assert.AreEqual(expectSuper ? LOP.UI.KnockbackPadViewModel.RightPress.Super : LOP.UI.KnockbackPadViewModel.RightPress.Fire, got);
        }

        //  공격 스틱을 잡은 채 다른 손가락으로 필살기를 누를 수 있다(브롤스타즈, 리뷰 지적). 공격 중의 다른 공격 누름은 버린다.
        [TestCase(true, true, false)]     // 공격 중 + 필살기 → 필살기
        [TestCase(false, true, true)]     // 공격 중 + 공격 → 버림
        [TestCase(false, false, false)]   // 공격 안 함 + 공격 → 공격 시작
        public void 공격_중에도_필살기는_눌린다(bool isSuper, bool fireHeld, bool expectDropped)
        {
            var press = isSuper ? LOP.UI.KnockbackPadViewModel.RightPress.Super : LOP.UI.KnockbackPadViewModel.RightPress.Fire;
            var got = LOP.UI.KnockbackPadViewModel.ResolveRightPress(press, fireHeld);
            Assert.AreEqual(expectDropped ? (LOP.UI.KnockbackPadViewModel.RightPress?)null : press, got);
        }

        [Test]
        public void 이동_스틱은_손을_떼면_브롤스타즈_자리에서_쉰다()
        {
            //  브롤스타즈(아이폰 17 Pro, 12-13 잰 값): 왼쪽에서 화면 너비 14%, 위에서 화면 높이 77%.
            Vector2 rest = LOP.UI.KnockbackPadViewModel.MoveStickRest(new Vector2(1920f, 1080f));

            Assert.AreEqual(1920f * 0.14f, rest.x, 0.01f);
            Assert.AreEqual(1080f * 0.77f, rest.y, 0.01f);
        }

    }

    public class KnockbackPadSuperTests
    {
        private sealed class FakeTickUpdater : GameFramework.Runner.ITickUpdater
        {
            public event Action<long> onTick { add { } remove { } }
            public long tick { get; set; }
            public double interval { get; set; } = 0.02;
            public double elapsedTime { get; set; }
            public long processibleTick => 0;
            public double deltaTime => interval;
            public int catchUpCappedCount => 0;
            public long maxTicksBehind => 0;
            public bool isFaulted => false;
            public long faultedTick => 0;
            public void Run(long tick, double interval, double elapsedTime) { }
            public void Stop() { }
        }

        private sealed class FakeRunner : GameFramework.Runner.IRunner
        {
            public event Action<GameFramework.Runner.RunnerState> onGameStateChanged { add { } remove { } }
            public GameFramework.Runner.RunnerState gameState => GameFramework.Runner.RunnerState.Playing;
            public GameFramework.Runner.ITickUpdater tickUpdater { get; set; }
            public GameFramework.Netcode.INetworkTime networkTime => null;
            public bool initialized => true;
            public Task InitializeAsync() => Task.CompletedTask;
            public Task DeinitializeAsync() => Task.CompletedTask;
            public void Run(long tick, double interval, double elapsedTime) { }
            public void Stop() { }
            public void RegisterSystem<TPhase>(GameFramework.Runner.ITickSystem system) { }
            public void UnregisterSystem(GameFramework.Runner.ITickSystem system) { }
        }

        private sealed class FakeSession : GameFramework.ISession
        {
            public string sessionId => "s";
            public string userId => "u";
            public bool isConnected => true;
            public void Send<T>(T message, bool reliable = true) where T : GameFramework.IMessage { }
            public GameFramework.IMessage Receive() => null;
            public void Dispose() { }
        }

        private sealed class NoopMotionBridge : GameFramework.World.IMotionBridge
        {
            public void SyncTransforms() { }
            public System.Numerics.Vector3 Depenetrate(GameFramework.World.Entity entity) => System.Numerics.Vector3.Zero;
            public void Separate(GameFramework.World.Entity entity) { }
            public void PushMotion(GameFramework.World.Entity entity) { }
        }

        private sealed class NoHaptics : IHaptics
        {
            public void Play(HapticPulse pulse) { }
        }

        private sealed class Rig
        {
            public PlayerInputManager Input;
            public InputBuffer Buffer;
            public FakeTickUpdater Clock;
            public KnockbackLoadout Loadout;
            public KnockbackBody Body;
            public KnockbackGun Gun;
            public KnockbackWorld World;
            public LOP.UI.KnockbackPadViewModel Vm;
            public LOP.UI.KnockbackAimState Aim;
        }

        private readonly System.Collections.Generic.List<GameObject> spawned = new System.Collections.Generic.List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in spawned) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            spawned.Clear();
        }

        private Rig Build(int gauge)
        {
            var config = KnockbackServerCorrectionHandlerTests.Config;
            var registry = new GameFramework.World.EntityRegistry();
            var me = new GameFramework.World.Entity("me");
            var buffer = new InputBuffer();
            var loadout = new KnockbackLoadout { SuperGauge = gauge };
            var body = new KnockbackBody();
            me.Add(buffer);
            me.Add(new GameFramework.World.Transform());
            me.Add(new GameFramework.World.Velocity());
            me.Add(new GameFramework.World.CapsuleShape(BodySizes.CharacterRadius, BodySizes.CharacterHeight));
            me.Add(new GameFramework.World.GroundState { IsGrounded = true });
            me.Add(new GameFramework.World.Simulated());
            var gun = new KnockbackGun(config.AmmoMax);
            me.Add(gun);
            me.Add(body);
            me.Add(loadout);
            me.Add(new EntityKind(EntityType.Character));
            registry.Add(me);

            var floor = config.CreateFloor();
            var world = new KnockbackWorld(registry, new GameFramework.World.WorldEventBuffer(),
                config.CreateMoveSystem(floor, FlappyCorrectionFixture.NeverHit, ~0),
                new NoopMotionBridge(), floor, new KnockbackFireSystem(config),
                new BodyCollisionSystem(BodySizes.CharacterRadius, BodySizes.CharacterHeight,
                    config.BodyRestitution, new Vector3(1, 0, 1)),
                config) { GameplayStartTick = 0 };

            var clock = new FakeTickUpdater { tick = 300, elapsedTime = 300 * 0.02 };
            var runner = new FakeRunner { tickUpdater = clock };
            var context = new PlayerContext { entityId = "me", session = new FakeSession() };
            var input = new PlayerInputManager(runner, context, null, registry, new InputBufferSystem(),
                new GameFramework.Netcode.SequenceBuffer<InputCommand>(128));

            var go = new GameObject("knockback-pad-camera");
            spawned.Add(go);
            var camera = go.AddComponent<Camera>();
            var controller = go.AddComponent<CameraController>();
            typeof(CameraController).GetField("mainCamera", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(controller, camera);

            var aim = new LOP.UI.KnockbackAimState();
            var vm = new LOP.UI.KnockbackPadViewModel(input, controller, new ActorRegistry(), context, registry,
                new KnockbackClientState(), config, runner, aim, new NoHaptics(), world, null);
            return new Rig { Input = input, Buffer = buffer, Clock = clock, Loadout = loadout, Body = body, Gun = gun, World = world, Vm = vm, Aim = aim };
        }

        [Test]
        public void Pad_CancelAtExactCenterKeepsLastAimDirection()
        {
            //  밖으로 끌었다가 누른 자리에 딱 맞춰 돌아오면 방향이 없다(끌기 0). 회색 취소 선이
            //  이때 북쪽(yaw 0)으로 튀면 안 된다 — 마지막으로 겨눈 쪽에 남는다.
            var rig = Build(gauge: 0);
            rig.Vm.UpdateAim(true, 1f, new Vector2(1f, 0f));
            Assert.AreEqual(LOP.UI.KnockbackPadViewModel.AimKind.Aim, rig.Aim.Kind);
            float aimed = rig.Aim.AimYaw;
            Assert.Greater(Mathf.Abs(aimed), 1f, "시험 전제: 겨눈 방향이 0이 아니어야 튀는 것을 구분한다");

            rig.Vm.UpdateAim(true, 1f, Vector2.zero);
            Assert.AreEqual(LOP.UI.KnockbackPadViewModel.AimKind.Cancel, rig.Aim.Kind);
            Assert.AreEqual(aimed, rig.Aim.AimYaw, 1e-3f);
        }

        [Test]
        public void Pad_TapWithBombAimsAtCapsuleOnlyTheBlastReaches()
        {
            //  시험 설정: 사거리 18, 탄 반지름 0.3, 캡슐 0.55, 터짐 2.5. 나는 원점, 캡슐은 20 m —
            //  보통 탄(닿는 거리 19.55 m)은 못 깨고, 폭탄(사거리 끝 터짐, 21.75 m)은 깬다.
            var rig = Build(gauge: 0);
            rig.World.Capsules.Add(1, new Vector2(20f, 0f), 0);

            rig.Vm.UpdateAim(true, 0f, Vector2.zero);
            Assert.IsFalse(rig.Aim.Kind == LOP.UI.KnockbackPadViewModel.AimKind.Aim && Mathf.Abs(rig.Aim.AimYaw - 90f) < 1e-3f,
                "보통 탄은 닿지 않는 캡슐 쪽을 노리지 않는다");

            rig.Gun.Skill = KnockbackSkill.Bomb;
            rig.Vm.UpdateAim(true, 0f, Vector2.zero);
            Assert.AreEqual(LOP.UI.KnockbackPadViewModel.AimKind.Aim, rig.Aim.Kind, "사거리 밖이라 고리 대신 그쪽 조준선");
            Assert.AreEqual(90f, rig.Aim.AimYaw, 1e-3f, "폭탄은 터짐이 닿는 캡슐 쪽을 노린다");
        }

        private static InputCommand Step(Rig rig)
        {
            rig.Input.Tick(rig.Clock.tick, 0.02f);
            var command = rig.Buffer.Current;
            rig.Clock.tick++;
            rig.Clock.elapsedTime += 0.02;
            return command;
        }

        [Test]
        public void Pad_SuperButtonFillsWithGauge_PressSendsSuperOnce()
        {
            Assert.AreEqual(0f, LOP.UI.KnockbackPadViewModel.SuperFill01Of(0), 1e-4f);
            Assert.AreEqual(0.34f, LOP.UI.KnockbackPadViewModel.SuperFill01Of(34), 1e-4f);
            Assert.AreEqual(1f, LOP.UI.KnockbackPadViewModel.SuperFill01Of(100), 1e-4f);
            Assert.AreEqual(1f, LOP.UI.KnockbackPadViewModel.SuperFill01Of(140), 1e-4f, "넘쳐도 1");

            //  게이지가 덜 찼으면 눌러도 안 간다(음성 대조)
            var half = Build(gauge: 50);
            Assert.AreEqual(0.5f, half.Vm.SuperFill01, 1e-4f);
            Assert.IsFalse(half.Vm.SuperReady);
            Assert.IsFalse(half.Vm.PressSuper());
            Assert.IsFalse(Step(half).Super, "덜 찬 게이지로는 보내지 않는다");

            //  가득이면 한 번만 간다
            var full = Build(gauge: 100);
            Assert.IsTrue(full.Vm.SuperReady);
            Assert.IsTrue(full.Vm.PressSuper());
            Assert.IsTrue(Step(full).Super, "누른 틱에 Super");
            Assert.IsFalse(Step(full).Super, "다음 틱엔 다시 안 간다");
        }

        [Test]
        public void Pad_SuperDoesNotSendWhileKnockedBack()
        {
            var rig = Build(gauge: 100);
            rig.Body.KnockbackEndTick = rig.Clock.tick + 20;
            Assert.IsFalse(rig.Vm.SuperReady);
            Assert.IsFalse(rig.Vm.PressSuper());
            Assert.IsFalse(Step(rig).Super);
        }

        [Test]
        public void Pad_TapAimsAtCapsuleWhenNoEnemyInRange()
        {
            var rig = Build(gauge: 0);
            rig.World.Capsules.Add(1, new Vector2(0f, 6f), 0);       // 앞쪽 6 m
            rig.World.Capsules.Add(2, new Vector2(9f, 0f), 0);       // 옆 9 m (더 멀다)
            Assert.IsTrue(rig.Vm.FireAuto(), "적이 없어도 캡슐이 사거리 안이면 쏜다");
            var command = Step(rig);
            Assert.IsTrue(command.Fire);
            Assert.AreEqual(0f, command.AimYaw, 1e-3f, "가장 가까운 캡슐(+z) 쪽");
        }

        [Test]
        public void Pad_TapWithNothingToAimFiresWhereIFace()
        {
            var rig = Build(gauge: 0);
            rig.World.Capsules.Add(1, new Vector2(0f, 6f), 0);
            rig.World.Capsules.SetBroken(1, 100);                     // 이미 깨졌다
            rig.World.Capsules.Add(2, new Vector2(0f, 40f), 0);       // 사거리 밖
            rig.Body.Owner.Get<GameFramework.World.Transform>().Rotation =
                System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY, Mathf.PI / 2f); // +x를 본다
            Assert.IsTrue(rig.Vm.FireAuto(), "브롤스타즈처럼 겨눌 것이 없어도 톡은 나간다");
            var command = Step(rig);
            Assert.IsTrue(command.Fire);
            Assert.AreEqual(90f, command.AimYaw, 1e-3f, "바라보는 쪽(+x)으로");
        }

        [Test]
        public void Pad_TapWithNothingToAimUsesLastMoveDirectionNotKnockbackSpin()
        {
            var rig = Build(gauge: 0);
            rig.Vm.Move(new Vector2(1f, 0f));                         // 오른쪽(+x)으로 걷다가
            rig.Vm.Move(Vector2.zero);                                // 멈췄고
            rig.Body.Owner.Get<GameFramework.World.Transform>().Rotation =
                System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY, -Mathf.PI / 2f); // 맞아서 몸이 −x로 돌았다
            Assert.IsTrue(rig.Vm.FireAuto());
            Assert.AreEqual(90f, Step(rig).AimYaw, 1e-3f, "마지막으로 민 이동 방향(+x)으로 — 날아간 쪽이 아니라");
        }

        [Test]
        public void Pad_AimShowsLineWhenTapWouldFireWithoutTarget()
        {
            var rig = Build(gauge: 0);
            rig.Vm.Move(new Vector2(1f, 0f));
            rig.Vm.UpdateAim(true, 0f, Vector2.zero);
            Assert.AreEqual(LOP.UI.KnockbackPadViewModel.AimKind.Aim, rig.Aim.Kind, "놓으면 쏘니 쏠 쪽을 보여 준다");
            Assert.AreEqual(90f, rig.Aim.AimYaw, 1e-3f);
        }

        [Test]
        public void Pad_TapPrefersEnemyInRange()
        {
            var me = Vector2.zero;
            var enemies = new System.Collections.Generic.List<Vector2> { new Vector2(8f, 0f) };
            var capsules = new System.Collections.Generic.List<Vector2> { new Vector2(0f, 3f) };
            var target = LOP.UI.KnockbackPadViewModel.AutoAimTarget(me, enemies, null, 0, capsules, 15f, 15f);
            Assert.AreEqual(new Vector2(8f, 0f), target.Value, "가까운 캡슐보다 적이 먼저");

            var far = new System.Collections.Generic.List<Vector2> { new Vector2(30f, 0f) };
            var capsuleFirst = LOP.UI.KnockbackPadViewModel.AutoAimTarget(me, far, null, 0, capsules, 15f, 15f);
            Assert.AreEqual(new Vector2(0f, 3f), capsuleFirst.Value, "사거리 밖 적보다 사거리 안 캡슐이 먼저");
            var noCapsule = new System.Collections.Generic.List<Vector2>();
            var stillEnemy = LOP.UI.KnockbackPadViewModel.AutoAimTarget(me, far, null, 0, noCapsule, 15f, 15f);
            Assert.AreEqual(new Vector2(30f, 0f), stillEnemy.Value, "캡슐이 없으면 브롤스타즈처럼 사거리 밖이어도 가장 가까운 적");

            var mixed = new System.Collections.Generic.List<Vector2> { new Vector2(30f, 0f), new Vector2(-12f, 0f) };
            Assert.AreEqual(new Vector2(-12f, 0f), LOP.UI.KnockbackPadViewModel.AutoAimTarget(me, mixed, null, 0, capsules, 15f, 15f).Value,
                "사거리 안 적이 하나라도 있으면 캡슐보다 먼저");

            var mateNear = new System.Collections.Generic.List<Vector2> { new Vector2(2f, 0f), new Vector2(30f, 0f) };
            var teams = new System.Collections.Generic.List<int> { 1, 2 };
            Assert.AreEqual(new Vector2(0f, 3f), LOP.UI.KnockbackPadViewModel.AutoAimTarget(me, mateNear, teams, 1, capsules, 15f, 15f).Value,
                "사거리 안의 우리 팀은 적으로 치지 않는다");

            var none = new System.Collections.Generic.List<Vector2>();
            Assert.AreEqual(new Vector2(0f, 3f), LOP.UI.KnockbackPadViewModel.AutoAimTarget(me, none, null, 0, capsules, 15f, 15f).Value, "적이 없으면 캡슐");
            Assert.IsNull(LOP.UI.KnockbackPadViewModel.AutoAimTarget(me, none, null, 0, new System.Collections.Generic.List<Vector2> { new Vector2(0f, 40f) }, 15f, 15f), "사거리 밖 캡슐은 안 고른다");
        }

        [Test]
        public void Pad_AutoAimReachIsWhereTheShotStillTouches()
        {
            // 총구 0.7 + 탄 사거리 13 + 탄 반지름 0.28 + 몸 반지름 0.6 = 가운데가 14.58 m까지인 적만 탄이 닿는다.
            Assert.AreEqual(14.58f, LOP.UI.KnockbackPadViewModel.AutoAimReach(13f, 0.6f, 0.28f), 1e-4f);
            Assert.AreEqual(17.58f, LOP.UI.KnockbackPadViewModel.AutoAimReach(16f, 0.6f, 0.28f), 1e-4f, "사거리 아이템만큼 늘어난다");
        }

        [Test]
        public void Pad_BombReachIncludesTheBlastAtRangeEnd()
        {
            // 폭탄은 못 맞혀도 사거리 끝에서 터져 반경 2.5 m 안의 몸을 날리고, 반경 + 캡슐 반지름 안의 캡슐을 깬다.
            Assert.AreEqual(16.2f, LOP.UI.KnockbackPadViewModel.AutoAimReach(13f, 0.6f, 0.28f, 2.5f), 1e-4f, "적: 총구 + 사거리 + 터짐 반경");
            Assert.AreEqual(16.75f, LOP.UI.KnockbackPadViewModel.AutoAimReach(13f, 0.55f, 0.28f, 2.5f + 0.55f), 1e-4f, "캡슐: 총구 + 사거리 + 터짐 반경 + 캡슐 반지름");
            Assert.AreEqual(14.58f, LOP.UI.KnockbackPadViewModel.AutoAimReach(13f, 0.6f, 0.28f, 0f), 1e-4f, "보통 탄은 터짐이 없다");
        }

        [Test]
        public void Pad_TapSkipsEnemyTheShotCannotReach()
        {
            var me = Vector2.zero;
            var capsules = new System.Collections.Generic.List<Vector2> { new Vector2(0f, 2f) };
            float enemyReach = LOP.UI.KnockbackPadViewModel.AutoAimReach(13f, 0.6f, 0.28f);
            float capsuleReach = LOP.UI.KnockbackPadViewModel.AutoAimReach(13f, 0.55f, 0.28f);

            var unreachable = new System.Collections.Generic.List<Vector2> { new Vector2(14.8f, 0f) };
            Assert.AreEqual(new Vector2(0f, 2f),
                LOP.UI.KnockbackPadViewModel.AutoAimTarget(me, unreachable, null, 0, capsules, enemyReach, capsuleReach).Value,
                "탄이 닿지 않는 14.8 m 적보다 2 m 캡슐");

            var reachable = new System.Collections.Generic.List<Vector2> { new Vector2(14.3f, 0f) };
            Assert.AreEqual(new Vector2(14.3f, 0f),
                LOP.UI.KnockbackPadViewModel.AutoAimTarget(me, reachable, null, 0, capsules, enemyReach, capsuleReach).Value,
                "총구에서 나간 탄이 몸 가장자리에 닿는 14.3 m 적은 캡슐보다 먼저");
        }

        [Test]
        public void Pad_AimLineRangeFollowsMyLoadout()
        {
            var rig = Build(gauge: 0);
            float baseRange = rig.Vm.MyShotRange();
            rig.Loadout.RangeLevel = 2;
            Assert.AreEqual(baseRange + 2f * KnockbackServerCorrectionHandlerTests.Config.RangePerLevel, rig.Vm.MyShotRange(), 1e-4f);
            Assert.Greater(rig.Vm.MyShotRange(), baseRange);
        }
    }
}
