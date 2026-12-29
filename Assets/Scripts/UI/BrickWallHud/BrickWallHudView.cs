using System.Collections.Generic;
using LOP.TriGrab.Brick;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 장독 와장창 HUD 화면. 화면 전체가 치기 영역이다 — 작은 장독을 누르거나 옆으로 밀면 그쪽을 친다(<see cref="BrickJarTouch"/>).
    /// 선수 입장 중엔 HUD를 숨기고 제목·예시·선수 이름표만 그린다.
    /// 값은 ViewModel이 계산하고, 이 뷰는 그리기와 화면 좌표 바꾸기만 한다.
    /// </summary>
    public class BrickWallHudView : UIView
    {
        //  콤보 숫자 자리: 화면 가운데에서 왼쪽으로 / 위로(세로 화면에선 가장자리에서 이만큼 안쪽).
        //  시안 화면 크기. 글자·상자는 이 크기에서 정한 값이고, 실제 화면에 맞춰 함께 커진다.
        private const float DesignWidth = 1280f, DesignHeight = 590f;
        //  내 탑의 반 너비(m) — 이 안에 든 남의 이름표는 내 장독 글씨를 가린다.
        private const float MyTowerHalf = 1.75f;
        private const float ComboLeft = 292f, ComboUp = 128f, ComboEdge = 112f;
        //  이보다 좁으면 세로 화면으로 보고, 가운데 글을 양쪽 상자 아래로 내린다.
        private const float NarrowWidth = 860f;
        private const float TagScale = 0.75f;
        private float unit = 1f;
        private int shownCombo = -1;

        private sealed class IntroChipUi
        {
            public VisualElement Chip, Dot;
            public Label Name;
        }

        private sealed class RankRowUi
        {
            public VisualElement Row, Dot, Fill;
            public Label Num, Name, Count, Star;
        }

        private readonly BrickWallHudViewModel viewModel;
        private readonly BrickJarTouch touch = new BrickJarTouch();
        private readonly List<int> fingers = new List<int>(4);
        private readonly List<IntroChipUi> introChipUis = new List<IntroChipUi>();
        private readonly List<RankRowUi> rankUis = new List<RankRowUi>();
        private readonly List<Label> tagLabels = new List<Label>();

        private VisualElement root, stats, rankBox, rankRowsLayer, progressFill, endPill, tagsLayer, vignette;
        private VisualElement comboBox, comboFuse, comboTrack, intro, introChipsLayer, lesson, lessonImage, help;
        private Label remainingText, totalText, timeText, rankText, endText, comboText, helpText, helpExtra;
        private Label noticeText, countText, overtakeText, introTitle, introSub, lostLeft, lostRight;
        private VisualElement lost;
        private Texture2D vignetteTex;
        private IVisualElementScheduledItem tick;
        private Button leave;
        private System.Action onLeave;
        private bool disposed;

        public BrickWallHudView(BrickWallHudViewModel viewModel)
        {
            this.viewModel = viewModel;
        }

        public override UILayer Layer => UILayer.Window;

        public void SetKeyboardBlocked(bool blocked) => viewModel.KeyboardBlocked = blocked;

        public void SetLeaveCallback(System.Action onLeave) => this.onLeave = onLeave;

        public override void OnOpen()
        {
            base.OnOpen();
            root = Root.Q<VisualElement>("brick-hud-root");
            stats = Root.Q<VisualElement>("stats");
            remainingText = Root.Q<Label>("remaining-text");
            totalText = Root.Q<Label>("total-text");
            timeText = Root.Q<Label>("time-text");
            rankText = Root.Q<Label>("rank-text");
            progressFill = Root.Q<VisualElement>("progress-fill");
            endPill = Root.Q<VisualElement>("end-pill");
            endText = Root.Q<Label>("end-text");
            rankBox = Root.Q<VisualElement>("rank-box");
            rankRowsLayer = Root.Q<VisualElement>("rank-rows");
            comboBox = Root.Q<VisualElement>("combo-box");
            comboText = Root.Q<Label>("combo-text");
            comboTrack = Root.Q<VisualElement>("combo-track");
            comboFuse = Root.Q<VisualElement>("combo-fuse");
            lost = Root.Q<VisualElement>("combo-lost");
            lostLeft = Root.Q<Label>("combo-lost-left");
            lostRight = Root.Q<Label>("combo-lost-right");
            help = Root.Q<VisualElement>("help");
            helpText = Root.Q<Label>("help-text");
            helpExtra = Root.Q<Label>("help-extra");
            noticeText = Root.Q<Label>("notice-text");
            countText = Root.Q<Label>("count-text");
            tagsLayer = Root.Q<VisualElement>("tags");
            overtakeText = Root.Q<Label>("overtake-text");
            intro = Root.Q<VisualElement>("intro");
            introTitle = Root.Q<Label>("intro-title");
            introSub = Root.Q<Label>("intro-sub");
            introChipsLayer = Root.Q<VisualElement>("intro-chips");
            lesson = Root.Q<VisualElement>("lesson");
            lessonImage = Root.Q<VisualElement>("lesson-image");
            vignette = Root.Q<VisualElement>("vignette");
            vignetteTex = VignetteTexture();
            vignette.style.backgroundImage = new StyleBackground(vignetteTex);

            root.RegisterCallback<PointerDownEvent>(OnDown);
            root.RegisterCallback<PointerMoveEvent>(OnMove);
            root.RegisterCallback<PointerUpEvent>(OnUp);
            root.RegisterCallback<PointerCancelEvent>(OnCancel);

            leave = Root.Q<Button>("leave-button");
            if (leave != null) leave.clicked += OnLeaveClicked;

            tick = Root.schedule.Execute(_ => Refresh()).Every(0);
        }

        private void Refresh()
        {
            viewModel.Tick(Time.time);
            int key = viewModel.PollKeyboard();
            if (key >= 0) viewModel.PressKey(key, Time.unscaledTime);
            Strike(touch.Hold(Time.unscaledTime, ScreenSize, viewModel.Question));

            bool on = viewModel.Received;
            Show(root, on);
            if (!on) return;
            float w = root.layout.width, h = root.layout.height;
            var panel = Root.panel;
            if (panel == null || float.IsNaN(w) || w <= 0f) return;

            //  입장 중엔 카메라가 돌고 있어 이름표 자리가 의미 없다 — 제목·예시·아래 이름표만.
            bool game = !viewModel.IntroActive;
            unit = Mathf.Sqrt(w / DesignWidth * (h / DesignHeight));
            bool narrow = w / unit < NarrowWidth;
            Fit(intro, w, h);
            Fit(help, w, 0f);
            Fit(noticeText, w, 0f);
            SetScale(stats, unit);
            SetScale(rankBox, unit);
            SetScale(comboBox, unit);
            RefreshIntro();
            Show(stats, game);
            Show(rankBox, game);
            Show(tagsLayer, game);
            RefreshStats();
            RefreshCombo(game, w, h);
            RefreshHelp(game, narrow);
            RefreshRanks();
            RefreshCountdown(h);
            RefreshAlive(game);
            if (game) RefreshTags(panel);
            RefreshNotice(narrow);
        }

        // ── 콤보 ──────────────────────────────────────────

        private void RefreshCombo(bool game, float w, float h)
        {
            int combo = game ? viewModel.Combo : 0;
            bool falling = game && viewModel.LostCombo > 0;
            Show(comboBox, combo > 0 || falling);
            if (combo <= 0 && !falling) return;
            SetPos(comboBox, w * 0.5f - Mathf.Min(ComboLeft * unit, w * 0.5f - ComboEdge * unit), h * 0.5f - ComboUp * unit);

            Show(comboText, combo > 0);
            Show(comboTrack, combo > 0);
            Show(lost, falling);
            if (combo > 0)
            {
                if (shownCombo != combo)
                {
                    shownCombo = combo;
                    comboText.text = BrickWallHudViewModel.Num(combo) + "<size=40%> 콤보</size>";
                }
                SetColor(comboText, viewModel.ComboHot ? ComboGold : Color.white);
                SetScale(comboText, Mathf.Round(viewModel.ComboScale * 40f) / 40f);
                float left = Mathf.Round(viewModel.ComboFuse * 200f) / 2f;
                if (!Mathf.Approximately(comboFuse.style.width.value.value, left)) comboFuse.style.width = Length.Percent(left);
                var heat = Color.Lerp(FuseCold, FuseHot, Mathf.Round(viewModel.ComboFuse * 20f) / 20f);
                if (comboFuse.style.backgroundColor.value != heat) comboFuse.style.backgroundColor = heat;
            }
            if (falling) DropLost(viewModel.LostCombo, viewModel.LostAge / BrickWallHudViewModel.LostSeconds);
        }

        //  시안 크기로 짠 가로 전체 틀: 왼쪽 위를 붙들고 화면에 맞춰 키운다.
        private void Fit(VisualElement e, float w, float h)
        {
            float width = Mathf.Round(w / unit), height = Mathf.Round(h / unit);
            if (!Mathf.Approximately(e.style.width.value.value, width)) e.style.width = width;
            if (h > 0f && !Mathf.Approximately(e.style.height.value.value, height)) e.style.height = height;
            SetScale(e, unit);
        }

        private static readonly Color ComboGold = new Color(1f, 0.839f, 0.251f);
        private static readonly Color FuseCold = new Color(1f, 0.353f, 0.165f), FuseHot = new Color(1f, 0.773f, 0.192f);

        //  끊긴 숫자: 반으로 갈라져 양쪽으로 기울며 떨어진다.
        private void DropLost(int combo, float k)
        {
            string text = BrickWallHudViewModel.Num(combo);
            if (lostLeft.text != text) { lostLeft.text = text; lostRight.text = text; }
            float fall = 130f * k * k;
            lost.style.translate = new Translate(0f, fall);
            lostLeft.parent.style.translate = new Translate(-26f * k, 0f);
            lostRight.parent.style.translate = new Translate(26f * k, 0f);
            lostLeft.parent.style.rotate = new Rotate(new Angle(-50f * k, AngleUnit.Degree));
            lostRight.parent.style.rotate = new Rotate(new Angle(50f * k, AngleUnit.Degree));
            SetOpacity(lost, Mathf.Clamp01((1f - k) * 2.5f));
        }

        // ── 도움 글 ────────────────────────────────────────

        private void RefreshHelp(bool game, bool narrow)
        {
            string text = game ? viewModel.HelpText : "";
            Show(help, text.Length > 0);
            if (text.Length == 0) return;
            if (helpText.text != text) helpText.text = text;
            SetText(helpExtra, viewModel.HelpExtra);
            SetTop(help, (narrow ? 262f : 26f) * unit);
        }

        private static void SetTop(VisualElement e, float top)
        {
            if (!Mathf.Approximately(e.style.top.value.value, top)) e.style.top = top;
        }

        private void OnLeaveClicked() => onLeave?.Invoke();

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

        private void RefreshAlive(bool game)
        {
            if (vignette != null)
            {
                SetOpacity(vignette, game ? viewModel.VignetteAlpha : 0f);
                if (vignette.style.unityBackgroundImageTintColor.value != viewModel.VignetteColor) vignette.style.unityBackgroundImageTintColor = viewModel.VignetteColor;
            }
            if (overtakeText == null) return;
            string text = game ? viewModel.OvertakeText : "";
            Show(overtakeText, text.Length > 0);
            if (text.Length == 0) return;
            bool up = viewModel.OvertakeUp;
            if (overtakeText.text != text) overtakeText.text = text;
            //  시안 pop: 0.4배 → 1.2배로 튀었다 1배, 끝 35%에 사라지며 위로 뜬다(추월 14, 당함 6 px).
            float k = Mathf.Clamp01(viewModel.OvertakeAge / BrickWallHudViewModel.OvertakeSeconds(up));
            float scale = k < 0.15f ? 0.4f + k / 0.15f * 0.8f : k < 0.3f ? 1.2f - (k - 0.15f) / 0.15f * 0.2f : 1f;
            float alpha = k > 0.65f ? 1f - (k - 0.65f) / 0.35f : 1f;
            var c = up ? BrickWallHudViewModel.OvertakeUpColor : BrickWallHudViewModel.OvertakeDownColor;
            SetColor(overtakeText, c);
            float size = up ? 30f : 20f;
            if (!Mathf.Approximately(overtakeText.style.fontSize.value.value, size)) overtakeText.style.fontSize = size;
            float top = (rankBox != null ? rankBox.layout.yMin + rankBox.layout.height * unit : 100f) + 14f - (up ? 14f : 6f) * k;
            if (!Mathf.Approximately(overtakeText.style.top.value.value, top)) overtakeText.style.top = top;
            SetScale(overtakeText, Mathf.Round(scale * 40f) / 40f * unit);
            SetOpacity(overtakeText, alpha);
            float rot = (up ? -0.08f : 0.05f) * Mathf.Rad2Deg;
            if (!Mathf.Approximately(overtakeText.style.rotate.value.angle.value, rot)) overtakeText.style.rotate = new Rotate(new Angle(rot, AngleUnit.Degree));
        }

        /// <summary>가장자리 그림: 흰색(색은 그때그때 입힌다), 알파 = 가장자리 띠 무늬(<see cref="BrickWallAlive.VignetteWeight"/>). 진하기는 요소 투명도로.</summary>
        private static Texture2D VignetteTexture()
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "BrickWall_Vignette", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    px[y * size + x] = new Color(1f, 1f, 1f, BrickWallAlive.VignetteWeight(new Vector2((x + 0.5f) / size, (y + 0.5f) / size)));
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private void RefreshIntro()
        {
            bool on = viewModel.IntroActive;
            Show(intro, on);
            if (!on) return;
            var image = viewModel.LessonImage;
            Show(lesson, image != null);
            if (image != null && lessonImage.style.backgroundImage.value.renderTexture != image)
                lessonImage.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(image));
            SetOpacity(introTitle, viewModel.IntroTitleAlpha);
            SetOpacity(introSub, viewModel.IntroTitleAlpha);
            SetScale(introTitle, Mathf.Round(viewModel.IntroTitleScale * 40f) / 40f);
            var chips = viewModel.IntroChips;
            for (int i = 0; i < chips.Count; i++)
            {
                while (introChipUis.Count <= i) introChipUis.Add(MakeIntroChip());
                var ui = introChipUis[i];
                var c = chips[i];
                //  안 나온 이름표도 자리는 차지한다 — 나올 때 옆 이름표가 밀리지 않게(시안: 자리 순서로 고정).
                if (ui.Chip.style.visibility != (c.Scale > 0f ? Visibility.Visible : Visibility.Hidden))
                    ui.Chip.style.visibility = c.Scale > 0f ? Visibility.Visible : Visibility.Hidden;
                Show(ui.Chip, true);
                SetScale(ui.Chip, Mathf.Round(Mathf.Max(0.01f, c.Scale) * 40f) / 40f);
                SetName(ui.Name, c.Text);
                SetColor(ui.Name, c.Mine ? new Color(1f, 0.824f, 0.247f) : Color.white);
                if (ui.Dot.style.backgroundColor.value != c.Seat)
                {
                    ui.Dot.style.backgroundColor = c.Seat;
                    ui.Chip.style.borderTopColor = c.Seat; ui.Chip.style.borderBottomColor = c.Seat;
                    ui.Chip.style.borderLeftColor = c.Seat; ui.Chip.style.borderRightColor = c.Seat;
                }
            }
            for (int i = chips.Count; i < introChipUis.Count; i++) Show(introChipUis[i].Chip, false);
        }

        private IntroChipUi MakeIntroChip()
        {
            var ui = new IntroChipUi
            {
                Chip = new VisualElement { pickingMode = PickingMode.Ignore },
                Dot = new VisualElement { pickingMode = PickingMode.Ignore },
                Name = new Label { pickingMode = PickingMode.Ignore },
            };
            ui.Chip.AddToClassList("intro-chip");
            ui.Dot.AddToClassList("intro-chip-dot");
            ui.Name.AddToClassList("intro-chip-name");
            ui.Chip.Add(ui.Dot);
            ui.Chip.Add(ui.Name);
            introChipsLayer.Add(ui.Chip);
            return ui;
        }

        private void RefreshStats()
        {
            if (remainingText.text != viewModel.RemainingText) remainingText.text = viewModel.RemainingText;
            SetText(timeText, viewModel.TimeText);
            SetText(endText, viewModel.EndText);
            Show(endPill, viewModel.EndText.Length > 0);
            if (totalText.text != viewModel.TotalText) totalText.text = viewModel.TotalText;
            float pct = Mathf.Round(viewModel.ProgressFraction * 200f) / 2f;
            if (!Mathf.Approximately(progressFill.style.width.value.value, pct)) progressFill.style.width = Length.Percent(pct);
            if (rankText.text != viewModel.RankText) rankText.text = viewModel.RankText;
            if (rankText.ClassListContains("rank-text--first") != viewModel.IsFirst) rankText.EnableInClassList("rank-text--first", viewModel.IsFirst);
        }

        public static void SetOpacity(VisualElement e, float alpha)
        {
            float a = Mathf.Round(alpha * 20f) / 20f;
            //  인라인 값이 아직 없으면(USS 기본 1) 0을 원해도 반드시 써야 한다.
            if (e.style.opacity.keyword == StyleKeyword.Null || !Mathf.Approximately(e.style.opacity.value, a)) e.style.opacity = a;
        }

        private void RefreshRanks()
        {
            var rows = viewModel.Ranks;
            for (int i = 0; i < rows.Count; i++)
            {
                while (rankUis.Count <= i) rankUis.Add(MakeRankRow());
                var ui = rankUis[i];
                var r = rows[i];
                Show(ui.Row, true);
                SetText(ui.Num, BrickWallHudViewModel.Num(r.Rank));
                if (ui.Num.ClassListContains("rank-num--first") != (i == 0)) ui.Num.EnableInClassList("rank-num--first", i == 0);
                if (ui.Row.ClassListContains("rank-row--me") != r.Mine) ui.Row.EnableInClassList("rank-row--me", r.Mine);
                //  바뀐 자리로 미끄러져 간다(줄 높이 22).
                float slide = Mathf.Round(r.Slide * 22f * 2f) / 2f;
                if (!Mathf.Approximately(ui.Row.style.translate.value.y.value, slide)) ui.Row.style.translate = new Translate(0f, slide);
                float flash = r.Mine ? Mathf.Round(viewModel.RankFlash * 20f) / 20f : 0f;
                if (flash > 0f)
                {
                    var fc = viewModel.OvertakeUp ? new Color(0.239f, 0.863f, 0.518f, 0.16f + 0.4f * flash) : new Color(1f, 0.42f, 0.42f, 0.16f + 0.35f * flash);
                    if (ui.Row.style.backgroundColor.value != fc) ui.Row.style.backgroundColor = fc;
                }
                else if (ui.Row.style.backgroundColor.keyword != StyleKeyword.Null) ui.Row.style.backgroundColor = StyleKeyword.Null;
                var seatColor = TriGrabPalette.Seat(r.Seat);
                if (ui.Dot.style.backgroundColor.value != seatColor) { ui.Dot.style.backgroundColor = seatColor; ui.Fill.style.backgroundColor = seatColor; }
                SetName(ui.Name, r.Name);
                float pct = Mathf.Round(r.Progress * 100f);
                if (!Mathf.Approximately(ui.Fill.style.width.value.value, pct)) ui.Fill.style.width = Length.Percent(pct);
                string count = r.Done ? "🏁" : BrickWallHudViewModel.Num(r.Remaining);
                if (ui.Count.text != count) ui.Count.text = count;
                Show(ui.Star, r.Stunned);
            }
            for (int i = rows.Count; i < rankUis.Count; i++) Show(rankUis[i].Row, false);
        }

        private RankRowUi MakeRankRow()
        {
            var ui = new RankRowUi
            {
                Row = new VisualElement { pickingMode = PickingMode.Ignore },
                Dot = new VisualElement { pickingMode = PickingMode.Ignore },
                Fill = new VisualElement { pickingMode = PickingMode.Ignore },
                Num = new Label { pickingMode = PickingMode.Ignore },
                Name = new Label { pickingMode = PickingMode.Ignore },
                Count = new Label { pickingMode = PickingMode.Ignore },
                Star = new Label("★") { pickingMode = PickingMode.Ignore },
            };
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            ui.Row.AddToClassList("rank-row");
            ui.Num.AddToClassList("rank-num");
            ui.Dot.AddToClassList("rank-dot");
            ui.Name.AddToClassList("rank-name");
            bar.AddToClassList("rank-bar");
            ui.Fill.AddToClassList("rank-bar-fill");
            ui.Count.AddToClassList("rank-count");
            ui.Star.AddToClassList("rank-star");
            bar.Add(ui.Fill);
            ui.Row.Add(ui.Num); ui.Row.Add(ui.Dot); ui.Row.Add(ui.Name); ui.Row.Add(bar); ui.Row.Add(ui.Count); ui.Row.Add(ui.Star);
            rankRowsLayer.Add(ui.Row);
            return ui;
        }

        private static void SetText(Label label, string text)
        {
            if (label.text != text) label.text = text;
            Show(label, text.Length > 0);
        }

        private void RefreshCountdown(float h)
        {
            string text = viewModel.CountText.Length > 0 ? viewModel.CountText : viewModel.WaitingText;
            bool on = text.Length > 0;
            Show(countText, on);
            if (!on) return;
            bool waiting = viewModel.CountText.Length == 0;
            if (countText.text != text) countText.text = text;
            if (countText.ClassListContains("count-text--waiting") != waiting) countText.EnableInClassList("count-text--waiting", waiting);
            var color = waiting ? Color.white : viewModel.CountIsGo ? new Color(1f, 0.624f, 0.11f) : new Color(1f, 0.824f, 0.247f);
            SetColor(countText, color);
            //  대기 글은 입장 예시 위(제목 자리)에, 3·2·1은 탑 위쪽에.
            float y = waiting ? 66f * unit : 0.33f * h;
            if (!Mathf.Approximately(countText.style.top.value.value, y)) countText.style.top = y;
            SetScale(countText, Mathf.Round(viewModel.CountScale * 40f) / 40f * (waiting ? unit : 1f));
            SetOpacity(countText, viewModel.CountAlpha);
            float rot = viewModel.CountIsGo ? -3.4f : 0f;
            if (!Mathf.Approximately(countText.style.rotate.value.angle.value, rot)) countText.style.rotate = new Rotate(new Angle(rot, AngleUnit.Degree));
        }

        private void RefreshTags(IPanel panel)
        {
            var camera = viewModel.Camera;
            var tags = viewModel.Tags;
            //  내 탑 뒤에 선 남의 이름표는 내 장독 글씨 위에 겹친다 — 숨긴다.
            float hideFrom = 0f, hideTo = 0f, hideBelow = float.MaxValue;
            if (camera != null && viewModel.TryMyTower(out var mine))
            {
                var half = camera.transform.right * MyTowerHalf;
                if (ToPanel(panel, camera, mine - half, out var a) && ToPanel(panel, camera, mine + half, out var b))
                {
                    hideFrom = a.x; hideTo = b.x; hideBelow = a.y;
                }
            }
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
                visible = visible && !(at.x > hideFrom && at.x < hideTo && at.y > hideBelow)
                    && !(viewModel.Combo > 0 && Mathf.Abs(at.x - comboBox.style.left.value.value) < 120f * unit && Mathf.Abs(at.y - comboBox.style.top.value.value) < 75f * unit);
                Show(label, visible);
                if (!visible) continue;
                SetPos(label, at.x, at.y);
                SetScale(label, unit * TagScale);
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

        private static bool ToPanel(IPanel panel, Camera camera, Vector3 world, out Vector2 at)
        {
            at = default;
            if (camera.WorldToScreenPoint(world).z <= 0f) return false;
            at = RuntimePanelUtils.CameraTransformWorldToPanel(panel, world, camera);
            return true;
        }

        private void RefreshNotice(bool narrow)
        {
            string text = viewModel.Notice;
            Show(noticeText, text.Length > 0);
            if (text.Length == 0) return;
            if (noticeText.text != text) noticeText.text = text;
            SetTop(noticeText, (narrow ? 340f : 100f) * unit);
            var c = viewModel.NoticeColor;
            SetColor(noticeText, new Color(c.r, c.g, c.b, Mathf.Round(viewModel.NoticeAlpha * 20f) / 20f));
        }

        /// <summary>치기 영역(뿌리) 자신이 눌렸을 때만 받는다 — 나가기 버튼 같은 자식 누름을 가로채 캡처하면 버튼이 안 눌린다.</summary>
        public static bool AcceptsPointerDown(IEventHandler target, VisualElement root) => ReferenceEquals(target, root);

        //  긴 이름은 USS max-width에서 "..."으로 자른다. 라벨 글자는 잘린 글자라 원문은 userData로 비교한다.
        private static void SetName(Label label, string full)
        {
            if (Equals(label.userData, full)) return;
            label.userData = full;
            LOP.UI.KitEllipsis.SetText(label, full);
        }

        // ── 손가락 ────────────────────────────────────────

        private static Vector2 ScreenSize => new Vector2(Screen.width, Screen.height);

        //  패널 자리(왼쪽 위 원점) → 화면 픽셀(왼쪽 아래 원점). 장독 자리와 끌기 거리를 화면 픽셀로 재기 때문이다.
        private Vector2 ToScreen(Vector2 panel)
        {
            var size = Root.panel.visualTree.layout.size;
            return new Vector2(panel.x / size.x * Screen.width, (1f - panel.y / size.y) * Screen.height);
        }

        private void OnDown(PointerDownEvent evt)
        {
            if (!AcceptsPointerDown(evt.target, root)) return;
            if (!fingers.Contains(evt.pointerId)) fingers.Add(evt.pointerId);
            root.CapturePointer(evt.pointerId);
            var at = ToScreen(evt.position);
            Strike(touch.Down(evt.pointerId, at, Time.unscaledTime, ScreenSize, viewModel.Question, viewModel.BigFront, viewModel.PressJar(at, Time.unscaledTime)));
        }

        private void OnMove(PointerMoveEvent evt)
        {
            if (fingers.Contains(evt.pointerId))
                Strike(touch.Move(evt.pointerId, ToScreen(evt.position), Time.unscaledTime, ScreenSize, viewModel.Question));
        }

        private void OnUp(PointerUpEvent evt)
        {
            if (!fingers.Remove(evt.pointerId)) return;
            root.ReleasePointer(evt.pointerId);
            Strike(touch.Up(evt.pointerId, ToScreen(evt.position), Time.unscaledTime, ScreenSize, viewModel.Question));
        }

        private void OnCancel(PointerCancelEvent evt)
        {
            if (!fingers.Remove(evt.pointerId)) return;
            root.ReleasePointer(evt.pointerId);
            touch.Cancel(evt.pointerId);
        }

        private void Strike(int dir)
        {
            if (dir >= 0) viewModel.Strike(dir);
        }

        protected override void Dispose(bool disposing)
        {
            if (!disposed)
            {
                disposed = true;
                if (disposing)
                {
                    tick?.Pause();
                    touch.Clear();
                    BrickWallLook.Kill(vignetteTex);
                    if (leave != null) leave.clicked -= OnLeaveClicked;
                    viewModel.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }
}
