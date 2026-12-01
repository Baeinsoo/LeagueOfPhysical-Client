using System.Collections.Generic;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>삼색 그랩 HUD 화면. 입력을 막지 않는다(전부 picking-mode Ignore). 값은 ViewModel이 매 프레임 계산한다.</summary>
    public class TriGrabHudView : UIView
    {
        private readonly TriGrabHudViewModel viewModel;

        private VisualElement ruleBox;
        private Label ruleText;
        private VisualElement lurePic;
        private int shownLurePic = -2;
        private Label roundText;
        private Label prepTitle;
        private VisualElement prepBox;
        private VisualElement toastBox;
        private Label toast;
        private Label toastSub;
        private VisualElement timeBar;
        private VisualElement timeFill;
        private VisualElement scoreboard;
        private readonly List<(VisualElement row, VisualElement dot, Label name, Label place, Label score)> rowElements =
            new List<(VisualElement, VisualElement, Label, Label, Label)>();
        private IVisualElementScheduledItem tick;
        private bool disposed;

        public TriGrabHudView(TriGrabHudViewModel viewModel)
        {
            this.viewModel = viewModel;
        }

        public override UILayer Layer => UILayer.Window;

        public override void OnOpen()
        {
            base.OnOpen();
            ruleBox = Root.Q<VisualElement>("rule-box");
            ruleText = Root.Q<Label>("rule-text");
            lurePic = Root.Q<VisualElement>("lure-pic");
            roundText = Root.Q<Label>("round-text");
            prepBox = Root.Q<VisualElement>("prep-box");
            prepTitle = Root.Q<Label>("prep-title");
            toastBox = Root.Q<VisualElement>("toast-box");
            toast = Root.Q<Label>("toast-text");
            toastSub = Root.Q<Label>("toast-sub");
            timeBar = Root.Q<VisualElement>("time-bar");
            timeFill = Root.Q<VisualElement>("time-fill");
            scoreboard = Root.Q<VisualElement>("scoreboard");
            tick = Root.schedule.Execute(_ => Refresh()).Every(0);
        }

        private void Refresh()
        {
            viewModel.Tick();
            bool on = viewModel.Received && viewModel.RuleText.Length > 0;
            ruleBox.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (!on) return;

            if (ruleText.text != viewModel.RuleText) ruleText.text = viewModel.RuleText;
            if (lurePic != null && viewModel.LurePic != shownLurePic)
            {
                shownLurePic = viewModel.LurePic;
                var tex = TriGrabCritters.LoadTexture(shownLurePic);
                lurePic.style.display = tex != null ? DisplayStyle.Flex : DisplayStyle.None;
                lurePic.style.backgroundImage = tex != null ? new StyleBackground(tex) : new StyleBackground(StyleKeyword.None);
            }
            if (roundText.text != viewModel.RoundText) roundText.text = viewModel.RoundText;

            float left = viewModel.TimeFraction;
            timeBar.style.display = left >= 0f ? DisplayStyle.Flex : DisplayStyle.None;
            if (left >= 0f)
            {
                timeFill.style.width = Length.Percent(left * 100f);
                timeFill.EnableInClassList("time-fill--low", left < TriGrabHudViewModel.TimeLowFraction);
            }

            bool prep = viewModel.PrepTitle.Length > 0;
            prepBox.style.display = prep ? DisplayStyle.Flex : DisplayStyle.None;
            if (prep) prepTitle.text = viewModel.PrepTitle;

            bool hasToast = viewModel.ToastText.Length > 0;
            toastBox.style.display = hasToast ? DisplayStyle.Flex : DisplayStyle.None;
            if (hasToast)
            {
                toast.text = viewModel.ToastText;
                toast.style.color = viewModel.ToastColor;
                bool sub = viewModel.ToastSub.Length > 0;
                toastSub.style.display = sub ? DisplayStyle.Flex : DisplayStyle.None;
                if (sub) toastSub.text = viewModel.ToastSub;
            }

            RefreshScoreboard();
        }

        private void RefreshScoreboard()
        {
            var rows = viewModel.Rows;
            while (rowElements.Count < rows.Count)
            {
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("score-row");
                var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                dot.AddToClassList("score-dot");
                var name = new Label { pickingMode = PickingMode.Ignore };
                name.AddToClassList("score-name");
                var place = new Label { pickingMode = PickingMode.Ignore };
                place.AddToClassList("score-place");
                var score = new Label { pickingMode = PickingMode.Ignore };
                score.AddToClassList("score-value");
                row.Add(dot);
                row.Add(name);
                row.Add(place);
                row.Add(score);
                scoreboard.Add(row);
                rowElements.Add((row, dot, name, place, score));
            }
            for (int i = 0; i < rowElements.Count; i++)
            {
                var e = rowElements[i];
                bool shown = i < rows.Count;
                e.row.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (!shown) continue;
                var r = rows[i];
                e.dot.style.backgroundColor = r.Seat;
                if (e.name.text != r.Name) e.name.text = r.Name;
                e.name.style.color = r.Seat;
                if (e.place.text != r.Place) e.place.text = r.Place;
                if (e.score.text != r.Score) e.score.text = r.Score;
                e.row.EnableInClassList("score-row--mine", r.Mine);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (!disposed)
            {
                disposed = true;
                if (disposing)
                {
                    tick?.Pause();
                    viewModel.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }
}
