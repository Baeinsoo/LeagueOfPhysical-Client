using LOP.TriGrab;
using LOP.TriGrab.Brick;
using LOP.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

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
    }
}
