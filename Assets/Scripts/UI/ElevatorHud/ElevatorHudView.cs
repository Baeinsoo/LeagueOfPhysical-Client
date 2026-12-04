using System.Collections.Generic;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>엘리베이터 HUD 화면. 입력을 막지 않는다(전부 picking-mode Ignore). 글·클래스는 바뀔 때만 쓴다.</summary>
    public class ElevatorHudView : UIView
    {
        private readonly ElevatorHudViewModel viewModel;

        private Label timeLeft;
        private Label carryText;
        private VisualElement scoreBoard;
        private readonly List<(VisualElement row, VisualElement chip, Label name, Label score)> rowElements =
            new List<(VisualElement, VisualElement, Label, Label)>();
        private IVisualElementScheduledItem tick;
        private bool urgentShown;
        private bool disposed;

        public ElevatorHudView(ElevatorHudViewModel viewModel)
        {
            this.viewModel = viewModel;
        }

        public override UILayer Layer => UILayer.Window;

        public override void OnOpen()
        {
            base.OnOpen();
            timeLeft = Root.Q<Label>("time-left");
            carryText = Root.Q<Label>("carry-text");
            scoreBoard = Root.Q<VisualElement>("score-board");
            tick = Root.schedule.Execute(_ => Refresh()).Every(0);
        }

        /// <summary>한 프레임 갱신(시험은 직접 부른다).</summary>
        public void Refresh()
        {
            viewModel.Tick();
            if (timeLeft.text != viewModel.TimeText) timeLeft.text = viewModel.TimeText;
            bool urgent = viewModel.Urgent;
            if (urgent != urgentShown)
            {
                urgentShown = urgent;
                timeLeft.EnableInClassList("time-left--urgent", urgent);
            }
            if (carryText.text != viewModel.CarryLabel)
            {
                carryText.text = viewModel.CarryLabel;
                carryText.style.display = viewModel.CarryLabel.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (viewModel.RowsChanged) ShowRows();
        }

        private void ShowRows()
        {
            var rows = viewModel.Rows;
            while (rowElements.Count < rows.Count)
            {
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("score-row");
                var chip = new VisualElement { pickingMode = PickingMode.Ignore };
                chip.AddToClassList("score-chip");
                var name = new Label { pickingMode = PickingMode.Ignore };
                name.AddToClassList("score-name");
                var score = new Label { pickingMode = PickingMode.Ignore };
                score.AddToClassList("score-value");
                row.Add(chip);
                row.Add(name);
                row.Add(score);
                scoreBoard.Add(row);
                rowElements.Add((row, chip, name, score));
            }
            string me = viewModel.MyId;
            for (int i = 0; i < rowElements.Count; i++)
            {
                var e = rowElements[i];
                bool on = i < rows.Count;
                e.row.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                if (!on) continue;
                e.chip.style.backgroundColor = ElevatorHudViewModel.SeatColor(rows[i].seat);
                e.name.text = rows[i].name;
                e.score.text = rows[i].score.ToString();
                e.row.EnableInClassList("score-row--mine", rows[i].entityId == me);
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
