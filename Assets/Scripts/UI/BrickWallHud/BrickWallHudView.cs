using System.Collections.Generic;
using LOP.TriGrab.Brick;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 벽 허물기 HUD 화면. 화면 전체가 쓸기 영역이다(끌면 그 방향, 짧게 누르면 눌린 판의 방향). 판 넷은 내 맨 아래 벽돌 양옆에 붙는다.
    /// 선수 입장 중엔 판 넷·HUD 상자·이름표를 숨기고 위 제목과 아래 선수 이름표만 그린다.
    /// 막판엔 화면 가장자리 띠만 심장 박자로 붉게 어두워지고, 추월하면 순위표 아래 "추월!"·"추월당함"과 내 줄 번쩍임, 순위표 줄은 바뀐 자리로 미끄러진다.
    /// 판이 끝나면 판 넷·쓸기 안내를 거둔다(카메라가 1등 탑으로 간다).
    /// 값은 ViewModel이 계산하고, 이 뷰는 그리기와 화면 좌표 바꾸기만 한다.
    /// </summary>
    public class BrickWallHudView : UIView
    {
        private readonly BrickWallHudViewModel viewModel;

        private VisualElement root;
        private VisualElement band;
        private Label bandText;
        private Label endText, remainingText, timeText, stunText, noticeText, bandBadge, countText;
        private Label totalText, rankText, comboText, maxComboText, tierLine, zapToast;
        private VisualElement zapIcon;
        private VisualElement comboFlame, hitFx;
        private bool flameOn;
        private int fxFlame;
        private Vector2 fxBrick;
        private bool fxHaveBrick, fxBusy;
        private readonly Vector2[] streakPoints = new Vector2[BrickWallHitGrade.StreakSteps + 1];
        private readonly List<Rect> streakBlocked = new List<Rect>(5);
        private uint fxNoise = 24680u;
        private System.Func<float> fxRand;
        private static readonly Color RemainingBumpColor = new Color(1f, 0.953f, 0.69f);
        private static readonly Color FlameOrange = new Color(1f, 0.478f, 0.18f), FlamePurple = new Color(0.608f, 0.427f, 1f);
        private static readonly Color StreakCore = new Color(0.902f, 0.984f, 1f), StreakGlow = new Color(0.624f, 0.902f, 1f);
        private Label whyWord, whyInk, introTitle, introSub, overtakeText;
        private VisualElement vignette;
        private Texture2D vignetteTex;
        private VisualElement endPill, progressFill, whyCard, whyDot, hint, rankRowsLayer;
        private VisualElement stats, comboBox, rankBox, intro, introChipsLayer;
        private readonly List<IntroChipUi> introChipUis = new List<IntroChipUi>();
        private sealed class IntroChipUi
        {
            public VisualElement Chip, Dot;
            public Label Name;
        }
        private readonly List<RankRowUi> rankUis = new List<RankRowUi>();
        private Vector2 hintBrick;
        private float hintFaceHalf;
        private bool hintActive;
        private sealed class RankRowUi
        {
            public VisualElement Row, Dot, Fill;
            public Label Num, Name, Count, Star;
        }
        private readonly VisualElement[] panelBoxes = new VisualElement[4];
        private readonly Label[] panelWords = new Label[4];
        private VisualElement tagsLayer;
        private readonly List<Label> tagLabels = new List<Label>();
        private readonly Vector2[] panelCenters = new Vector2[4];
        private IVisualElementScheduledItem tick;
        private Button leave;
        private System.Action onLeave;
        private int pointerId = -1;
        private Vector2 pointerStart;
        private bool pointerFired;
        private bool disposed;
        private bool panelsShown;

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
            band = Root.Q<VisualElement>("band");
            bandText = Root.Q<Label>("band-text");
            endText = Root.Q<Label>("end-text");
            remainingText = Root.Q<Label>("remaining-text");
            bandBadge = Root.Q<Label>("band-badge");
            endPill = Root.Q<VisualElement>("end-pill");
            countText = Root.Q<Label>("count-text");
            totalText = Root.Q<Label>("total-text");
            rankText = Root.Q<Label>("rank-text");
            comboText = Root.Q<Label>("combo-text");
            maxComboText = Root.Q<Label>("max-combo-text");
            //  글자 ⚡는 안드로이드 글꼴에 없어 □가 될 수 있다 — 그린 번개 모양을 "연속 N" 앞에 둔다.
            var captionParent = maxComboText.parent;
            int captionAt = captionParent.IndexOf(maxComboText);
            var captionRow = new VisualElement { pickingMode = PickingMode.Ignore };
            captionRow.style.flexDirection = FlexDirection.Row;
            captionRow.style.alignItems = Align.Center;
            zapIcon = new VisualElement { pickingMode = PickingMode.Ignore };
            zapIcon.style.width = 10f;
            zapIcon.style.height = 12f;
            zapIcon.style.marginRight = 2f;
            zapIcon.style.display = DisplayStyle.None;
            zapIcon.generateVisualContent += DrawZapIcon;
            captionRow.Add(zapIcon);
            captionParent.Insert(captionAt, captionRow);
            captionRow.Add(maxComboText);
            zapToast = Root.Q<Label>("zap-toast");
            comboFlame = Root.Q<VisualElement>("combo-flame");
            if (comboFlame != null) comboFlame.generateVisualContent += DrawFlame;
            hitFx = Root.Q<VisualElement>("hit-fx");
            if (hitFx != null) hitFx.generateVisualContent += DrawHitFx;
            tierLine = Root.Q<Label>("tier-line");
            progressFill = Root.Q<VisualElement>("progress-fill");
            rankRowsLayer = Root.Q<VisualElement>("rank-rows");
            whyCard = Root.Q<VisualElement>("why-card");
            whyWord = Root.Q<Label>("why-word");
            whyInk = Root.Q<Label>("why-ink");
            whyDot = Root.Q<VisualElement>("why-dot");
            hint = Root.Q<VisualElement>("hint");
            hint.generateVisualContent += DrawHint;
            stats = Root.Q<VisualElement>("stats");
            comboBox = Root.Q<VisualElement>("combo-box");
            rankBox = Root.Q<VisualElement>("rank-box");
            intro = Root.Q<VisualElement>("intro");
            introTitle = Root.Q<Label>("intro-title");
            introSub = Root.Q<Label>("intro-sub");
            introChipsLayer = Root.Q<VisualElement>("intro-chips");
            timeText = Root.Q<Label>("time-text");
            stunText = Root.Q<Label>("stun-text");
            noticeText = Root.Q<Label>("notice-text");
            tagsLayer = Root.Q<VisualElement>("tags");
            vignette = Root.Q<VisualElement>("vignette");
            overtakeText = Root.Q<Label>("overtake-text");
            if (vignette != null)
            {
                vignetteTex = VignetteTexture();
                vignette.style.backgroundImage = new StyleBackground(vignetteTex);
            }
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

            //  입장 중엔 카메라가 돌고 있어 판·이름표 자리가 의미 없다 — 제목·아래 이름표만.
            bool game = !viewModel.IntroActive;
            RefreshIntro();
            Show(stats, game);
            Show(comboBox, game);
            Show(rankBox, game);
            Show(tagsLayer, game);
            Vector2 pixels = default;
            bool haveBrick = game && viewModel.TryMyBottomBrickScreen(out pixels);
            Vector2 brick = default;
            if (haveBrick) brick = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(pixels.x, Screen.height - pixels.y));
            RefreshBand(game);
            RefreshStats();
            RefreshCombo();
            RefreshRanks();
            bool playing = haveBrick && !viewModel.Over;
            RefreshPanels(playing, brick, w, h);
            RefreshStun(playing, brick, h);
            RefreshCountdown(haveBrick, brick, h);
            RefreshHint(playing, brick);
            RefreshAlive(game);
            RefreshHitFx(game, haveBrick, brick);
            if (game) RefreshTags(panel);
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

        private void RefreshAlive(bool game)
        {
            if (vignette != null) SetOpacity(vignette, game ? viewModel.VignetteAlpha : 0f);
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
            float top = (rankBox != null ? rankBox.layout.yMax : 100f) + 14f - (up ? 14f : 6f) * k;
            if (!Mathf.Approximately(overtakeText.style.top.value.value, top)) overtakeText.style.top = top;
            SetScale(overtakeText, Mathf.Round(scale * 40f) / 40f);
            SetOpacity(overtakeText, alpha);
            float rot = (up ? -0.08f : 0.05f) * Mathf.Rad2Deg;
            if (!Mathf.Approximately(overtakeText.style.rotate.value.angle.value, rot)) overtakeText.style.rotate = new Rotate(new Angle(rot, AngleUnit.Degree));
        }

        /// <summary>가장자리 어둠 그림: 막판 색, 알파 = 가장자리 띠 무늬(<see cref="BrickWallAlive.VignetteWeight"/>). 진하기는 요소 투명도로.</summary>
        private static Texture2D VignetteTexture()
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "BrickWall_Vignette", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var c = BrickWallAlive.VignetteColor;
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    px[y * size + x] = new Color(c.r, c.g, c.b, BrickWallAlive.VignetteWeight(new Vector2((x + 0.5f) / size, (y + 0.5f) / size)));
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private void RefreshIntro()
        {
            bool on = viewModel.IntroActive;
            Show(intro, on);
            if (!on) return;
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

        private void RefreshBand(bool game)
        {
            if (bandText.text != viewModel.Band) bandText.text = viewModel.Band;
            Show(band, game && viewModel.Band.Length > 0);
            bool flash = viewModel.Flash > 0f;
            if (band.ClassListContains("band--flash") != flash) band.EnableInClassList("band--flash", flash);
            SetScale(bandText, 1f + Mathf.Round(viewModel.Flash * 20f) / 20f * 0.15f);
            if (bandBadge.ClassListContains("band-badge--on") != viewModel.BadgeVisible) bandBadge.EnableInClassList("band-badge--on", viewModel.BadgeVisible);
        }

        private void RefreshStats()
        {
            if (remainingText.text != viewModel.RemainingText) remainingText.text = viewModel.RemainingText;
            float bump = viewModel.RemainingBump;
            SetScale(remainingText, Mathf.Round(bump * 20f) / 20f);
            SetColor(remainingText, bump > 1f ? RemainingBumpColor : Color.white);
            SetText(timeText, viewModel.TimeText);
            SetText(endText, viewModel.EndText);
            Show(endPill, viewModel.EndText.Length > 0);
            if (totalText.text != viewModel.TotalText) totalText.text = viewModel.TotalText;
            float pct = Mathf.Round(viewModel.ProgressFraction * 200f) / 2f;
            if (!Mathf.Approximately(progressFill.style.width.value.value, pct)) progressFill.style.width = Length.Percent(pct);
            if (rankText.text != viewModel.RankText) rankText.text = viewModel.RankText;
            if (rankText.ClassListContains("rank-text--first") != viewModel.IsFirst) rankText.EnableInClassList("rank-text--first", viewModel.IsFirst);
        }

        private void RefreshCombo()
        {
            if (comboText.text != viewModel.ComboText) comboText.text = viewModel.ComboText;
            SetColor(comboText, viewModel.ComboColor);
            SetScale(comboText, Mathf.Round(viewModel.ComboPulse * 20f) / 20f);
            //  번개가 2번 이상 이어지면 "최고 N" 자리에 그린 번개 + "연속 N"(하늘색).
            bool zap = viewModel.ZapCaption;
            string caption = zap ? viewModel.ZapCaptionText : viewModel.MaxComboText;
            if (maxComboText.text != caption) maxComboText.text = caption;
            Show(zapIcon, zap);
            SetColor(maxComboText, zap ? BrickWallHudViewModel.ZapColor : new Color(141f / 255f, 130f / 255f, 181f / 255f));
            int flame = viewModel.FlameLevel;
            if (comboFlame != null)
            {
                Show(comboFlame, flame > 0);
                fxFlame = flame;
                flameOn = flame > 0;
                if (flameOn) comboFlame.MarkDirtyRepaint();
            }
            bool tier = viewModel.TierLine.Length > 0;
            Show(tierLine, tier);
            if (tier)
            {
                if (tierLine.text != viewModel.TierLine) tierLine.text = viewModel.TierLine;
                SetColor(tierLine, viewModel.TierLineColor);
                SetOpacity(tierLine, viewModel.TierLineAlpha);
            }
        }

        // ---------------------------------------------------------------- 매 타격(시안 v7)

        private void RefreshHitFx(bool game, bool haveBrick, Vector2 brick)
        {
            fxHaveBrick = game && haveBrick;
            fxBrick = brick;
            //  그릴 것이 있거나 막 끝났을 때만 다시 그린다.
            bool busy = viewModel.Chips.Count > 0 || (viewModel.StreakAge > 0f && viewModel.StreakAge < BrickWallHitGrade.StreakSeconds);
            if (hitFx != null && (busy || fxBusy)) hitFx.MarkDirtyRepaint();
            fxBusy = busy;
            if (zapToast == null) return;
            string text = game ? viewModel.ZapToastText : "";
            Show(zapToast, text.Length > 0);
            if (text.Length == 0) return;
            if (zapToast.text != text) zapToast.text = text;
            //  시안 pop: 0.4배 → 1.2배로 튀었다 1배, 끝 35%에 사라지며 10 px 떠오른다.
            float k = Mathf.Clamp01(viewModel.ZapToastAge / BrickWallHudViewModel.ZapToastSeconds);
            float scale = k < 0.15f ? 0.4f + k / 0.15f * 0.8f : k < 0.3f ? 1.2f - (k - 0.15f) / 0.15f * 0.2f : 1f;
            float alpha = k > 0.65f ? 1f - (k - 0.65f) / 0.35f : 1f;
            float top = 384f - 10f * k;
            if (!Mathf.Approximately(zapToast.style.top.value.value, top)) zapToast.style.top = top;
            SetScale(zapToast, Mathf.Round(scale * 40f) / 40f);
            SetOpacity(zapToast, alpha);
        }

        private float FxRand()
        {
            fxNoise = fxNoise * 1664525u + 1013904223u;
            return ((fxNoise >> 8) & 0xFFFF) / 65536f;
        }

        private void DrawZapIcon(MeshGenerationContext mgc)
        {
            var p = mgc.painter2D;
            p.fillColor = BrickWallHudViewModel.ZapColor;
            p.BeginPath();
            p.MoveTo(new Vector2(6f, 0f));
            p.LineTo(new Vector2(0f, 7f));
            p.LineTo(new Vector2(4f, 7f));
            p.LineTo(new Vector2(3f, 12f));
            p.LineTo(new Vector2(10f, 4f));
            p.LineTo(new Vector2(6f, 4f));
            p.ClosePath();
            p.Fill();
        }

        private void DrawHitFx(MeshGenerationContext mgc)
        {
            var p = mgc.painter2D;
            var area = hitFx.contentRect;
            if (area.width <= 0f || !fxHaveBrick) return;
            DrawChips(p, area);
            DrawStreak(p, area);
        }

        //  깨진 조각이 얼굴판 옆에서 솟았다가 '남은 벽돌' 숫자로 날아간다(시안 drawChips — 꼬리 둘은 옅게).
        private void DrawChips(Painter2D p, Rect area)
        {
            var list = viewModel.Chips;
            if (list.Count == 0 || remainingText == null) return;
            var target = hitFx.WorldToLocal(remainingText.worldBound.center);
            float now = Time.time, lift = BrickChipCounter.Lift(area.height);
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                float k = BrickChipCounter.Progress(c, now);
                if (k < 0f || k >= 1f) continue;
                var start = BrickChipCounter.StartOf(fxBrick, c.Side, area.width, area.height);
                for (int g = 2; g >= 0; g--)
                {
                    float kk = k - g * 0.06f;
                    if (kk < 0f) continue;
                    var at = BrickChipCounter.Path(start, target, lift, kk);
                    float a = g > 0 ? 0.25f : 1f, sc = 1f - 0.35f * kk;
                    RoundedChip(p, at, c.Rot + kk * 9f, BrickChipCounter.ChipWidth * sc, BrickChipCounter.ChipHeight * sc, 5f * sc,
                        new Color(c.Color.r, c.Color.g, c.Color.b, a), new Color(1f, 1f, 1f, a), 3f * sc);
                }
            }
        }

        private static void RoundedChip(Painter2D p, Vector2 at, float rot, float w, float h, float r, Color fill, Color stroke, float width)
        {
            float cs = Mathf.Cos(rot), sn = Mathf.Sin(rot);
            Vector2 Corner(float x, float y) => at + new Vector2(x * cs - y * sn, x * sn + y * cs);
            var c0 = Corner(-w * 0.5f, -h * 0.5f);
            var c1 = Corner(w * 0.5f, -h * 0.5f);
            var c2 = Corner(w * 0.5f, h * 0.5f);
            var c3 = Corner(-w * 0.5f, h * 0.5f);
            p.BeginPath();
            p.MoveTo((c0 + c1) * 0.5f);
            p.ArcTo(c1, c2, r);
            p.ArcTo(c2, c3, r);
            p.ArcTo(c3, c0, r);
            p.ArcTo(c0, c1, r);
            p.ClosePath();
            p.fillColor = fill;
            p.Fill();
            p.strokeColor = stroke;
            p.lineWidth = width;
            p.Stroke();
        }

        //  내 번개: 친 자리에서 화면 바깥쪽으로 굵은 번개 줄기 넷(0.2초). 얼굴판·판 넷 앞에서 멈춘다.
        private void DrawStreak(Painter2D p, Rect area)
        {
            float age = viewModel.StreakAge;
            if (age <= 0f || age >= BrickWallHitGrade.StreakSeconds) return;
            var camera = viewModel.Camera;
            var panel = Root.panel;
            if (camera == null || panel == null || !ToPanel(panel, camera, viewModel.StreakWorld, out var hit)) return;
            streakBlocked.Clear();
            if (panelsShown)
            {
                var guard = BrickWallPopLayout.PanelHalfGuard;
                foreach (var c in panelCenters) streakBlocked.Add(new Rect(c - guard, guard * 2f));
            }
            if (viewModel.TryMyFaceScreenRect(out var face))
            {
                var a = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(face.xMin, Screen.height - face.yMax));
                var b = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(face.xMax, Screen.height - face.yMin));
                streakBlocked.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)));
            }
            float outSign = hit.x >= fxBrick.x ? 1f : -1f, unit = area.height / 585f, alpha = 1f - age / BrickWallHitGrade.StreakSeconds;
            p.lineJoin = LineJoin.Round;
            p.lineCap = LineCap.Round;
            for (int i = 0; i < BrickWallHitGrade.StreakBranches; i++)
            {
                fxRand ??= FxRand;   //  가지마다 델리게이트를 새로 만들지 않게 한 번만
                int n = BrickWallHitGrade.Streak(hit, outSign, i, unit, fxRand, streakPoints, streakBlocked);
                if (n < 2) continue;
                //  은은한 빛 한 겹(시안 그림자 흐림 대신) 위에 흰 줄기.
                StrokeLine(p, n, new Color(StreakGlow.r, StreakGlow.g, StreakGlow.b, 0.3f * alpha), 3.5f * unit * 2.2f);
                StrokeLine(p, n, new Color(StreakCore.r, StreakCore.g, StreakCore.b, alpha), 3.5f * unit);
            }
        }

        private void StrokeLine(Painter2D p, int n, Color color, float width)
        {
            p.strokeColor = color;
            p.lineWidth = width;
            p.BeginPath();
            p.MoveTo(streakPoints[0]);
            for (int j = 1; j < n; j++) p.LineTo(streakPoints[j]);
            p.Stroke();
        }

        //  콤보 10 이상: 숫자 뒤 작은 불꽃 다섯이 일렁인다(시안 drawHud — 20 이상 보라, 더 높이).
        private void DrawFlame(MeshGenerationContext mgc)
        {
            if (!flameOn || comboText == null) return;
            var p = mgc.painter2D;
            var center = comboFlame.WorldToLocal(comboText.worldBound.center);
            float cx = comboFlame.contentRect.width * 0.5f, baseY = center.y + 17f, t = Time.time;
            var color = fxFlame >= 2 ? FlamePurple : FlameOrange;
            p.fillColor = new Color(color.r, color.g, color.b, 0.75f);
            for (int i = 0; i < 5; i++)
            {
                float fx = cx - 32f + i * 16f, fh = 14f + 8f * Mathf.Abs(Mathf.Sin(t * 9f + i * 1.7f)) + (fxFlame >= 2 ? 6f : 0f);
                p.BeginPath();
                p.MoveTo(new Vector2(fx - 8f, baseY));
                p.QuadraticCurveTo(new Vector2(fx - 6f, baseY - fh * 0.6f), new Vector2(fx, baseY - fh));
                p.QuadraticCurveTo(new Vector2(fx + 6f, baseY - fh * 0.6f), new Vector2(fx + 8f, baseY));
                p.ClosePath();
                p.Fill();
            }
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

        private void RefreshPanels(bool haveBrick, Vector2 brick, float w, float h)
        {
            var specs = viewModel.Panels;
            bool show = specs != null && haveBrick;
            panelsShown = show;
            if (show) BrickWallHudViewModel.PanelCenters(brick, w, h, panelCenters);
            bool flash = viewModel.Flash > 0f;
            float baseScale = 1f + Mathf.Round(viewModel.Flash * 20f) / 20f * 0.06f;
            for (int i = 0; i < 4; i++)
            {
                Show(panelBoxes[i], show);
                if (!show) continue;
                var spec = specs[i];
                bool pressed = viewModel.PressDir == i;
                float age = pressed ? viewModel.PressAge : 99f;
                var border = pressed ? BrickWallHudViewModel.PressBorder(age, viewModel.PressOk) : null;
                SetPos(panelBoxes[i], panelCenters[i].x - 85f, panelCenters[i].y - 43f);
                SetScale(panelBoxes[i], baseScale * (pressed ? Mathf.Round(BrickWallHudViewModel.PressScale(age) * 40f) / 40f : 1f));
                bool ok = border.HasValue && viewModel.PressOk, bad = border.HasValue && !viewModel.PressOk;
                if (panelBoxes[i].ClassListContains("panel--ok") != ok) panelBoxes[i].EnableInClassList("panel--ok", ok);
                if (panelBoxes[i].ClassListContains("panel--bad") != bad) panelBoxes[i].EnableInClassList("panel--bad", bad);
                if (panelBoxes[i].ClassListContains("panel--flash") != (flash && !border.HasValue)) panelBoxes[i].EnableInClassList("panel--flash", flash && !border.HasValue);
                if (panelWords[i].text != spec.Text) panelWords[i].text = spec.Text;
                SetColor(panelWords[i], spec.TextColor);
                if (panelWords[i].ClassListContains("panel-word--junk") != spec.Junk) panelWords[i].EnableInClassList("panel-word--junk", spec.Junk);
            }
        }

        //  "기절!"은 내 맨 아래 벽돌 위(맨 아래 벽돌과 판 넷은 안 가린다), 설명 카드는 판 아래.
        private void RefreshStun(bool haveBrick, Vector2 brick, float h)
        {
            bool stun = viewModel.Stunned && haveBrick;
            Show(stunText, stun);
            var cell = viewModel.WhyCell;
            bool why = stun && cell != null;
            Show(whyCard, why);
            if (!stun) return;
            SetPos(stunText, brick.x, brick.y - 0.17f * h);
            if (why)
            {
                string word = "「" + TriGrabPalette.ColorName(cell.Word) + "」";
                if (whyWord.text != word) whyWord.text = word;
                string ink = TriGrabPalette.ColorName(cell.Ink);
                if (whyInk.text != ink) whyInk.text = ink;
                var c = TriGrabPalette.Ink(cell.Ink);
                SetColor(whyInk, c);
                if (whyDot.style.backgroundColor.value != c) whyDot.style.backgroundColor = c;
                SetPos(whyCard, brick.x, brick.y + BrickWallHudViewModel.PanelOffsetBottom * h + 60f);
            }
        }

        private void RefreshCountdown(bool haveBrick, Vector2 brick, float h)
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
            //  위쪽 벽돌 자리에 띄운다 — 맨 아래 벽돌과 판 넷 위, 쓸기 안내 줄 위.
            float y = haveBrick ? Mathf.Max(150f, brick.y - 0.33f * h) : 0.35f * h;
            if (!Mathf.Approximately(countText.style.top.value.value, y)) countText.style.top = y;
            SetScale(countText, Mathf.Round(viewModel.CountScale * 40f) / 40f);
            SetOpacity(countText, viewModel.CountAlpha);
            float rot = viewModel.CountIsGo ? -3.4f : 0f;
            if (!Mathf.Approximately(countText.style.rotate.value.angle.value, rot)) countText.style.rotate = new Rotate(new Angle(rot, AngleUnit.Degree));
        }

        //  쓸기 안내: 맨 아래 벽돌 얼굴판 옆 가장자리 바깥 → 판 쪽으로 가는 점선(처음 몇 초만).
        private void RefreshHint(bool haveBrick, Vector2 brick)
        {
            bool on = viewModel.HintVisible && haveBrick && panelsShown;
            Show(hint, on);
            hintActive = on;
            if (!on) return;
            hintBrick = brick;
            hintFaceHalf = 110f;
            var panel = Root.panel;
            if (panel != null && viewModel.TryMyFaceScreenRect(out var face))
            {
                float left = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(face.xMin, Screen.height - face.center.y)).x;
                float right = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(face.xMax, Screen.height - face.center.y)).x;
                hintFaceHalf = Mathf.Max(hintFaceHalf, (right - left) * 0.5f);
            }
            hint.MarkDirtyRepaint();
        }

        private void DrawHint(MeshGenerationContext mgc)
        {
            if (!hintActive) return;
            var p = mgc.painter2D;
            float t = Time.time;
            float alpha = 0.22f + 0.18f * Mathf.Sin(t * 5f);
            p.strokeColor = new Color(1f, 1f, 1f, alpha);
            p.lineWidth = 4f;
            p.lineCap = LineCap.Butt;
            for (int i = 0; i < 4; i++)
            {
                var from = BrickWallHudViewModel.HintFrom(hintBrick, hintFaceHalf, i);
                var to = BrickWallHudViewModel.HintTo(panelCenters[i], i);
                var dir = to - from;
                float len = dir.magnitude;
                if (len < 1f) continue;
                dir /= len;
                float offset = (t * 30f) % 17f;
                for (float d = -offset; d < len; d += 17f)
                {
                    float a = Mathf.Max(0f, d), b = Mathf.Min(len, d + 8f);
                    if (b <= a) continue;
                    p.BeginPath();
                    p.MoveTo(from + dir * a);
                    p.LineTo(from + dir * b);
                    p.Stroke();
                }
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
                    BrickWallLook.Kill(vignetteTex);
                    if (hint != null) hint.generateVisualContent -= DrawHint;
                    if (comboFlame != null) comboFlame.generateVisualContent -= DrawFlame;
                    if (hitFx != null) hitFx.generateVisualContent -= DrawHitFx;
                    if (leave != null) leave.clicked -= OnLeaveClicked;
                    viewModel.Dispose();
                }
            }
            base.Dispose(disposing);
        }

        //  긴 이름은 USS max-width에서 "..."으로 자른다. 라벨 글자는 잘린 글자라 원문은 userData로 비교한다.
        private static void SetName(Label label, string full)
        {
            if (Equals(label.userData, full)) return;
            label.userData = full;
            LOP.UI.KitEllipsis.SetText(label, full);
        }
    }
}
