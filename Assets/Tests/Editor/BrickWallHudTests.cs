using LOP.TriGrab;
using LOP.TriGrab.Brick;
using LOP.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    /// <summary>벽 허물기 HUD — 판 글자·색, 아무 데나, 기절 글, 키·쓸기·탭 해석.</summary>
    public class BrickWallHudTests
    {
        private static BrickMatch Match(out BrickPlayer me)
        {
            var m = new BrickMatch(42, 40);
            me = m.AddPlayer("me");
            m.AddPlayer("other");
            m.Start(0);
            return m;
        }

        [Test]
        public void 판_글자는_판_i의_색_이름이고_글씨_색은_판_3_i의_색()
        {
            var m = Match(out var me);
            var specs = BrickWallHudViewModel.PanelsFor(m, me);
            var cell = BrickWallHudViewModel.NextRuleCell(m, me);
            var p = m.Sequence.Layouts[cell.Layout];
            Assert.AreEqual(4, specs.Length);
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(TriGrabPalette.ColorName(p[i]), specs[i].Text, $"판 {i} 글자");
                Assert.AreEqual(TriGrabPalette.Ink(p[3 - i]), specs[i].TextColor, $"판 {i} 글씨 색");
                Assert.IsFalse(specs[i].Junk);
            }
        }

        [Test]
        public void 방해_벽돌이_맨_아래면_판_넷_모두_아무_데나()
        {
            var m = Match(out var me);
            BrickMatch.InsertJunk(me, 1);
            me.Idx = 1;
            Assert.IsTrue(me.Current.Junk, "준비: 지금 칸이 방해 벽돌");
            var specs = BrickWallHudViewModel.PanelsFor(m, me);
            foreach (var s in specs)
            {
                Assert.AreEqual("아무 데나", s.Text);
                Assert.IsTrue(s.Junk);
            }
            me.Idx = 2;
            Assert.AreNotEqual("아무 데나", BrickWallHudViewModel.PanelsFor(m, me)[0].Text, "양성 대조: 일반 벽돌이면 색 이름");
        }

        [Test]
        public void 방해_벽돌이_지금_칸이어도_판_배치는_다음_일반_벽돌_것()
        {
            var m = Match(out var me);
            BrickMatch.InsertJunk(me, 0);
            me.Idx = 1;
            var next = BrickWallHudViewModel.NextRuleCell(m, me);
            Assert.IsFalse(next.Junk);
            Assert.AreSame(me.Queue[2], next);
        }

        [Test]
        public void 기절_이유는_함정_벽돌일_때만_읽은_말과_보이는_색을_보인다()
        {
            var trap = new BrickCell { Congruent = false, Word = 0, Ink = 2 };
            Assert.AreEqual("읽은 말 빨강 · 보이는 색 파랑", BrickWallHudViewModel.WhyLine(trap));
            Assert.AreEqual("", BrickWallHudViewModel.WhyLine(new BrickCell { Congruent = true, Word = 1, Ink = 1 }));
            Assert.AreEqual("", BrickWallHudViewModel.WhyLine(new BrickCell { Junk = true }));
            Assert.AreEqual("", BrickWallHudViewModel.WhyLine(null));
            Assert.AreEqual("기절!", BrickWallHudViewModel.StunText);
        }

        [TestCase(Key.Q, 0)] [TestCase(Key.A, 1)] [TestCase(Key.E, 2)] [TestCase(Key.D, 3)]
        [TestCase(Key.Digit7, 0)] [TestCase(Key.Digit1, 1)] [TestCase(Key.Digit9, 2)] [TestCase(Key.Digit3, 3)]
        [TestCase(Key.Numpad7, 0)] [TestCase(Key.Numpad3, 3)]
        [TestCase(Key.W, -1)] [TestCase(Key.Space, -1)]
        public void 키_매핑(Key key, int expected)
        {
            Assert.AreEqual(expected, BrickWallHudViewModel.KeyDir(key));
        }

        [Test]
        public void 쓸기_키는_모두_방향이_있다()
        {
            foreach (var k in BrickWallHudViewModel.SwipeKeys) Assert.GreaterOrEqual(BrickWallHudViewModel.KeyDir(k), 0, k.ToString());
        }

        [TestCase(-30f, -30f, 0)]   // 화면 왼쪽 위(y는 아래가 +)
        [TestCase(-30f, 30f, 1)]
        [TestCase(30f, -30f, 2)]
        [TestCase(30f, 30f, 3)]
        public void 끌기_방향은_화면_모서리(float dx, float dy, int expected)
        {
            Assert.AreEqual(expected, BrickWallHudViewModel.SwipeDir(new Vector2(dx, dy), 1000f));
        }

        [Test]
        public void 끌기는_화면_폭의_4퍼센트를_넘어야_쓸기다()
        {
            Assert.AreEqual(-1, BrickWallHudViewModel.SwipeDir(new Vector2(20f, -20f), 1000f), "28 < 40");
            Assert.AreEqual(-1, BrickWallHudViewModel.SwipeDir(new Vector2(39f, 0f), 1000f), "39 < 40");
            Assert.AreEqual(2, BrickWallHudViewModel.SwipeDir(new Vector2(41f, -1f), 1000f));
        }

        [Test]
        public void 판_자리는_내_벽돌_양옆_폭의_0_285_높이의_뒤_0_12와_앞_0_05()
        {
            var c = BrickWallHudViewModel.PanelCenters(new Vector2(500f, 300f), 1000f, 600f);
            Assert.AreEqual(new Vector2(215f, 228f), c[0]);
            Assert.AreEqual(new Vector2(215f, 330f), c[1]);
            Assert.AreEqual(new Vector2(785f, 228f), c[2]);
            Assert.AreEqual(new Vector2(785f, 330f), c[3]);
        }

        [Test]
        public void 판을_짧게_누르면_그_판_방향_밖이면_없음()
        {
            var c = BrickWallHudViewModel.PanelCenters(new Vector2(500f, 300f), 1000f, 600f);
            for (int i = 0; i < 4; i++) Assert.AreEqual(i, BrickWallHudViewModel.PanelAt(c, c[i] + new Vector2(10f, -5f)));
            Assert.AreEqual(-1, BrickWallHudViewModel.PanelAt(c, new Vector2(500f, 300f)));
            Assert.AreEqual(-1, BrickWallHudViewModel.PanelAt(c, c[0] + new Vector2(95f, 0f)));
        }

        [Test]
        public void 이름표_글은_완주_선두_표시와_남은_수()
        {
            Assert.AreEqual("완주 가 0", BrickWallHudViewModel.TagText("가", 0, true, true));
            Assert.AreEqual("선두 나 12", BrickWallHudViewModel.TagText("나", 12, false, true));
            Assert.AreEqual("다 30", BrickWallHudViewModel.TagText("다", 30, false, false));
        }

        [Test]
        public void 쓸기_영역은_자기_자신이_눌렸을_때만_받는다_나가기_버튼은_가로채지_않는다()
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
        public void 쓸기_못_미친_끌기는_탭이라_판_위면_그_판_방향이고_드리프트_방향이_아니다()
        {
            var c = BrickWallHudViewModel.PanelCenters(new Vector2(500f, 300f), 1000f, 600f);
            //  20 px 끌림(옛 12 px 기준이면 쓸기) — 폭 1000의 4% = 40에 못 미친다.
            var drift = new Vector2(30f, -25f);
            Assert.AreEqual(-1, BrickWallHudViewModel.SwipeDir(drift, 1000f), "쓸기 아님");
            Assert.AreEqual(1, BrickWallHudViewModel.PanelAt(c, c[1] + drift * 0.3f), "판 위에서 뗐으니 그 판");
        }

        [Test]
        public void 판이_안_그려졌으면_낡은_자리로_탭을_받지_않는다()
        {
            var c = BrickWallHudViewModel.PanelCenters(new Vector2(500f, 300f), 1000f, 600f);
            Assert.AreEqual(2, BrickWallHudViewModel.PanelAt(c, c[2], true), "양성 대조");
            Assert.AreEqual(-1, BrickWallHudViewModel.PanelAt(c, c[2], false));
        }

        [Test]
        public void 판_버퍼_채우기는_같은_배치면_같은_글()
        {
            var m = Match(out var me);
            var a = BrickWallHudViewModel.PanelsFor(m, me);
            var b = BrickWallHudViewModel.PanelsFor(m, me);
            for (int i = 0; i < 4; i++) { Assert.AreEqual(a[i].Text, b[i].Text); Assert.AreEqual(a[i].TextColor, b[i].TextColor); }
        }

        // ---- 시안 v5 HUD ----

        [TestCase(0, 0.937f, 0.918f, 1f)] [TestCase(2, 0.937f, 0.918f, 1f)]
        [TestCase(3, 1f, 0.878f, 0.541f)] [TestCase(4, 1f, 0.878f, 0.541f)]
        [TestCase(5, 1f, 0.702f, 0.278f)] [TestCase(9, 1f, 0.702f, 0.278f)]
        [TestCase(10, 1f, 0.478f, 0.659f)] [TestCase(19, 1f, 0.478f, 0.659f)]
        [TestCase(20, 0.702f, 0.549f, 1f)] [TestCase(45, 0.702f, 0.549f, 1f)]
        public void 콤보_단계_색은_3_5_10_20에서_바뀐다(int combo, float r, float g, float b)
        {
            var c = BrickWallHudViewModel.TierColorOf(combo);
            Assert.AreEqual(r, c.r, 0.002f); Assert.AreEqual(g, c.g, 0.002f); Assert.AreEqual(b, c.b, 0.002f);
        }

        [Test]
        public void 콤보_단계_이름은_3_5_10_15_20_30과_30_넘어_10마다()
        {
            Assert.AreEqual("좋아!", BrickWallHudViewModel.ComboTierName(3));
            Assert.AreEqual("불붙었다!", BrickWallHudViewModel.ComboTierName(5));
            Assert.AreEqual("멈출 수 없다!", BrickWallHudViewModel.ComboTierName(10));
            Assert.AreEqual("벽 파괴자!", BrickWallHudViewModel.ComboTierName(15));
            Assert.AreEqual("전설!", BrickWallHudViewModel.ComboTierName(20));
            Assert.AreEqual("신화!", BrickWallHudViewModel.ComboTierName(30));
            Assert.AreEqual("멈추지 마!", BrickWallHudViewModel.ComboTierName(40));
            Assert.IsNull(BrickWallHudViewModel.ComboTierName(4));
            Assert.IsNull(BrickWallHudViewModel.ComboTierName(35));
            Assert.IsNull(BrickWallHudViewModel.ComboTierName(25));
        }

        [Test]
        public void 콤보_끊김은_3_이상에서_틀릴_때만()
        {
            Assert.IsFalse(BrickWallHudViewModel.ComboBroke(0));
            Assert.IsFalse(BrickWallHudViewModel.ComboBroke(2));
            Assert.IsTrue(BrickWallHudViewModel.ComboBroke(3), "양성 대조");
            Assert.IsTrue(BrickWallHudViewModel.ComboBroke(12));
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
            for (int i = 0; i < 5; i++) { a.Queue.Add(new BrickCell()); b.Queue.Add(new BrickCell()); c.Queue.Add(new BrickCell()); }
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
        public void 설명_카드_문구는_읽은_말과_보이는_색()
        {
            var trap = new BrickCell { Congruent = false, Word = 0, Ink = 2 };
            Assert.AreEqual("읽은 말 「빨강」 → 보이는 색 ● 파랑", BrickWallHudViewModel.WhyCardText(trap));
            Assert.AreEqual("", BrickWallHudViewModel.WhyCardText(new BrickCell { Congruent = true }));
            Assert.AreEqual("", BrickWallHudViewModel.WhyCardText(new BrickCell { Junk = true }));
            Assert.AreEqual("", BrickWallHudViewModel.WhyCardText(null));
        }

        [Test]
        public void 쓸기_안내는_카운트다운_중과_출발_뒤_5초_안_첫_쓸기_전만()
        {
            Assert.IsTrue(BrickWallHudViewModel.ShowHint(true, false, 0, false, 0f));
            Assert.IsTrue(BrickWallHudViewModel.ShowHint(false, true, 0, false, 4.9f));
            Assert.IsFalse(BrickWallHudViewModel.ShowHint(false, true, 0, false, 5f));
            Assert.IsFalse(BrickWallHudViewModel.ShowHint(false, true, 1, false, 1f), "한 번 쓸었으면 끈다");
            Assert.IsFalse(BrickWallHudViewModel.ShowHint(false, true, 0, true, 1f), "완주했으면 끈다");
        }

        [Test]
        public void 눌린_판_테두리는_0_22초_동안_맞음_초록_틀림_빨강()
        {
            var ok = BrickWallHudViewModel.PressBorder(0.1f, true);
            var bad = BrickWallHudViewModel.PressBorder(0.1f, false);
            Assert.IsTrue(ok.HasValue && bad.HasValue);
            Assert.Greater(ok.Value.g, ok.Value.r, "초록");
            Assert.Greater(bad.Value.r, bad.Value.g, "빨강");
            Assert.IsNull(BrickWallHudViewModel.PressBorder(0.22f, true));
            Assert.IsNull(BrickWallHudViewModel.PressBorder(99f, false));
            Assert.AreEqual(0.9f, BrickWallHudViewModel.PressScale(0f), 1e-5f);
            Assert.AreEqual(1f, BrickWallHudViewModel.PressScale(0.09f), 1e-5f);
        }

        [Test]
        public void HUD에_방해_게이지_경고_날아가는_상자가_없고_입장_제목과_이름표_자리가_있다()
        {
            var tree = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/BrickWallHud/BrickWallHud.uxml").Instantiate();
            Assert.IsNotNull(tree.Q("combo-box"), "양성 대조: 콤보 상자는 있다");
            foreach (var gone in new[] { "junk-cells", "junk-left-text", "warn-text", "flights" })
                Assert.IsNull(tree.Q(gone), gone);
            foreach (var label in tree.Query<Label>().ToList())
                Assert.IsFalse(label.text.Contains("방해"), label.name + " " + label.text);
            Assert.AreEqual("벽 허물기", tree.Q<Label>("intro-title").text);
            Assert.AreEqual("선수 입장", tree.Q<Label>("intro-sub").text);
            Assert.IsNotNull(tree.Q("intro-chips"));
        }

        private sealed class Store : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; } = "me";
            public string formerEntityId { get; set; }
            public void Clear() { }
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

        [TestCase(1920f)] [TestCase(2340f)] [TestCase(1728f)]
        public void 왼쪽_띠와_순위표는_판_넷과_가로로_안_겹친다(float panelWidth)
        {
            Assert.Greater(BrickWallHudViewModel.LeftColumnClearance(panelWidth), 0f, "왼쪽 띠 ↔ 왼쪽 판");
            Assert.Greater(BrickWallHudViewModel.RankClearance(panelWidth), 0f, "순위표 ↔ 오른쪽 판");
        }

        [Test]
        public void 폭이_너무_좁으면_겹침을_알아본다()
        {
            Assert.Less(BrickWallHudViewModel.LeftColumnClearance(900f), 0f, "음성 대조: 좁으면 겹침");
        }

        [Test]
        public void 모달이_떠_있으면_키보드_쓸기를_안_받는다()
        {
            System.Func<Key, bool> qPressed = k => k == Key.Q;
            Assert.GreaterOrEqual(BrickWallHudViewModel.PickKey(qPressed, false), 0, "양성 대조 — 모달이 없으면 키가 먹는다");
            Assert.AreEqual(-1, BrickWallHudViewModel.PickKey(qPressed, true));
        }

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
