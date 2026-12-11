using System;
using LOP.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    /// <summary>정보 HUD 화면: 요소가 다 있고, 아래 엄지 입력면(FlapPad)을 막지 않으며, 창 목록에 올라 있다.</summary>
    public class RaceHudViewTests
    {
        private const string Uxml = "Assets/UI/RaceHud/RaceHud.uxml";

        private static readonly string[] Names =
        {
            "race-hud-root", "race-clock-plate", "race-clock", "race-progress", "race-progress-track",
            "race-progress-bands", "race-progress-marks", "race-progress-fill", "race-progress-goal", "race-progress-dots",
            "race-rank-plate", "race-rank", "race-rank-unit", "race-rank-total", "race-rank-delta",
            "race-banner", "race-banner-act", "race-banner-title", "race-banner-bar",
            "race-stretch", "race-stretch-text",
        };

        [Test]
        public void 요소가_다_있다()
        {
            var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Uxml).Instantiate();
            foreach (var name in Names)
            {
                Assert.IsNotNull(root.Q(name), name);
            }
        }

        [Test]
        public void 어떤_요소도_입력을_잡지_않는다()
        {
            //  이 창은 FlapPad 위에 열린다 — 하나라도 입력을 잡으면 그 자리를 눌러도 날갯짓이 안 나간다.
            var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Uxml).Instantiate();
            foreach (var name in Names)
            {
                Assert.AreEqual(PickingMode.Ignore, root.Q(name).pickingMode, name);
            }
        }

        [Test]
        public void 구간_띠는_내_진행_채움_아래에_깔린다()
        {
            //  UI Toolkit은 형제 순서대로 그린다 — 띠가 채움 뒤에 오면 내 진행 호박색을 막 색이 덮는다.
            var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Uxml).Instantiate();
            var track = root.Q("race-progress-track");

            //  IndexOf는 못 찾은 요소에도 예외 없이 -1을 돌려준다 — 둘 다 track의 자식인지 먼저 본다(아니면
            //  "앞에 있다"는 비교가 우연히 통과한다).
            Assert.AreSame(track, root.Q("race-progress-bands").parent);
            Assert.AreSame(track, root.Q("race-progress-fill").parent);
            Assert.Less(track.IndexOf(root.Q("race-progress-bands")), track.IndexOf(root.Q("race-progress-fill")));
        }

        [Test]
        public void 창_목록에_정보_HUD가_있다()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<UIViewCatalog>("Assets/UI/UIViewCatalog.asset");
            Assert.IsTrue(catalog.TryGet(nameof(RaceHudView), out var entry));
            Assert.IsNotNull(entry.uxml);
            Assert.IsNotNull(entry.uss);
        }

        private sealed class FakeSource : IRaceHudSource
        {
            public Action<RaceHudFrame> Next;
            public void Fill(RaceHudFrame frame) => Next?.Invoke(frame);
        }

        private static (RaceHudView view, VisualElement root) Open(Action<RaceHudFrame> fill)
        {
            var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Uxml).Instantiate();
            var view = new RaceHudView(new RaceHudViewModel(new FakeSource { Next = fill }, new FakeFlappyAudio()));
            view.Initialize(root);
            view.OnOpen();
            view.Redraw();
            return (view, root);
        }

        private static void Course(RaceHudFrame f, bool vertical)
        {
            f.MyId = "me";
            f.StartTick = 100;
            f.SecondsPerTick = 0.02d;
            f.NowSeconds = 5d;
            f.StartX = 0f;
            f.FinishX = 100f;
            f.HasCourse = true;
            f.Vertical = vertical;
            f.Birds.Add(new RaceBirdSample("me", 0, 40f));
            if (vertical) { f.Marks.Add(25f); }
        }

        [Test]
        public void Vertical_AddsClass_AndUsesTop()
        {
            var (view, root) = Open(f => Course(f, true));
            var hud = root.Q("race-hud-root");
            var dot = root.Q("race-progress-dots")[0];
            var mark = root.Q("race-progress-marks")[0];

            Assert.IsTrue(hud.ClassListContains("race-hud--vertical"));
            Assert.AreEqual(StyleKeyword.Null, dot.style.left.keyword);
            Assert.AreEqual(40f, dot.style.top.value.value, 1e-3f);
            Assert.AreEqual(LengthUnit.Percent, dot.style.top.value.unit);
            Assert.AreEqual(25f, mark.style.top.value.value, 1e-3f);
            Assert.AreEqual(StyleKeyword.Null, mark.style.left.keyword);
            Assert.AreEqual(40f, root.Q("race-progress-fill").style.height.value.value, 1e-3f);
            Assert.AreEqual(StyleKeyword.Null, root.Q("race-progress-fill").style.width.keyword);
            view.Dispose();
        }

        [Test]
        public void Horizontal_Unchanged()
        {
            var (view, root) = Open(f => Course(f, false));
            var dot = root.Q("race-progress-dots")[0];

            Assert.IsFalse(root.Q("race-hud-root").ClassListContains("race-hud--vertical"));
            Assert.AreEqual(40f, dot.style.left.value.value, 1e-3f);
            Assert.AreEqual(StyleKeyword.Null, dot.style.top.keyword);
            Assert.AreEqual(40f, root.Q("race-progress-fill").style.width.value.value, 1e-3f);
            Assert.AreEqual(0, root.Q("race-progress-marks").childCount);
            view.Dispose();
        }

        [Test]
        public void FlippingOrientation_LeavesNoInlineTop()
        {
            bool vertical = true;
            var (view, root) = Open(f => Course(f, vertical));
            var dot = root.Q("race-progress-dots")[0];
            Assert.AreEqual(LengthUnit.Percent, dot.style.top.value.unit);

            vertical = false;
            view.Redraw();

            Assert.AreEqual(StyleKeyword.Null, dot.style.top.keyword);
            Assert.AreEqual(40f, dot.style.left.value.value, 1e-3f);
            view.Dispose();
        }
    }
}
