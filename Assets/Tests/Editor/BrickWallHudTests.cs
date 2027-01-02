using LOP.TriGrab;
using LOP.TriGrab.Brick;
using LOP.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    /// <summary>장독 와장창 HUD — 콤보·도움 글·순위·입장·키.</summary>
    public class BrickWallHudTests
    {
        private sealed class Store : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; } = "me";
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private const double Dt = BrickConfig.TickSeconds;

        private static BrickWallClientState Live(out BrickPlayer me)
        {
            var state = new BrickWallClientState(new Store());
            var m = new BrickMatch(42);
            m.AddPlayer("me");
            m.AddPlayer("other");
            m.Start(0);
            state.Apply(BrickWallWire.ToWire(m, 1));
            me = state.Me;
            return state;
        }

        private static BrickWallHudViewModel Hud(BrickWallClientState state, System.Func<double> tick) =>
            new BrickWallHudViewModel(state, null, null, null, null, null, null, null) { TickOverride = tick };

        [Test]
        public void 답_색은_여덟이고_이름과_색이_모두_다르다()
        {
            const int n = BrickConfig.ColorCount + BrickConfig.RareColorCount;
            var names = new System.Collections.Generic.HashSet<string>();
            var colors = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; i < n; i++)
            {
                names.Add(BrickJarInk.Name(i));
                colors.Add(BrickJarInk.Html(i));
                StringAssert.Contains(BrickJarInk.Name(i), BrickWallHudViewModel.StunText(i));
                StringAssert.Contains(BrickJarInk.Html(i), BrickWallHudViewModel.StunText(i));
            }
            Assert.AreEqual((n, n), (names.Count, colors.Count));
            Assert.AreEqual("분홍", BrickJarInk.Name(n - 1));
        }

        [Test]
        public void 콤보는_둘부터_뜨고_식으면_깨져_떨어지고_서버가_아직_안_알려도_사라진다()
        {
            var state = Live(out var me);
            double tick = 10;
            var vm = Hud(state, () => tick);
            me.Combo = 1;
            vm.Tick(1f);
            Assert.AreEqual(0, vm.Combo, "하나는 안 띄운다");
            me.Combo = 5;
            me.Idx = 5;
            me.FuseUntilTick = 100;
            vm.Tick(1.1f);
            Assert.AreEqual(5, vm.Combo);
            Assert.Greater(vm.ComboScale, 1f, "오르면 튄다");
            float early = vm.ComboFuse;
            tick = 60;
            vm.Tick(2f);
            Assert.Less(vm.ComboFuse, early, "막대가 준다");
            Assert.AreEqual(0, vm.LostCombo, "아직 안 끊겼다");
            tick = 101;
            vm.Tick(3f);
            Assert.AreEqual(5, me.Combo, "준비: 상태의 콤보는 그대로");
            Assert.AreEqual(0, vm.Combo, "식었다");
            Assert.AreEqual(5, vm.LostCombo, "떨어지는 숫자");
            vm.Tick(3f + BrickWallHudViewModel.LostSeconds + 0.01f);
            Assert.AreEqual(0, vm.LostCombo, "다 떨어지면 없다");
            vm.Dispose();
        }

        [Test]
        public void 콤보_뚜껑의_금은_쾅_하는_순간에_하나씩_늘고_식기_직전에_달아오른다()
        {
            var state = Live(out var me);
            double tick = 10;
            var vm = Hud(state, () => tick);
            me.Combo = 4;
            me.Idx = 4;
            me.FuseUntilTick = 100;
            vm.Tick(1f);
            Assert.AreEqual((0, 0f), (vm.ComboCracks, vm.ComboHeat));
            me.Combo = 5;
            me.Megas = 1;
            vm.Tick(2f);
            Assert.AreEqual(0, vm.ComboCracks, "망치가 닿아 터지기 전");
            vm.Tick(2f + BrickJarTiming.BoomAt(1) + 0.01f);
            Assert.AreEqual(1, vm.ComboCracks);
            Assert.Greater(vm.ComboSlam, 0.5f);
            me.Combo = 58;
            vm.Tick(3f);
            Assert.AreEqual(3, vm.ComboCracks, "셋에서 멈춘다 — 뚜껑이 끝없이 커지지 않는다");
            me.Combo = 5;
            tick = 95;
            vm.Tick(4f);
            Assert.Greater(vm.ComboHeat, 0.5f);
            tick = 101;
            vm.Tick(5f);
            Assert.AreEqual((0, 0f), (vm.ComboCracks, vm.ComboHeat), "끊겼다");
            vm.Dispose();
        }

        [Test]
        public void 기절하면_방금_틀린_문제의_색을_그_색으로_알려_주고_길면_한마디_더()
        {
            var state = Live(out var me);
            var vm = Hud(state, () => 12);
            vm.Tick(1f);
            Assert.AreEqual("", vm.HelpText, "양성 대조: 평소엔 없다");
            var missed = state.Match.Sequence.At(0, 0);
            Assert.AreEqual(BrickStrikeResult.Miss, BrickMatch.ApplyStrike(state.Match.Sequence, me, 1 - missed.Answer, 11, 11));
            vm.Tick(1.1f);
            StringAssert.Contains(BrickJarInk.Name(missed.Ink), vm.HelpText);
            StringAssert.Contains(BrickJarInk.Html(missed.Ink), vm.HelpText);
            bool first = vm.HelpExtra.Length > 0;
            Assert.AreEqual(BrickJarRead.IsLongStun(me), first);

            //  풀리자마자 또 틀리면 길게 기절한다.
            long again = me.StunUntilTick;
            var next = state.Match.Sequence.At(0, me.MissHere);
            Assert.AreEqual(BrickStrikeResult.Miss, BrickMatch.ApplyStrike(state.Match.Sequence, me, 1 - next.Answer, again, again));
            Assert.IsTrue(BrickJarRead.IsLongStun(me), "준비: 긴 기절");
            vm.TickOverride = () => again + 1;
            vm.Tick(2f);
            StringAssert.Contains(BrickJarInk.Name(next.Ink), vm.HelpText, "방금 틀린 문제의 색이지 새 문제의 색이 아니다");
            Assert.AreEqual(BrickWallHudViewModel.LongStunText, vm.HelpExtra);
            vm.TickOverride = () => me.StunUntilTick;
            vm.Tick(4f);
            Assert.AreEqual("", vm.HelpText, "풀리면 거둔다");
            vm.Dispose();
        }

        [Test]
        public void 큰_장독_앞에서_2_4초_가만히_있으면_마구_누르세요()
        {
            var state = Live(out var me);
            me.Idx = 20;
            me.LastTick = 100;
            double tick = 100 + 2.3 / Dt;
            var vm = Hud(state, () => tick);
            vm.Tick(1f);
            Assert.IsTrue(vm.BigFront, "준비: 큰 장독");
            Assert.AreEqual("", vm.HelpText);
            tick = 100 + 2.5 / Dt;
            vm.Tick(1.2f);
            Assert.AreEqual(BrickWallHudViewModel.MashText, vm.HelpText);
            me.LastTick = (long)tick;
            vm.Tick(1.3f);
            Assert.AreEqual("", vm.HelpText, "한 번 누르면 거둔다");
            me.Idx = 19;
            tick += 10 / Dt;
            vm.Tick(9f);
            Assert.AreEqual("", vm.HelpText, "보통 장독 앞에선 안 뜬다");
            vm.Dispose();
        }

        [Test]
        public void 문제_번호는_층이나_틀린_횟수가_바뀌면_달라진다()
        {
            var state = Live(out var me);
            var vm = Hud(state, () => 10);
            int a = vm.Question;
            me.Miss = me.MissHere = 1;
            int b = vm.Question;
            me.Miss = me.MissHere = 0;
            me.Idx = me.Hits = 1;
            Assert.AreNotEqual(a, b);
            Assert.AreNotEqual(a, vm.Question);
            Assert.AreNotEqual(b, vm.Question);
            vm.Dispose();
        }

        [Test]
        public void 남은_큰_장독_연타는_작은_장독을_누른_것이_아니지만_그_손가락으로_밀면_답한다()
        {
            var state = Live(out var me);
            var vm = Hud(state, () => 10);
            vm.JarAtOverride = _ => 1;
            var touch = new BrickJarTouch();
            var screen = new Vector2(1000f, 500f);
            var at = new Vector2(700f, 250f);
            me.Idx = 20;
            vm.PressJar(at, 5f);
            me.Idx = 21;
            Assert.AreEqual(-1, touch.Down(1, at, 5.15f, screen, vm.Question, vm.BigFront, vm.PressJar(at, 5.15f)));
            Assert.AreEqual(-1, touch.Hold(5.4f, screen, vm.Question), "누르고 있어도 답이 아니다");
            Assert.AreEqual(0, touch.Move(1, at + Vector2.left * 100f, 5.9f, screen, vm.Question), "밀면 답");
            Assert.AreEqual(1, vm.PressJar(at, 6f), "쉬었다 누른 것은 답");
            vm.Dispose();
        }

        [Test]
        public void 키보드로도_남은_연타는_답이_아니다()
        {
            var state = Live(out var me);
            int sent = 0;
            long tick = 100;
            var input = new BrickWallSwipeInput(() => tick++, _ => sent++, _ => true);
            var vm = new BrickWallHudViewModel(state, null, null, input, null, null, null, null) { TickOverride = () => 10 };
            me.Idx = 20;
            vm.PressKey(0, 5f);
            Assert.AreEqual(1, sent);
            me.Idx = 21;
            vm.PressKey(0, 5.15f);
            Assert.AreEqual(1, sent, "연타가 이어지는 중");
            vm.PressKey(0, 5.8f);
            Assert.AreEqual(2, sent, "쉬었다 누른 것은 답");
            vm.Dispose();
        }

        [TestCase(Key.LeftArrow, 0)] [TestCase(Key.A, 0)] [TestCase(Key.RightArrow, 1)] [TestCase(Key.D, 1)] [TestCase(Key.Q, -1)]
        public void 키는_좌우_둘(Key key, int expected) => Assert.AreEqual(expected, BrickWallHudViewModel.KeyDir(key));

        [Test]
        public void 이름표_글은_완주_선두_표시와_남은_수()
        {
            Assert.AreEqual("완주 가 0", BrickWallHudViewModel.TagText("가", 0, true, true));
            Assert.AreEqual("선두 나 12", BrickWallHudViewModel.TagText("나", 12, false, true));
            Assert.AreEqual("다 30", BrickWallHudViewModel.TagText("다", 30, false, false));
        }

        [Test]
        public void 치기_영역은_자기_자신이_눌렸을_때만_받는다_나가기_버튼은_가로채지_않는다()
        {
            var root = new UnityEngine.UIElements.VisualElement();
            var leave = new UnityEngine.UIElements.Button();
            var inner = new UnityEngine.UIElements.VisualElement();
            leave.Add(inner);
            root.Add(leave);
            Assert.IsTrue(BrickWallHudView.AcceptsPointerDown(root, root));
            Assert.IsFalse(BrickWallHudView.AcceptsPointerDown(leave, root), "버튼 누름은 버튼이 받는다");
            Assert.IsFalse(BrickWallHudView.AcceptsPointerDown(inner, root), "버튼 안쪽도");
        }

        [Test]
        public void 진행_막대는_깬_수_나누기_전체()
        {
            Assert.AreEqual(0.25f, BrickWallHudViewModel.Progress(10, 40), 1e-5f);
            Assert.AreEqual(0f, BrickWallHudViewModel.Progress(0, 40));
            Assert.AreEqual(0f, BrickWallHudViewModel.Progress(3, 0), "전체가 0이면 0");
            Assert.AreEqual(1f, BrickWallHudViewModel.Progress(45, 40), "넘쳐도 1");
        }

        [Test]
        public void 순위표는_남은_수_적은_순_같으면_먼저_끝낸_순_그래도_같으면_자리()
        {
            var a = new BrickPlayer { EntityId = "a", Seat = 2 };
            var b = new BrickPlayer { EntityId = "b", Seat = 0 };
            var c = new BrickPlayer { EntityId = "c", Seat = 1 };
            a.Idx = 3; b.Idx = 3; c.Idx = 4;
            var list = new System.Collections.Generic.List<BrickPlayer> { a, b, c };
            list.Sort(BrickWallHudViewModel.CompareRank);
            Assert.AreEqual("c", list[0].EntityId, "남은 1");
            Assert.AreEqual("b", list[1].EntityId, "남은 2 같으면 자리 0이 먼저");
            Assert.AreEqual("a", list[2].EntityId);
            a.Idx = 5; a.DoneTick = 100; b.Idx = 5; b.DoneTick = 50;
            list.Sort(BrickWallHudViewModel.CompareRank);
            Assert.AreEqual("b", list[0].EntityId, "둘 다 끝냈으면 먼저 끝낸 쪽");
            Assert.AreEqual("a", list[1].EntityId);
        }

        [Test]
        public void 카운트다운_문구는_3_2_1_쾅()
        {
            Assert.AreEqual("3", BrickWallHudViewModel.CountLabel(new CountdownFrame(CountdownKind.Number, 3, 0.1)));
            Assert.AreEqual("2", BrickWallHudViewModel.CountLabel(new CountdownFrame(CountdownKind.Number, 2, 0.1)));
            Assert.AreEqual("1", BrickWallHudViewModel.CountLabel(new CountdownFrame(CountdownKind.Number, 1, 0.1)));
            Assert.AreEqual("쾅!", BrickWallHudViewModel.CountLabel(new CountdownFrame(CountdownKind.Go, 0, 0.1)));
            Assert.AreEqual("", BrickWallHudViewModel.CountLabel(new CountdownFrame(CountdownKind.Go, 0, 0.6)), "0.5초 뒤엔 사라진다");
            Assert.AreEqual("", BrickWallHudViewModel.CountLabel(new CountdownFrame(CountdownKind.Waiting, 0, 0)));
            Assert.AreEqual("", BrickWallHudViewModel.CountLabel(new CountdownFrame(CountdownKind.Hidden, 0, 2)));
        }

        [Test]
        public void HUD에_판_넷과_번개_글자가_없고_입장_제목_예시_이름표_자리가_있다()
        {
            var tree = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/BrickWallHud/BrickWallHud.uxml").Instantiate();
            foreach (var here in new[] { "combo-box", "combo-lid", "combo-word", "combo-lost", "help", "lesson-image", "intro-chips" }) Assert.IsNotNull(tree.Q(here), here);
            foreach (var gone in new[] { "panel-0", "panel-arrow-0", "hint", "zap-toast", "tier-line", "why-card" }) Assert.IsNull(tree.Q(gone), gone);
            foreach (var label in tree.Query<Label>().ToList())
                Assert.IsFalse(label.text.Contains("벽돌") || label.text.Contains("허물"), label.name + " " + label.text);
            Assert.AreEqual("장독 와장창", tree.Q<Label>("intro-title").text);
            Assert.AreEqual("선수 입장", tree.Q<Label>("intro-sub").text);
            StringAssert.Contains("색</color>을 치세요!", tree.Q<Label>("lesson-text").text);
        }

        [Test]
        public void 입장_중엔_자리_순서_이름표에_내_것은_나이고_판이_열리면_입장이_없다()
        {
            var state = new BrickWallClientState(new Store(), () => long.MaxValue);
            var m = new BrickMatch(42, 40);
            m.AddPlayer("p0");
            m.AddPlayer("me");
            m.AddPlayer("p2");
            state.Apply(BrickWallWire.ToWire(m, 1));
            var vm = new BrickWallHudViewModel(state, null, null, null, null, null, null, null);
            try
            {
                vm.Tick(1f);
                Assert.IsTrue(vm.IntroActive, "판이 열리기 전 — 입장");
                Assert.AreEqual(3, vm.IntroChips.Count);
                Assert.AreEqual("1P", vm.IntroChips[0].Text);
                Assert.AreEqual(BrickWallHudViewModel.IntroMe, vm.IntroChips[1].Text);
                Assert.IsTrue(vm.IntroChips[1].Mine);
                Assert.IsFalse(vm.IntroChips[0].Mine);
                Assert.AreEqual("3P", vm.IntroChips[2].Text);

                m.Start(0);
                state.Apply(BrickWallWire.ToWire(m, 2));
                vm.Tick(2f);
                Assert.IsFalse(vm.IntroActive, "판이 열렸다 — 입장 없음");
                Assert.AreEqual(0, vm.IntroChips.Count);
            }
            finally
            {
                vm.Dispose();
            }
        }

        [Test]
        public void 모달이_떠_있으면_키보드_치기를_안_받는다()
        {
            System.Func<Key, bool> aPressed = k => k == Key.A;
            Assert.GreaterOrEqual(BrickWallHudViewModel.PickKey(aPressed, false), 0, "양성 대조 — 모달이 없으면 키가 먹는다");
            Assert.AreEqual(-1, BrickWallHudViewModel.PickKey(aPressed, true));
        }

        [Test]
        public void 점수판과_알림은_공용_틀_위에_있고_틀은_누르기를_가로채지_않는다()
        {
            var tree = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/BrickWallHud/BrickWallHud.uxml").Instantiate();
            foreach (var board in new[] { "stats", "rank-box", "notice", "help", "end-pill", "intro-sub-plate" })
            {
                var frame = tree.Q(board).Q<ScoreFrame>();
                Assert.IsNotNull(frame, board);
                Assert.AreEqual(PickingMode.Ignore, frame.pickingMode, board);
                Assert.AreEqual(0, frame.parent.IndexOf(frame), board + ": 틀은 글씨 뒤에 깔린다");
            }
            Assert.IsNotNull(tree.Q<JarIconElement>());
        }

        [TestCase(40f, 5.6f)]
        [TestCase(400f, 18f)]
        public void 점수판_틀은_높아져도_많이_눕지_않는다(float height, float lean) => Assert.AreEqual(lean, ScoreFrame.LeanOf(height), 1e-4f);

        [Test]
        public void 안_정한_요소에_불투명도_0을_원하면_실제로_쓴다_입장_제목은_처음부터_투명()
        {
            var e = new Label("x");
            BrickWallHudView.SetOpacity(e, 0f);
            Assert.AreNotEqual(StyleKeyword.Null, e.style.opacity.keyword, "인라인 값이 정해져야 USS 기본값(1)을 덮는다");
            Assert.AreEqual(0f, e.style.opacity.value, 1e-6f);

            var uss = System.IO.File.ReadAllText("Assets/UI/BrickWallHud/BrickWallHud.uss");
            foreach (var cls in new[] { ".intro-title", ".intro-sub" })
            {
                int at = uss.IndexOf(cls + " {", System.StringComparison.Ordinal);
                Assert.GreaterOrEqual(at, 0, cls);
                string block = uss.Substring(at, uss.IndexOf('}', at) - at);
                StringAssert.Contains("opacity: 0", block, cls + " 기본 투명");
            }
        }
    }
}
