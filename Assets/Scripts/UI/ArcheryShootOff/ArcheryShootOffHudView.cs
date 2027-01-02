using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>절벽 양궁 HUD. 보여 주기만 하는 얇은 바인더 — 매 프레임 ViewModel 값을 읽어 옮긴다.</summary>
    public class ArcheryShootOffHudView : UIView
    {
        private readonly ArcheryShootOffHudViewModel _viewModel;
        private Label _round, _risk, _sum;
        private VisualElement _shots;
        private readonly List<Label> _shotViews = new List<Label>();
        private VisualElement _timeFill;
        private VisualElement _shootOff, _top, _board, _tags;
        private readonly Dictionary<string, Tag> _tagViews = new Dictionary<string, Tag>();
        private readonly List<Row> _rowViews = new List<Row>();
        private Texture2D _edgeTexture;
        private Label _toast;
        private IVisualElementScheduledItem _tick;
        private VisualElement _flash;
        private VisualElement _cutIn, _cutInBand, _cutInFace, _cutInSkin, _cutInHair;
        private Label _cutInShout, _cutInName;
        private VisualElement _popups;
        private Label _bigHit;
        private Button _leave;
        private System.Action _onLeave;

        public ArcheryShootOffHudView(ArcheryShootOffHudViewModel viewModel)
        {
            _viewModel = viewModel;
        }

        public void SetLeaveCallback(System.Action onLeave) => _onLeave = onLeave;

        public override UILayer Layer => UILayer.Window;

        public override void OnOpen()
        {
            base.OnOpen();

            _round = Root.Q<Label>("round");
            _timeFill = Root.Q<VisualElement>("time-fill");
            _risk = Root.Q<Label>("risk");
            _sum = Root.Q<Label>("sum");
            _shots = Root.Q<VisualElement>("shots");
            _shootOff = Root.Q<VisualElement>("shootoff-root");
            _top = Root.Q<VisualElement>("top");
            _board = Root.Q<VisualElement>("board");
            _tags = Root.Q<VisualElement>("tags");
            _toast = Root.Q<Label>("toast");
            _edgeTexture = VignetteTexture();
            _flash = Root.Q<VisualElement>("flash");
            _flash.style.backgroundImage = new StyleBackground(_edgeTexture);
            _bigHit = Root.Q<Label>("big-hit");
            _popups = Root.Q<VisualElement>("popups");
            _leave = Root.Q<Button>("leave");
            _leave.clicked += OnLeaveClicked;
            BindCutIn();

            _tick = Root.schedule.Execute(_ => Refresh()).Every(0);
        }

        private void OnLeaveClicked() => _onLeave?.Invoke();

        private void Refresh()
        {
            _viewModel.Tick(Time.time);
            _leave.style.display = _viewModel.CanLeave ? DisplayStyle.Flex : DisplayStyle.None;

            _shootOff.EnableInClassList("is-stage", _viewModel.OnStage);
            _shootOff.EnableInClassList("is-dim", _viewModel.Dimmed);
            _top.style.visibility = string.IsNullOrEmpty(_viewModel.RoundLabel) ? Visibility.Hidden : Visibility.Visible;
            _round.text = _viewModel.RoundLabel;
            _timeFill.style.width = new StyleLength(new Length(_viewModel.TimeLeft01 * 100f, LengthUnit.Percent));
            DrawSet();
            DrawRows();
            DrawTags();

            string toast = _viewModel.Toast;
            if (toast.Length > 0) { _toast.text = toast; _toast.EnableInClassList("is-low", _viewModel.ToastLow); }   // 사라지는 동안에는 글을 그대로 둔다
            _toast.EnableInClassList("is-on", toast.Length > 0);

            _flash.style.opacity = _viewModel.FlashAlpha;
            DrawCutIn();
            DrawBigHit();
            while (_viewModel.TryTakePop(out var score, out var world, out bool bull))
            {
                SpawnPopup(score, world, bull);
            }
        }

        private void BindCutIn()
        {
            _cutIn = Root.Q<VisualElement>("cutin");
            _cutInBand = Root.Q<VisualElement>("cutin-band");
            _cutInFace = Root.Q<VisualElement>("cutin-face");
            _cutInSkin = Root.Q<VisualElement>("cutin-skin");
            _cutInHair = Root.Q<VisualElement>("cutin-hair");
            _cutInShout = Root.Q<Label>("cutin-shout");
            _cutInName = Root.Q<Label>("cutin-name");
            var lines = new SpeedLinesElement();
            lines.StretchToParentSize();
            Root.Q<VisualElement>("cutin-lines").Add(lines);
            _cutInSkin.style.backgroundImage = new StyleBackground(Resources.Load<Texture2D>("Comic/CutInSkin"));
            _cutInHair.style.backgroundImage = new StyleBackground(Resources.Load<Texture2D>("Comic/CutInHair"));
            Root.Q<VisualElement>("cutin-ink").style.backgroundImage = new StyleBackground(Resources.Load<Texture2D>("Comic/CutInLines"));
            //  USS에 aspect-ratio가 없다 — 얼굴은 높이만큼 너비를 준다(정사각형 그림).
            _cutInFace.RegisterCallback<GeometryChangedEvent>(_ => _cutInFace.style.width = _cutInFace.resolvedStyle.height);
        }

        private void DrawCutIn()
        {
            bool visible = _viewModel.CutInVisible;
            _cutIn.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (visible == false)
            {
                return;
            }
            _cutInBand.style.translate = new Translate(new Length(_viewModel.CutInSlideX * 110f, LengthUnit.Percent), 0f);
            var shake = _viewModel.CutInShake;
            _cutInFace.style.translate = new Translate(shake.x, shake.y);
            _cutInShout.text = _viewModel.CutInShout;
            _cutInName.text = _viewModel.CutInName;
            _cutInSkin.style.unityBackgroundImageTintColor = _viewModel.CutInSkin;
            _cutInHair.style.unityBackgroundImageTintColor = _viewModel.CutInHair;
        }

        //  내 세 발의 점수 칸과 합계, 걸린 위험 한 줄.
        private void DrawSet()
        {
            int arrows = _viewModel.SetArrows;
            _shots.style.display = arrows > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            while (_shotViews.Count < arrows)
            {
                var made = new Label { pickingMode = PickingMode.Ignore };
                made.AddToClassList("shootoff-shot");
                _shots.Insert(_shotViews.Count, made);
                _shotViews.Add(made);
            }
            var points = _viewModel.SetPoints;
            for (int i = 0; i < _shotViews.Count; i++)
            {
                int at = i - _viewModel.SetUnknown;   // 나가기 전에 쏜 화살은 앞자리에 "?"로
                bool shot = at >= 0 && at < points.Count;
                _shotViews[i].text = shot ? ArcheryShootOffHudViewModel.NumberText(points[at]) : at < 0 ? "?" : string.Empty;
                _shotViews[i].EnableInClassList("is-shot", shot || at < 0);
                _shotViews[i].EnableInClassList("is-bull", shot && points[at] >= 10);
            }
            _sum.text = _viewModel.SetSum;
            _risk.text = _viewModel.Risk;
            _risk.style.display = _viewModel.Risk.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private sealed class Row
        {
            public VisualElement Root, Dot;
            public Label Name, Shot, Steps;
            public string Shown;
        }

        private void DrawRows()
        {
            var rows = _viewModel.Rows;
            while (_rowViews.Count < rows.Count)
            {
                var made = new Row { Root = new VisualElement { pickingMode = PickingMode.Ignore }, Dot = new VisualElement { pickingMode = PickingMode.Ignore } };
                made.Root.AddToClassList("shootoff-row");
                made.Dot.AddToClassList("shootoff-row-dot");
                made.Root.Add(made.Dot);
                made.Name = TagLabel(made.Root, "shootoff-row-name");
                made.Shot = TagLabel(made.Root, "shootoff-row-shot");
                made.Steps = TagLabel(made.Root, "shootoff-row-steps");
                _board.Add(made.Root);
                _rowViews.Add(made);
            }
            _board.style.visibility = rows.Count == 0 ? Visibility.Hidden : Visibility.Visible;
            for (int i = 0; i < _rowViews.Count; i++)
            {
                var view = _rowViews[i];
                view.Root.style.display = i < rows.Count ? DisplayStyle.Flex : DisplayStyle.None;
                if (i >= rows.Count) { continue; }
                var row = rows[i];
                view.Dot.style.backgroundColor = row.Color;
                if (view.Shown != row.Name) { view.Shown = row.Name; KitEllipsis.SetText(view.Name, row.Name); }
                view.Shot.text = row.Shot;
                view.Steps.text = row.Out ? "탈락" : ArcheryShootOffHudViewModel.StepText(row.Steps);
                view.Root.EnableInClassList("is-me", row.IsMe);
                view.Root.EnableInClassList("is-out", row.Out);
                view.Root.EnableInClassList("is-low", row.Low);
                view.Root.EnableInClassList("is-hurt", row.Hurt);
            }
        }

        /// <summary>이름표가 많을 때 하나 걸러 올리는 높이(px).</summary>
        private const float RaisedBy = 92f;

        private sealed class Tag
        {
            public VisualElement Root;
            public Label Name, Value, Loss;
            public bool Used;
        }

        private void DrawTags()
        {
            foreach (var tag in _tagViews.Values) { tag.Used = false; }
            var shown = _viewModel.Tags;
            for (int i = 0; i < shown.Count; i++)
            {
                var t = shown[i];
                if (TryToPanel(t.World, out var at) == false)
                {
                    continue;
                }
                if (_tagViews.TryGetValue(t.Id, out var view) == false)
                {
                    _tagViews[t.Id] = view = BuildTag();
                }
                view.Used = true;
                view.Root.style.display = DisplayStyle.Flex;
                view.Root.style.left = at.x;
                view.Root.style.top = t.Raised ? at.y - RaisedBy : at.y;
                view.Root.style.borderBottomColor = t.Color;
                view.Root.EnableInClassList("is-me", t.IsMe);
                view.Root.EnableInClassList("is-danger", t.Danger);
                view.Name.text = t.Name;
                view.Value.text = t.Value;
                view.Loss.text = t.Loss;
                view.Loss.style.display = t.Loss.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                view.Root.EnableInClassList("is-top", t.Top);
            }
            foreach (var pair in _tagViews)
            {
                if (pair.Value.Used == false) { pair.Value.Root.style.display = DisplayStyle.None; }
            }
        }

        private Tag BuildTag()
        {
            var tag = new Tag { Root = new VisualElement { pickingMode = PickingMode.Ignore } };
            tag.Root.AddToClassList("shootoff-tag");
            tag.Name = TagLabel(tag.Root, "shootoff-tag-text");
            tag.Value = TagLabel(tag.Root, "shootoff-tag-text");
            tag.Loss = TagLabel(tag.Root, "shootoff-tag-loss");
            _tags.Add(tag.Root);
            return tag;
        }

        private static Label TagLabel(VisualElement parent, string className)
        {
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            parent.Add(label);
            return label;
        }

        private bool TryToPanel(Vector3 world, out Vector2 at)
        {
            at = default;
            var camera = _viewModel.Camera;
            if (camera == null || Screen.width <= 0 || Screen.height <= 0)
            {
                return false;
            }
            Vector3 screen = camera.WorldToScreenPoint(world);
            if (screen.z <= 0f)
            {
                return false;   // 카메라 뒤
            }
            at = new Vector2(screen.x / Screen.width * Root.layout.width,
                             (1f - screen.y / Screen.height) * Root.layout.height);
            return true;
        }

        //  가운데는 비고 가장자리로 갈수록 진한 그림.
        private static Texture2D VignetteTexture()
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                    float edge = Mathf.Clamp01((Mathf.Sqrt(u * u + v * v) - 0.85f) / 0.55f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(edge * edge * 230f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        private void DrawBigHit()
        {
            bool on = _viewModel.TryGetBigHit(out string text, out var tone, out float scale, out float alpha);
            _bigHit.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (on == false)
            {
                return;
            }
            _bigHit.text = text;
            _bigHit.EnableInClassList("is-bull", tone == ArcheryHitTone.Bull);
            _bigHit.EnableInClassList("is-perfect", tone == ArcheryHitTone.Perfect);
            _bigHit.EnableInClassList("is-miss", tone == ArcheryHitTone.Miss);
            _bigHit.style.scale = new Scale(new Vector3(scale, scale, 1f));
            _bigHit.style.opacity = alpha;
        }

        //  그 자리에서 "이름 9"가 떠오르며 사라진다.
        private void SpawnPopup(string text, Vector3 world, bool bull)
        {
            if (TryToPanel(world, out var at) == false)
            {
                return;
            }
            var label = new Label(text);
            label.AddToClassList("shootoff-popup");
            label.EnableInClassList("is-bull", bull);
            label.pickingMode = PickingMode.Ignore;
            label.style.left = at.x;
            label.style.top = at.y;
            _popups.Add(label);

            int durationMs = Mathf.RoundToInt(ArcheryBullseyeFx.PopupSeconds * 1000f);
            label.style.transitionProperty = new StyleList<StylePropertyName>(
                new List<StylePropertyName> { "top", "opacity" });
            label.style.transitionDuration = new StyleList<TimeValue>(
                new List<TimeValue> { new TimeValue(durationMs, TimeUnit.Millisecond), new TimeValue(durationMs, TimeUnit.Millisecond) });
            label.schedule.Execute(() =>
            {
                label.style.top = at.y - 70f;
                label.style.opacity = 0f;
            }).ExecuteLater(16);
            label.schedule.Execute(() => label.RemoveFromHierarchy()).ExecuteLater(durationMs + 120);
        }

        private bool _disposed;

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _disposed = true;
                _tick?.Pause();
                if (disposing)
                {
                    if (_edgeTexture != null) { Object.DestroyImmediate(_edgeTexture); }
                    _viewModel.Dispose();
                }
            }

            base.Dispose(disposing);
        }
    }
}
