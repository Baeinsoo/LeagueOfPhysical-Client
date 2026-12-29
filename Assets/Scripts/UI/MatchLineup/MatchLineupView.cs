using System.Collections.Generic;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 선수 소개 자막 — 왼쪽 위 "오늘의 선수들", 왼쪽 아래 번호와 이름. 소개하는 동안 같은 층의 다른 창
    /// (조작판·HUD·대기 문구)을 가리고, 끝나거나 닫히면 되돌린다.
    /// </summary>
    public sealed class MatchLineupView : UIView
    {
        private const string InClass = "lineup--in";
        private const string NameInClass = "lineup-name--in";

        private readonly MatchLineupViewModel viewModel;
        private readonly List<VisualElement> covered = new List<VisualElement>();
        private IVisualElementScheduledItem tick;
        private VisualElement root, plate, flash;
        private Label number, playerName;
        private int shown = -1;

        public MatchLineupView(MatchLineupViewModel viewModel)
        {
            this.viewModel = viewModel;
        }

        public override UILayer Layer => UILayer.Window;

        public override void OnOpen()
        {
            base.OnOpen();
            root = Root.Q("lineup-root");
            plate = Root.Q("lineup-plate");
            flash = Root.Q("lineup-flash");
            number = Root.Q<Label>("lineup-number");
            playerName = Root.Q<Label>("lineup-name");
            Draw();
            tick = Root.schedule.Execute(Draw).Every(0);
        }

        public override void OnClose()
        {
            tick?.Pause();
            Uncover();
            base.OnClose();
        }

        /// <summary>한 프레임. 시험은 직접 부른다.</summary>
        public void Draw()
        {
            flash.style.opacity = viewModel.Flash;
            if (!viewModel.Visible)
            {
                root.RemoveFromClassList(InClass);
                Uncover();
                return;
            }
            Cover();
            root.AddToClassList(InClass);
            if (shown == viewModel.Index) return;
            shown = viewModel.Index;
            number.text = viewModel.Number;
            KitEllipsis.SetText(playerName, viewModel.Name);
            plate.EnableInClassList("lineup-plate--me", viewModel.IsMe);
            plate.EnableInClassList("lineup-plate--ours", !viewModel.IsMe && viewModel.Side == 1);
            plate.EnableInClassList("lineup-plate--theirs", viewModel.Side == 2);
            //  이름이 아래에서 올라오는 움직임을 다시 건다 — 같은 프레임에 뺐다 넣으면 전환이 안 생긴다.
            playerName.RemoveFromClassList(NameInClass);
            playerName.schedule.Execute(() => playerName.AddToClassList(NameInClass)).StartingIn(16);
        }

        //  소개 도중에 열린 창도 가려야 해서 매 프레임 본다.
        private void Cover()
        {
            var band = Root.parent;
            if (band == null) return;
            foreach (var other in band.Children())
            {
                if (other == Root || covered.Contains(other)) continue;
                other.style.visibility = Visibility.Hidden;
                //  "보임"을 스스로 켜 둔 조각(활 버튼, 진행 막대)은 위 줄로 안 가려져 투명하게도 만든다.
                other.style.opacity = 0f;
                covered.Add(other);
            }
        }

        private void Uncover()
        {
            foreach (var other in covered)
            {
                other.style.visibility = StyleKeyword.Null;
                other.style.opacity = StyleKeyword.Null;
            }
            covered.Clear();
        }
    }
}
