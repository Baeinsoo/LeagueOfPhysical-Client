using R3;
using UnityEngine;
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

            var itemSlots = Root.Q<VisualElement>("item-slots");
            itemSlots.style.display = viewModel.StatsVisible ? DisplayStyle.Flex : DisplayStyle.None;
            viewModel.ItemSlots.Subscribe(slots => DrawSlots(itemSlots, slots)).AddTo(Disposables);

            offscreenLayer = Root.Q<VisualElement>("offscreen-layer");
            tick = Root.schedule.Execute(_ =>
            {
                viewModel.Tick();
                DrawOffscreen();
            }).Every(0);
        }

        private VisualElement offscreenLayer;
        private readonly System.Collections.Generic.List<(VisualElement root, VisualElement arrow, Label meters)> offscreenPool
            = new System.Collections.Generic.List<(VisualElement, VisualElement, Label)>();
        //  같은 값이면 다시 쓰지 않는다(글자 만들기·다시 그리기를 줄인다).
        private readonly System.Collections.Generic.List<(int meters, Color color)> offscreenShown
            = new System.Collections.Generic.List<(int, Color)>();

        //  화살표는 몸 수만큼만 쓰므로 만든 것을 숨겼다 다시 쓴다.
        private void DrawOffscreen()
        {
            var markers = viewModel.OffscreenMarkers;
            while (offscreenPool.Count < markers.Count)
            {
                var root = new VisualElement { pickingMode = PickingMode.Ignore };
                root.AddToClassList("offscreen-marker");
                //  글꼴에 화살표 글자가 없을 수 있어 삼각형을 직접 그린다(오른쪽을 가리키는 모양, 색은 userData).
                var arrow = new VisualElement { pickingMode = PickingMode.Ignore };
                arrow.AddToClassList("offscreen-arrow");
                arrow.generateVisualContent += DrawArrow;
                var meters = new Label { pickingMode = PickingMode.Ignore };
                meters.AddToClassList("offscreen-meters");
                root.Add(arrow);
                root.Add(meters);
                offscreenLayer.Add(root);
                offscreenPool.Add((root, arrow, meters));
                offscreenShown.Add((-1, Color.clear));
            }
            for (int i = 0; i < offscreenPool.Count; i++)
            {
                var (root, arrow, meters) = offscreenPool[i];
                if (i >= markers.Count)
                {
                    root.style.display = DisplayStyle.None;
                    continue;
                }
                var m = markers[i];
                root.style.display = DisplayStyle.Flex;
                root.style.left = Length.Percent(m.Viewport.x * 100f);
                root.style.top = Length.Percent((1f - m.Viewport.y) * 100f);
                //  화면 각은 반시계(위가 +)인데 UI 회전은 시계 방향이 + 라 부호를 뒤집는다.
                arrow.style.rotate = new Rotate(-m.Degrees);
                int whole = Mathf.RoundToInt(m.Meters);
                var shown = offscreenShown[i];
                if (shown.color != m.Color)
                {
                    arrow.userData = m.Color;
                    arrow.MarkDirtyRepaint();
                }
                if (shown.meters != whole) meters.text = whole + "m";
                offscreenShown[i] = (whole, m.Color);
            }
        }

        private static void DrawArrow(MeshGenerationContext context)
        {
            var element = context.visualElement;
            float w = element.contentRect.width, h = element.contentRect.height;
            var p = context.painter2D;
            p.fillColor = element.userData is Color c ? c : Color.red;
            p.strokeColor = new Color(0f, 0f, 0f, 0.85f);
            p.lineWidth = 3f;
            p.BeginPath();
            //  가운데(거리 글자 자리)를 비우고 바깥쪽에 큼직한 삼각형.
            p.MoveTo(new Vector2(w, h * 0.5f));
            p.LineTo(new Vector2(w * 0.66f, h * 0.26f));
            p.LineTo(new Vector2(w * 0.66f, h * 0.74f));
            p.ClosePath();
            p.Fill();
            p.Stroke();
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

        //  직전에 그린 칸 — 무엇이 새로 생겼고 무엇이 올랐는지 가려 그 칸만 튀게 한다. null이면 아직 한 번도 안 그렸다.
        private System.Collections.Generic.List<KnockbackItemSlot> drawnSlots;

        /// <summary>가진 아이템을 오른쪽 위에 아이콘 칸으로 — 단계가 있는 것은 아래에 비스듬한 막대.</summary>
        private void DrawSlots(VisualElement container, System.Collections.Generic.IReadOnlyList<KnockbackItemSlot> slots)
        {
            var changes = KnockbackHudMotion.Changes(drawnSlots, slots);
            drawnSlots = new System.Collections.Generic.List<KnockbackItemSlot>(slots);
            container.Clear();
            for (int i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                var box = new VisualElement { pickingMode = PickingMode.Ignore };
                box.AddToClassList("item-slot");
                var icon = new KnockbackItemIcon { Kind = slot.Kind };
                icon.AddToClassList("item-slot-icon");
                box.Add(icon);
                KnockbackLevelBar bar = null;
                if (slot.Max > 1)
                {
                    bar = new KnockbackLevelBar();
                    bar.AddToClassList("item-slot-levels");
                    bar.Set(slot.Level, slot.Max, KnockbackItemDisplay.ColorOf(slot.Kind));
                    box.Add(bar);
                }
                else
                {
                    box.AddToClassList("item-slot--no-levels");
                }
                container.Add(box);
                if (changes[i] == KnockbackHudMotion.SlotChange.New) AnimatePickup(box);
                else if (changes[i] == KnockbackHudMotion.SlotChange.LevelUp) AnimateLevelUp(icon, bar, slot.Level - 1);
            }
        }

        // 새 아이템: 작게 기울어 나타나 크게 튀었다가 자리 잡는다(0.34초).
        private static void AnimatePickup(VisualElement box)
        {
            float started = Time.unscaledTime;
            Apply(box, 0f);
            box.schedule.Execute(() => Apply(box, Time.unscaledTime - started))
               .Every(0).Until(() => KnockbackHudMotion.PickupDone(Time.unscaledTime - started) && Settle(box));

            static void Apply(VisualElement e, float t)
            {
                float s = KnockbackHudMotion.PickupScale(t);
                e.style.scale = new Scale(new Vector3(s, s, 1f));
                e.style.rotate = new Rotate(KnockbackHudMotion.PickupRotation(t));
            }
            static bool Settle(VisualElement e)
            {
                e.style.scale = StyleKeyword.Null;
                e.style.rotate = StyleKeyword.Null;
                return true;
            }
        }

        // 단계가 오름: 아이콘이 살짝 뛰고, 새로 찬 막대 하나가 크게 튄다(0.26초).
        private static void AnimateLevelUp(VisualElement icon, KnockbackLevelBar bar, int newBlock)
        {
            float started = Time.unscaledTime;
            icon.schedule.Execute(() =>
            {
                float progress = (Time.unscaledTime - started) / KnockbackHudMotion.PopSeconds;
                icon.style.translate = new Translate(0f, -10f * (KnockbackHudMotion.Pop(progress, 2f) - 1f));
                bar?.SetPop(newBlock, KnockbackHudMotion.Pop(progress, 1.55f));
            }).Every(0).Until(() =>
            {
                if (Time.unscaledTime - started < KnockbackHudMotion.PopSeconds) return false;
                icon.style.translate = StyleKeyword.Null;
                bar?.SetPop(-1, 1f);
                return true;
            });
        }
    }
}
