using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>손바닥 수련 HUD 화면. 화면 전체가 쓸기 영역이다(왼쪽·오른쪽·위로 쓸기, 짧게 누르면 누른 쪽).</summary>
    public sealed class PalmHudView : UIView
    {
        private readonly PalmHudViewModel viewModel;
        private readonly List<VisualElement> dots = new List<VisualElement>();
        private readonly List<Label> tags = new List<Label>();

        private VisualElement root, track, tagLayer, endPill, hint, whyPill;
        private Label remaining, time, rank, streak, end, pop, why, count;
        private Button leave;
        private System.Action onLeave;
        private IVisualElementScheduledItem tick;
        private int pointerId = -1;
        private Vector2 pointerStart;
        private bool pointerFired, disposed;
        private int shownRemaining = -1, shownTime = -2, shownRank = -1, shownStreak = -1, shownEnd = -2;

        public PalmHudView(PalmHudViewModel viewModel)
        {
            this.viewModel = viewModel;
        }

        public override UILayer Layer => UILayer.Window;

        public void SetKeyboardBlocked(bool blocked) => viewModel.KeyboardBlocked = blocked;
        public void SetLeaveCallback(System.Action onLeave) => this.onLeave = onLeave;

        public override void OnOpen()
        {
            base.OnOpen();
            root = Root.Q<VisualElement>("palm-hud-root");
            remaining = Root.Q<Label>("remaining-text");
            time = Root.Q<Label>("time-text");
            rank = Root.Q<Label>("rank-text");
            streak = Root.Q<Label>("streak-text");
            track = Root.Q<VisualElement>("track");
            endPill = Root.Q<VisualElement>("end-pill");
            end = Root.Q<Label>("end-text");
            tagLayer = Root.Q<VisualElement>("tags");
            pop = Root.Q<Label>("pop-text");
            whyPill = Root.Q<VisualElement>("why-pill");
            why = Root.Q<Label>("why-text");
            hint = Root.Q<VisualElement>("hint-pill");
            count = Root.Q<Label>("count-text");
            leave = Root.Q<Button>("leave-button");

            root.RegisterCallback<PointerDownEvent>(OnDown);
            root.RegisterCallback<PointerMoveEvent>(OnMove);
            root.RegisterCallback<PointerUpEvent>(OnUp);
            root.RegisterCallback<PointerCaptureOutEvent>(_ => pointerId = -1);
            if (leave != null) leave.clicked += OnLeaveClicked;
            tick = Root.schedule.Execute(_ => Refresh()).Every(0);
        }

        private void OnLeaveClicked() => onLeave?.Invoke();

        private void Refresh()
        {
            viewModel.Tick(Time.time);
            int key = viewModel.PollKeyboard();
            if (key >= 0) viewModel.Swipe(key);
            Show(root, viewModel.Received);
            if (!viewModel.Received) return;

            if (Changed(ref shownRemaining, viewModel.Remaining)) remaining.text = shownRemaining.ToString();
            if (Changed(ref shownTime, viewModel.TimeTenths)) time.text = shownTime < 0 ? "" : $"{shownTime / 10}.{shownTime % 10}초";
            if (Changed(ref shownRank, viewModel.Rank)) rank.text = shownRank > 0 ? shownRank + "등" : "";
            if (Changed(ref shownStreak, viewModel.Streak)) streak.text = shownStreak > 1 ? shownStreak + "연속" : "";
            if (Changed(ref shownEnd, viewModel.EndTenths)) end.text = shownEnd < 0 ? "" : $"끝까지 {shownEnd / 10}.{shownEnd % 10}";
            Show(endPill, shownEnd >= 0);

            RefreshPop();
            Show(whyPill, viewModel.Why.Length > 0);
            if (viewModel.Why.Length > 0)
            {
                if (why.text != viewModel.Why) why.text = viewModel.Why;
                why.style.color = viewModel.WhyColor;
            }
            Show(hint, viewModel.Playing && viewModel.Why.Length == 0);
            RefreshCount();
            RefreshRacers();
        }

        private static bool Changed(ref int shown, int value)
        {
            if (shown == value) return false;
            shown = value;
            return true;
        }

        private void RefreshPop()
        {
            float t = viewModel.PopAge / viewModel.PopSeconds;
            bool on = t >= 0f && t < 1f;
            Show(pop, on);
            if (!on) return;
            if (pop.text != viewModel.PopText) pop.text = viewModel.PopText;
            var c = viewModel.PopColor;
            c.a = t < 0.75f ? 1f : 1f - (t - 0.75f) / 0.25f;
            pop.style.color = c;
            float s = t < 0.2f ? Mathf.Lerp(1.5f, 1f, t / 0.2f) : 1f;
            pop.style.scale = new Scale(new Vector3(s, s, 1f));
        }

        private void RefreshCount()
        {
            bool waiting = viewModel.WaitingText.Length > 0;
            string text = waiting ? viewModel.WaitingText : viewModel.CountText;
            Show(count, text.Length > 0);
            if (text.Length == 0) return;
            if (count.text != text) count.text = text;
            count.EnableInClassList("palm-count--waiting", waiting);
            float s = waiting ? 1f : viewModel.CountScale;
            count.style.scale = new Scale(new Vector3(s, s, 1f));
        }

        private void RefreshRacers()
        {
            var racers = viewModel.Racers;
            var camera = viewModel.Camera;
            for (int i = 0; i < racers.Count; i++)
            {
                if (dots.Count <= i)
                {
                    var d = new VisualElement { pickingMode = PickingMode.Ignore };
                    d.AddToClassList("palm-dot");
                    track.Add(d);
                    dots.Add(d);
                    var l = new Label { pickingMode = PickingMode.Ignore };
                    l.AddToClassList("palm-tag");
                    tagLayer.Add(l);
                    tags.Add(l);
                }
                var r = racers[i];
                dots[i].style.left = Length.Percent(r.Progress * 100f);
                dots[i].style.backgroundColor = r.Color;
                dots[i].EnableInClassList("palm-dot--me", r.Mine);
                if (r.Mine) dots[i].BringToFront();

                Vector3 world = default;
                bool visible = !r.Mine && camera != null && viewModel.TryHead(r.EntityId, out world) && camera.WorldToScreenPoint(world).z > 0f;
                Show(tags[i], visible);
                if (!visible) continue;
                Vector2 at = RuntimePanelUtils.CameraTransformWorldToPanel(Root.panel, world, camera);
                tags[i].style.left = at.x;
                tags[i].style.top = at.y;
                string text = r.Done ? r.Name + " 완주" : r.Name + " " + r.Remaining;
                if (tags[i].text != text) tags[i].text = text;
                tags[i].style.borderBottomColor = r.Color;
            }
            for (int i = racers.Count; i < dots.Count; i++) { Show(dots[i], false); Show(tags[i], false); }
        }

        private static void Show(VisualElement e, bool on)
        {
            var want = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (e.style.display != want) e.style.display = want;
        }

        private void OnDown(PointerDownEvent evt)
        {
            if (pointerId != -1 || !ReferenceEquals(evt.target, root)) return;
            pointerId = evt.pointerId;
            pointerStart = evt.position;
            pointerFired = false;
            root.CapturePointer(evt.pointerId);
        }

        private void OnMove(PointerMoveEvent evt)
        {
            if (evt.pointerId != pointerId || pointerFired) return;
            int dir = PalmHudViewModel.SwipeDir((Vector2)evt.position - pointerStart, root.layout.width);
            if (dir < 0) return;
            pointerFired = true;
            viewModel.Swipe(dir);
        }

        private void OnUp(PointerUpEvent evt)
        {
            if (evt.pointerId != pointerId) return;
            bool fired = pointerFired;
            bool still = ((Vector2)evt.position - pointerStart).magnitude <= root.layout.width * PalmHudViewModel.SwipeThresholdOfWidth;
            root.ReleasePointer(evt.pointerId);
            pointerId = -1;
            //  아래로 끈 것은 아무 방향도 아니다 — 누름으로 치면 엉뚱하게 틀린다.
            if (!fired && still) viewModel.Swipe(PalmHudViewModel.TapDir(evt.position.x, root.layout.width));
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
