using System.Collections.Generic;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 선수 소개 자막 — 왼쪽 위 "오늘의 선수들", 두 선수의 발밑에 번호와 이름. 소개하는 동안 같은 층의 다른 창
    /// (조작판·HUD·대기 문구)을 가리고, 끝나거나 닫히면 되돌린다.
    /// </summary>
    public sealed class MatchLineupView : UIView
    {
        private const string InClass = "lineup--in";
        private const string NameInClass = "lineup-name--in";

        private readonly MatchLineupViewModel viewModel;
        private readonly List<VisualElement> covered = new List<VisualElement>();
        private IVisualElementScheduledItem tick;
        private readonly PlateParts[] plates = new PlateParts[2];
        private VisualElement root, flash;
        private int shown = -1;

        //  화면 가운데에서 선수의 발밑까지 — 화면 높이에 대한 비율. 세로 화각이 고정이라 화면이 넓어져도 같고, 좁으면 넓혀 보는 만큼 줄인다.
        private const float LeftFeet = -0.4f;
        private const float RightFeet = 0.267f;
        private const float AloneFeet = -0.07f;

        private sealed class PlateParts
        {
            public VisualElement Slot, Plate;
            public Label Number, Name;
        }

        public MatchLineupView(MatchLineupViewModel viewModel)
        {
            this.viewModel = viewModel;
        }

        public override UILayer Layer => UILayer.Window;

        public override void OnOpen()
        {
            base.OnOpen();
            root = Root.Q("lineup-root");
            flash = Root.Q("lineup-flash");
            for (int i = 0; i < plates.Length; i++)
            {
                var slot = Root.Q("lineup-slot-" + i);
                plates[i] = new PlateParts
                {
                    Slot = slot, Plate = slot.Q("lineup-plate"), Number = slot.Q<Label>("lineup-number"), Name = slot.Q<Label>("lineup-name"),
                };
            }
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
            PlaceAtFeet();
            if (shown == viewModel.Pair) return;
            shown = viewModel.Pair;
            for (int i = 0; i < plates.Length; i++) Fill(plates[i], viewModel.Plate(i));
        }

        private void PlaceAtFeet()
        {
            float width = root.layout.width, height = root.layout.height;
            if (float.IsNaN(width) || height <= 0f) return;
            float reach = height / LineupSet.Widen(width / height);
            plates[0].Slot.style.left = width * 0.5f + reach * (viewModel.Alone ? AloneFeet : LeftFeet);
            plates[1].Slot.style.left = width * 0.5f + reach * RightFeet;
        }

        private static void Fill(PlateParts parts, LineupPlate? shown)
        {
            parts.Slot.style.display = shown.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            if (!shown.HasValue) return;
            var value = shown.Value;
            parts.Number.text = value.Number;
            KitEllipsis.SetText(parts.Name, value.Name);
            parts.Plate.EnableInClassList("lineup-plate--me", value.IsMe);
            parts.Plate.EnableInClassList("lineup-plate--ours", !value.IsMe && value.Side == 1);
            parts.Plate.EnableInClassList("lineup-plate--theirs", value.Side == 2);
            //  이름이 아래에서 올라오는 움직임을 다시 건다 — 같은 프레임에 뺐다 넣으면 전환이 안 생긴다.
            parts.Name.RemoveFromClassList(NameInClass);
            parts.Name.schedule.Execute(() => parts.Name.AddToClassList(NameInClass)).StartingIn(16);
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
