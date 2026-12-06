using R3;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>남은 사람·원 안내(위 가운데)와 내 위험도 %(왼쪽 위). 입력을 막지 않는다(모두 picking-mode Ignore).</summary>
    public class KnockbackHudView : UIView
    {
        private readonly KnockbackHudViewModel viewModel;
        private IVisualElementScheduledItem tick;
        private bool disposed;
        private UnityEngine.Texture2D vigTexture, heatTexture;

        public KnockbackHudView(KnockbackHudViewModel viewModel)
        {
            this.viewModel = viewModel;
        }

        public override UILayer Layer => UILayer.Window;

        public override void OnOpen()
        {
            base.OnOpen();

            var vig = Root.Q<VisualElement>("vig");
            var heat = Root.Q<VisualElement>("heat");
            bool lava = viewModel.ThemeKind == LOP.KnockbackThemeKind.Lava;
            vigTexture = LOP.KnockbackScreenGlow.EdgeTexture(LOP.KnockbackTheme.Hex(0xFF3B30), false);
            //  시안: 오락실은 하늘색 둘레, 용암은 아래쪽 주황 열기.
            heatTexture = LOP.KnockbackScreenGlow.EdgeTexture(lava ? LOP.KnockbackTheme.Hex(0xFF6A1F) : LOP.KnockbackTheme.Hex(0x6FF3FF), lava);
            vig.style.backgroundImage = new StyleBackground(vigTexture);
            heat.style.backgroundImage = new StyleBackground(heatTexture);
            viewModel.HurtGlow.Subscribe(v => vig.style.opacity = v).AddTo(Disposables);
            viewModel.HeatGlow.Subscribe(v => heat.style.opacity = v).AddTo(Disposables);

            var aliveText = Root.Q<Label>("alive-text");
            var zoneText = Root.Q<Label>("zone-text");
            var damageText = Root.Q<Label>("damage-text");

            var koText = Root.Q<Label>("ko-text");
            var finishText = Root.Q<Label>("finish-text");
            viewModel.KoText.Subscribe(t => { koText.text = t; koText.style.display = t.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex; }).AddTo(Disposables);
            viewModel.FinishText.Subscribe(t => { finishText.text = t; finishText.style.display = t.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex; }).AddTo(Disposables);
            viewModel.AliveText.Subscribe(t => aliveText.text = t).AddTo(Disposables);
            viewModel.ZoneText.Subscribe(t => zoneText.text = t).AddTo(Disposables);
            viewModel.MyDamageText.Subscribe(t => damageText.text = t).AddTo(Disposables);
            viewModel.MyDamageColor.Subscribe(c => damageText.style.color = c).AddTo(Disposables);
            var dangerFill = Root.Q<VisualElement>("danger-fill");
            var rosterText = Root.Q<Label>("roster-text");
            viewModel.MyDangerBar.Subscribe(w => dangerFill.style.width = Length.Percent(w)).AddTo(Disposables);
            viewModel.MyDamageColor.Subscribe(c => dangerFill.style.backgroundColor = c).AddTo(Disposables);
            viewModel.MyDamageText.Subscribe(t => dangerFill.parent.style.display = t.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex).AddTo(Disposables);
            viewModel.RosterText.Subscribe(t => rosterText.text = t).AddTo(Disposables);

            var statsPanel = Root.Q<VisualElement>("stats-panel");
            statsPanel.style.display = viewModel.StatsVisible ? DisplayStyle.Flex : DisplayStyle.None;
            var speedText = Root.Q<Label>("speed-text");
            var rangeText = Root.Q<Label>("range-text");
            var ammoText = Root.Q<Label>("ammo-text");
            var skillText = Root.Q<Label>("skill-text");
            viewModel.SpeedPips.Subscribe(t => speedText.text = "속도 " + t).AddTo(Disposables);
            viewModel.RangePips.Subscribe(t => rangeText.text = "사거리 " + t).AddTo(Disposables);
            viewModel.AmmoPips.Subscribe(t => ammoText.text = "탄 +1 " + t).AddTo(Disposables);
            viewModel.SkillText.Subscribe(t =>
            {
                skillText.text = t.Length == 0 ? "" : "스킬 " + t;
                skillText.style.display = t.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            }).AddTo(Disposables);

            tick = Root.schedule.Execute(_ => viewModel.Tick()).Every(0);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposed == false)
            {
                disposed = true;
                if (disposing)
                {
                    tick?.Pause();
                    tick = null;
                    viewModel.Dispose();
                    if (vigTexture != null) UnityEngine.Object.Destroy(vigTexture);
                    if (heatTexture != null) UnityEngine.Object.Destroy(heatTexture);
                }
            }
            base.Dispose(disposing);
        }
    }
}
