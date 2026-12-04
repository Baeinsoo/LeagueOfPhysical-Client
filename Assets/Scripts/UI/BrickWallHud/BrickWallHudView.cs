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
            root.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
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
            RefreshStun(haveBrick, brick);
            RefreshTags(panel);
            RefreshFlights(panel);
            RefreshNotice();
        }

        private void RefreshBand()
        {
            bandText.text = viewModel.Band;
            band.style.display = viewModel.Band.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            band.EnableInClassList("band--flash", viewModel.Flash > 0f);
            float scale = 1f + viewModel.Flash * 0.15f;
            bandText.style.scale = new Scale(new Vector3(scale, scale, 1f));
        }

        private void RefreshStats()
        {
            remainingText.text = viewModel.RemainingText;
            SetText(streakText, viewModel.StreakText);
            SetText(timeText, viewModel.TimeText);
            SetText(endText, viewModel.EndText);
        }

        private static void SetText(Label label, string text)
        {
            if (label.text != text) label.text = text;
            label.style.display = text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void RefreshPanels(bool haveBrick, Vector2 brick, float w, float h)
        {
            var specs = viewModel.Panels;
            bool show = specs != null && haveBrick;
            if (show)
            {
                var centers = BrickWallHudViewModel.PanelCenters(brick, w, h);
                for (int i = 0; i < 4; i++) panelCenters[i] = centers[i];
            }
            for (int i = 0; i < 4; i++)
            {
                panelBoxes[i].style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (!show) continue;
                var spec = specs[i];
                panelBoxes[i].style.left = panelCenters[i].x - 85f;
                panelBoxes[i].style.top = panelCenters[i].y - 43f;
                float scale = 1f + viewModel.Flash * 0.15f;
                panelBoxes[i].style.scale = new Scale(new Vector3(scale, scale, 1f));
                panelBoxes[i].EnableInClassList("panel--flash", viewModel.Flash > 0f);
                if (panelWords[i].text != spec.Text) panelWords[i].text = spec.Text;
                panelWords[i].style.color = spec.TextColor;
                panelWords[i].EnableInClassList("panel-word--junk", spec.Junk);
            }
        }

        private void RefreshStun(bool haveBrick, Vector2 brick)
        {
            bool stun = viewModel.Stunned && haveBrick;
            stunText.style.display = stun ? DisplayStyle.Flex : DisplayStyle.None;
            bool why = stun && viewModel.Why.Length > 0;
            whyText.style.display = why ? DisplayStyle.Flex : DisplayStyle.None;
            if (!stun) return;
            stunText.style.left = brick.x;
            stunText.style.top = brick.y - 90f;
            if (why)
            {
                if (whyText.text != viewModel.Why) whyText.text = viewModel.Why;
                whyText.style.left = brick.x;
                whyText.style.top = brick.y + 90f;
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
                bool visible = camera != null && viewModel.TryTowerTop(tags[i].EntityId, out var world)
                               && ToPanel(panel, camera, world, out var at);
                label.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!visible) continue;
                viewModel.TryTowerTop(tags[i].EntityId, out world);
                ToPanel(panel, camera, world, out at);
                label.style.left = at.x;
                label.style.top = at.y;
                if (label.text != tags[i].Text) label.text = tags[i].Text;
                var c = tags[i].Border;
                label.style.borderTopColor = c; label.style.borderBottomColor = c;
                label.style.borderLeftColor = c; label.style.borderRightColor = c;
            }
            for (int i = tags.Count; i < tagLabels.Count; i++) tagLabels[i].style.display = DisplayStyle.None;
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
                }
                var f = flights[i];
                var icon = flightIcons[i];
                bool visible = camera != null && viewModel.TryTowerTop(f.From, out var a) && viewModel.TryTowerTop(f.To, out var b)
                               && ToPanel(panel, camera, a, out var pa) && ToPanel(panel, camera, b, out var pb);
                icon.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!visible) continue;
                viewModel.TryTowerTop(f.From, out a); viewModel.TryTowerTop(f.To, out b);
                ToPanel(panel, camera, a, out pa); ToPanel(panel, camera, b, out pb);
                var p = Vector2.Lerp(pa, pb, f.K);
                p.y -= Mathf.Sin(f.K * Mathf.PI) * 140f;
                icon.style.left = p.x;
                icon.style.top = p.y;
                var tex = TriGrabCritters.LoadTexture(4 + f.Emoji);
                icon.style.backgroundImage = tex != null ? new StyleBackground(tex) : new StyleBackground(StyleKeyword.None);
            }
            for (int i = flights.Count; i < flightIcons.Count; i++) flightIcons[i].style.display = DisplayStyle.None;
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
            noticeText.style.display = text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (text.Length == 0) return;
            if (noticeText.text != text) noticeText.text = text;
            var c = viewModel.NoticeColor;
            noticeText.style.color = new Color(c.r, c.g, c.b, viewModel.NoticeAlpha);
        }

        private void OnDown(PointerDownEvent evt)
        {
            if (pointerId != -1) return;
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
            var delta = (Vector2)evt.position - pointerStart;
            bool fired = pointerFired;
            root.ReleasePointer(evt.pointerId);
            pointerId = -1;
            if (fired) return;
            if (delta.magnitude > BrickWallHudViewModel.TapMaxDistance)
            {
                viewModel.Swipe(BrickWallSwipeInput.DirOf(new Vector2(delta.x, -delta.y)));
                return;
            }
            int panel = BrickWallHudViewModel.PanelAt(panelCenters, evt.position);
            if (panel >= 0 && viewModel.Panels != null) viewModel.Swipe(panel);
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
