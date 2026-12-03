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
        private VisualElement askBox;
        private Label askText;
        private VisualElement askPic;
        private VisualElement ruleRow;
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
            askBox = Root.Q<VisualElement>("ask-box");
            askText = Root.Q<Label>("ask-text");
            askPic = Root.Q<VisualElement>("ask-pic");
            ruleRow = Root.Q<VisualElement>("rule-row");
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
                askPic.style.display = lurePic.style.display;
                askPic.style.backgroundImage = lurePic.style.backgroundImage;
            }
            if (roundText.text != viewModel.RoundText) roundText.text = viewModel.RoundText;

            float left = viewModel.TimeFraction;
            timeBar.style.display = left >= 0f ? DisplayStyle.Flex : DisplayStyle.None;
            if (left >= 0f)
            {
                timeFill.style.width = Length.Percent(left * 100f);
                timeFill.EnableInClassList("time-fill--low", left < TriGrabHudViewModel.TimeLowFraction);
            }

            RefreshAsk();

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

        //  준비 동안은 가운데 큰 주문이 주인공이고, 위 띠의 주문 줄은 큰 주문이 날아가 사라진 뒤 이어받는다.
        private void RefreshAsk()
        {
            float progress = viewModel.AskProgress;
            bool ask = progress >= 0f;
            askBox.style.display = ask ? DisplayStyle.Flex : DisplayStyle.None;
            ruleRow.style.display = ask ? DisplayStyle.None : DisplayStyle.Flex;
            if (!ask) return;
            if (askText.text != viewModel.RuleText) askText.text = viewModel.RuleText;
            if (prepTitle.text != viewModel.PrepTitle) prepTitle.text = viewModel.PrepTitle;
            var (scale, opacity, rise) = TriGrabHudViewModel.AskPose(progress);
            askBox.style.scale = new Scale(new UnityEngine.Vector3(scale, scale, 1f));
            askBox.style.opacity = opacity;
            //  가운데(30%)에서 위 띠(약 6%)까지 올라간다.
            float lift = Root.layout.height * 0.24f * rise;
            askBox.style.translate = new Translate(0f, -(float.IsNaN(lift) ? 0f : lift));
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
