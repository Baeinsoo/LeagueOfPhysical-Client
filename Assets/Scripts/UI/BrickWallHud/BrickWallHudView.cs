using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 벽 허물기 HUD 화면. 화면 전체가 쓸기 영역이다(끌면 그 방향, 짧게 누르면 눌린 판의 방향). 판 넷은 내 맨 아래 벽돌 양옆에 붙는다.
    /// 값은 ViewModel이 계산하고, 이 뷰는 그리기와 화면 좌표 바꾸기만 한다.
    /// </summary>
    public class BrickWallHudView : UIView
    {
        private readonly BrickWallHudViewModel viewModel;

        private VisualElement root;
        private VisualElement band;
        private Label bandText;
        private Label endText, remainingText, streakText, timeText, stunText, whyText, noticeText;
        private readonly VisualElement[] panelBoxes = new VisualElement[4];
        private readonly Label[] panelWords = new Label[4];
        private VisualElement tagsLayer, flightsLayer;
        private readonly List<Label> tagLabels = new List<Label>();
        private readonly List<VisualElement> flightIcons = new List<VisualElement>();
        private readonly Vector2[] panelCenters = new Vector2[4];
        private IVisualElementScheduledItem tick;
        private Button leave;
        private System.Action onLeave;
        private int pointerId = -1;
        private Vector2 pointerStart;
        private bool pointerFired;
        private bool disposed;
        private bool panelsShown;
        private readonly List<int> flightPics = new List<int>();

        public BrickWallHudView(BrickWallHudViewModel viewModel)
        {
            this.viewModel = viewModel;
        }

        public override UILayer Layer => UILayer.Window;

        public void SetLeaveCallback(System.Action onLeave) => this.onLeave = onLeave;

        public override void OnOpen()
        {
            base.OnOpen();
            root = Root.Q<VisualElement>("brick-hud-root");
            band = Root.Q<VisualElement>("band");
            bandText = Root.Q<Label>("band-text");
            endText = Root.Q<Label>("end-text");
            remainingText = Root.Q<Label>("remaining-text");
            streakText = Root.Q<Label>("streak-text");
            timeText = Root.Q<Label>("time-text");
            stunText = Root.Q<Label>("stun-text");
            whyText = Root.Q<Label>("why-text");
            noticeText = Root.Q<Label>("notice-text");
            tagsLayer = Root.Q<VisualElement>("tags");
            flightsLayer = Root.Q<VisualElement>("flights");
            for (int i = 0; i < 4; i++)
            {
                panelBoxes[i] = Root.Q<VisualElement>($"panel-{i}");
                panelWords[i] = Root.Q<Label>($"panel-word-{i}");
            }

            root.RegisterCallback<PointerDownEvent>(OnDown);
            root.RegisterCallback<PointerMoveEvent>(OnMove);
            root.RegisterCallback<PointerUpEvent>(OnUp);
            root.RegisterCallback<PointerCaptureOutEvent>(_ => pointerId = -1);

            leave = Root.Q<Button>("leave-button");
            if (leave != null) leave.clicked += OnLeaveClicked;

            tick = Root.schedule.Execute(_ => Refresh()).Every(0);
        }

        private void OnLeaveClicked() => onLeave?.Invoke();

        private void Refresh()
        {
            viewModel.Tick(Time.time);
            int key = viewModel.PollKeyboard();
            if (key >= 0) viewModel.Swipe(key);

            bool on = viewModel.Received;
            Show(root, on);
            panelsShown = false;
            if (!on) return;

            float w = root.layout.width, h = root.layout.height;
            var panel = Root.panel;
            if (panel == null || float.IsNaN(w) || w <= 0f) return;

            bool haveBrick = viewModel.TryMyBottomBrickScreen(out var pixels);
            Vector2 brick = default;
            if (haveBrick) brick = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(pixels.x, Screen.height - pixels.y));
            RefreshBand();
            RefreshStats();
            RefreshPanels(haveBrick, brick, w, h);
            RefreshStun(haveBrick, brick, h);
            RefreshTags(panel);
            RefreshFlights(panel);
            RefreshNotice();
        }

        private static void Show(VisualElement e, bool on)
        {
            var want = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (e.style.display != want) e.style.display = want;
        }

        private static void SetPos(VisualElement e, float x, float y)
        {
            if (!Mathf.Approximately(e.style.left.value.value, x)) e.style.left = x;
            if (!Mathf.Approximately(e.style.top.value.value, y)) e.style.top = y;
        }

        private static void SetColor(Label label, Color c)
        {
            if (label.style.color.value != c) label.style.color = c;
        }

        private void SetScale(VisualElement e, float scale)
        {
            if (!Mathf.Approximately(e.style.scale.value.value.x, scale)) e.style.scale = new Scale(new Vector3(scale, scale, 1f));
        }

        private void RefreshBand()
        {
            if (bandText.text != viewModel.Band) bandText.text = viewModel.Band;
            Show(band, viewModel.Band.Length > 0);
            bool flash = viewModel.Flash > 0f;
            if (band.ClassListContains("band--flash") != flash) band.EnableInClassList("band--flash", flash);
            SetScale(bandText, 1f + Mathf.Round(viewModel.Flash * 20f) / 20f * 0.15f);
        }

        private void RefreshStats()
        {
            if (remainingText.text != viewModel.RemainingText) remainingText.text = viewModel.RemainingText;
            SetText(streakText, viewModel.StreakText);
            SetText(timeText, viewModel.TimeText);
            SetText(endText, viewModel.EndText);
        }

        private static void SetText(Label label, string text)
        {
            if (label.text != text) label.text = text;
            Show(label, text.Length > 0);
        }

        private void RefreshPanels(bool haveBrick, Vector2 brick, float w, float h)
        {
            var specs = viewModel.Panels;
            bool show = specs != null && haveBrick;
            panelsShown = show;
            if (show) BrickWallHudViewModel.PanelCenters(brick, w, h, panelCenters);
            bool flash = viewModel.Flash > 0f;
            float scale = 1f + Mathf.Round(viewModel.Flash * 20f) / 20f * 0.15f;
            for (int i = 0; i < 4; i++)
            {
                Show(panelBoxes[i], show);
                if (!show) continue;
                var spec = specs[i];
                SetPos(panelBoxes[i], panelCenters[i].x - 85f, panelCenters[i].y - 43f);
                SetScale(panelBoxes[i], scale);
                if (panelBoxes[i].ClassListContains("panel--flash") != flash) panelBoxes[i].EnableInClassList("panel--flash", flash);
                if (panelWords[i].text != spec.Text) panelWords[i].text = spec.Text;
                SetColor(panelWords[i], spec.TextColor);
                if (panelWords[i].ClassListContains("panel-word--junk") != spec.Junk) panelWords[i].EnableInClassList("panel-word--junk", spec.Junk);
            }
        }

        //  "기절!"은 내 맨 아래 벽돌 위, 함정 줄은 판 아래.
        private void RefreshStun(bool haveBrick, Vector2 brick, float h)
        {
            bool stun = viewModel.Stunned && haveBrick;
            Show(stunText, stun);
            bool why = stun && viewModel.Why.Length > 0;
            Show(whyText, why);
            if (!stun) return;
            SetPos(stunText, brick.x, brick.y - 0.17f * h);
            if (why)
            {
                if (whyText.text != viewModel.Why) whyText.text = viewModel.Why;
                SetPos(whyText, brick.x, brick.y + BrickWallHudViewModel.PanelOffsetBottom * h + 80f);
            }
        }

        private void RefreshTags(IPanel panel)
        {
            var camera = viewModel.Camera;
            var tags = viewModel.Tags;
            for (int i = 0; i < tags.Count; i++)
            {
                while (tagLabels.Count <= i)
                {
                    var l = new Label { pickingMode = PickingMode.Ignore };
                    l.AddToClassList("tag");
                    tagsLayer.Add(l);
                    tagLabels.Add(l);
                }
                var label = tagLabels[i];
                Vector2 at = default;
                bool visible = camera != null && viewModel.TryTowerTop(tags[i].EntityId, out var world) && ToPanel(panel, camera, world, out at);
                Show(label, visible);
                if (!visible) continue;
                SetPos(label, at.x, at.y);
                if (label.text != tags[i].Text) label.text = tags[i].Text;
                var c = tags[i].Border;
                if (label.style.borderTopColor.value != c)
                {
                    label.style.borderTopColor = c; label.style.borderBottomColor = c;
                    label.style.borderLeftColor = c; label.style.borderRightColor = c;
                }
            }
            for (int i = tags.Count; i < tagLabels.Count; i++) Show(tagLabels[i], false);
        }

        private void RefreshFlights(IPanel panel)
        {
            var camera = viewModel.Camera;
            var flights = viewModel.Flights;
            for (int i = 0; i < flights.Count; i++)
            {
                while (flightIcons.Count <= i)
                {
                    var e = new VisualElement { pickingMode = PickingMode.Ignore };
                    e.AddToClassList("flight");
                    flightsLayer.Add(e);
                    flightIcons.Add(e);
                    flightPics.Add(-1);
                }
                var f = flights[i];
                var icon = flightIcons[i];
                Vector2 pa = default, pb = default;
                bool visible = camera != null && viewModel.TryTowerTop(f.From, out var a) && viewModel.TryTowerTop(f.To, out var b)
                               && ToPanel(panel, camera, a, out pa) && ToPanel(panel, camera, b, out pb);
                Show(icon, visible);
                if (!visible) continue;
                var p = Vector2.Lerp(pa, pb, f.K);
                p.y -= Mathf.Sin(f.K * Mathf.PI) * 140f;
                SetPos(icon, p.x, p.y);
                if (flightPics[i] != f.Emoji)
                {
                    flightPics[i] = f.Emoji;
                    var tex = TriGrabCritters.LoadTexture(4 + f.Emoji);
                    icon.style.backgroundImage = tex != null ? new StyleBackground(tex) : new StyleBackground(StyleKeyword.None);
                }
            }
            for (int i = flights.Count; i < flightIcons.Count; i++) Show(flightIcons[i], false);
        }

        private static bool ToPanel(IPanel panel, Camera camera, Vector3 world, out Vector2 at)
        {
            at = default;
            if (camera.WorldToScreenPoint(world).z <= 0f) return false;
            at = RuntimePanelUtils.CameraTransformWorldToPanel(panel, world, camera);
            return true;
        }

        private void RefreshNotice()
        {
            string text = viewModel.Notice;
            Show(noticeText, text.Length > 0);
            if (text.Length == 0) return;
            if (noticeText.text != text) noticeText.text = text;
            var c = viewModel.NoticeColor;
            SetColor(noticeText, new Color(c.r, c.g, c.b, Mathf.Round(viewModel.NoticeAlpha * 20f) / 20f));
        }

        /// <summary>쓸기 영역(뿌리) 자신이 눌렸을 때만 받는다 — 나가기 버튼 같은 자식 누름을 가로채 캡처하면 버튼이 안 눌린다.</summary>
        public static bool AcceptsPointerDown(IEventHandler target, VisualElement root) => ReferenceEquals(target, root);

        private void OnDown(PointerDownEvent evt)
        {
            if (pointerId != -1 || !AcceptsPointerDown(evt.target, root)) return;
            pointerId = evt.pointerId;
            pointerStart = evt.position;
            pointerFired = false;
            root.CapturePointer(evt.pointerId);
        }

        private void OnMove(PointerMoveEvent evt)
        {
            if (evt.pointerId != pointerId || pointerFired) return;
            int dir = BrickWallHudViewModel.SwipeDir((Vector2)evt.position - pointerStart, root.layout.width);
            if (dir < 0) return;
            pointerFired = true;
            viewModel.Swipe(dir);
        }

        private void OnUp(PointerUpEvent evt)
        {
            if (evt.pointerId != pointerId) return;
            bool fired = pointerFired;
            root.ReleasePointer(evt.pointerId);
            pointerId = -1;
            if (fired) return;
            //  4% 못 미친 끌기는 쓸기가 아니라 탭이다 — 손이 조금 밀린 것이 엉뚱한 쓸기가 되면 기절한다.
            int panel = BrickWallHudViewModel.PanelAt(panelCenters, evt.position, panelsShown);
            if (panel >= 0) viewModel.Swipe(panel);
        }

        protected override void Dispose(bool disposing)
        {
            if (!disposed)
            {
                disposed = true;
                if (disposing)
                {
                    tick?.Pause();
                    if (leave != null) leave.clicked -= OnLeaveClicked;
                    viewModel.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }
}
