using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>물풍선 양궁 HUD. 보여 주기만 하는 얇은 바인더 — 매 프레임 ViewModel 값을 읽어 옮긴다.</summary>
    public class ArcheryShootOffHudView : UIView
    {
        private readonly ArcheryShootOffHudViewModel _viewModel;
        private Label _round;
        private VisualElement _timeFill;
        private VisualElement _roundRow, _gauge, _pips, _danger, _tags;
        private Label _gaugeText;
        private readonly Dictionary<string, Tag> _tagViews = new Dictionary<string, Tag>();
        private Texture2D _dangerTexture;
        private Label _caption;
        private VisualElement _result;
        private ArcheryShootOffResultPanel _face;
        private int _pinCount;
        private int _drawnResultVersion = -1;
        private IVisualElementScheduledItem _tick;
        private VisualElement _flash;
        private VisualElement _cutIn, _cutInBand, _cutInFace, _cutInSkin, _cutInHair;
        private Label _cutInShout, _cutInName;
        private VisualElement _intro;
        private Label _introTitle;
        private Label _introDetail;
        private VisualElement _bullPopups;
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
            _roundRow = Root.Q<VisualElement>("round-row");
            _gauge = Root.Q<VisualElement>("gauge");
            _gaugeText = Root.Q<Label>("gauge-text");
            _pips = Root.Q<VisualElement>("gauge-pips");
            _tags = Root.Q<VisualElement>("tags");
            _danger = Root.Q<VisualElement>("danger");
            _dangerTexture = VignetteTexture();
            _danger.style.backgroundImage = new StyleBackground(_dangerTexture);
            _caption = Root.Q<Label>("caption");
            _result = Root.Q<VisualElement>("result");
            _face = new ArcheryShootOffResultPanel();
            _face.style.flexGrow = 1f;
            Root.Q<VisualElement>("result-face").Add(_face);
            _flash = Root.Q<VisualElement>("flash");
            _flash.style.backgroundImage = new StyleBackground(_dangerTexture);
            _bigHit = Root.Q<Label>("big-hit");
            _intro = Root.Q<VisualElement>("intro");
            _introTitle = Root.Q<Label>("intro-title");
            _introDetail = Root.Q<Label>("intro-detail");
            _bullPopups = Root.Q<VisualElement>("bull-popups");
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

            _roundRow.style.visibility = string.IsNullOrEmpty(_viewModel.RoundLabel) ? Visibility.Hidden : Visibility.Visible;
            _round.text = _viewModel.RoundLabel;
            _timeFill.style.width = new StyleLength(new Length(_viewModel.TimeLeft01 * 100f, LengthUnit.Percent));
            DrawGauge();
            DrawTags();
            _danger.style.opacity = _viewModel.DangerAlpha;

            string caption = _viewModel.Caption;
            _caption.text = caption;
            _caption.EnableInClassList("is-high", _viewModel.CaptionHigh);
            _caption.style.display = string.IsNullOrEmpty(caption) ? DisplayStyle.None : DisplayStyle.Flex;

            bool showResult = _viewModel.ResultVisible;
            _result.style.display = showResult ? DisplayStyle.Flex : DisplayStyle.None;
            if (_viewModel.ResultVersion != _drawnResultVersion)
            {
                _drawnResultVersion = _viewModel.ResultVersion;
                DrawResult();
            }
            if (showResult)
            {
                _face.SetShown(ArcheryShootOffResultLayout.PinsShown(_viewModel.ResultSeconds, _pinCount));
            }

            _flash.style.opacity = _viewModel.FlashAlpha;
            DrawCutIn();

            float intro = _viewModel.IntroAlpha;
            _intro.style.display = intro > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            _intro.style.opacity = intro;
            if (intro > 0f)
            {
                _introTitle.text = _viewModel.IntroTitle;
                _introDetail.text = _viewModel.IntroDetail;
            }
            DrawBigHit();
            while (_viewModel.TryTakePop(out var score, out var world, out var color, out bool bull))
            {
                SpawnPopup(score, world, color, bull ? "shootoff-bull-popup" : "shootoff-score-popup", outlined: false);
            }
            while (_viewModel.TryTakeShout(out var text, out var place, out var tint))
            {
                SpawnPopup(text, place, tint, "shootoff-shout", outlined: true);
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

        private void DrawGauge()
        {
            _gauge.style.display = string.IsNullOrEmpty(_viewModel.MyStatus) ? DisplayStyle.None : DisplayStyle.Flex;
            _gaugeText.text = _viewModel.MyStatus;
            _gauge.EnableInClassList("is-danger", _viewModel.MyDanger);
            while (_pips.childCount > _viewModel.MyStart) { _pips.RemoveAt(_pips.childCount - 1); }
            while (_pips.childCount < _viewModel.MyStart)
            {
                var pip = new VisualElement { pickingMode = PickingMode.Ignore };
                pip.AddToClassList("shootoff-pip");
                pip.EnableInClassList("is-last", _pips.childCount < ArcheryNeedleShow.DangerSteps);
                _pips.Add(pip);
            }
            for (int i = 0; i < _pips.childCount; i++)
            {
                _pips[i].EnableInClassList("is-left", i < _viewModel.MySteps);
            }
        }

        private sealed class Tag
        {
            public VisualElement Root;
            public Label Score, Count, Drop, Name;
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
                view.Root.style.translate = new Translate(at.x, at.y);
                view.Root.EnableInClassList("is-danger", t.Danger);
                view.Name.text = t.Name;
                view.Name.style.color = t.Color;
                view.Count.style.display = t.Popped ? DisplayStyle.None : DisplayStyle.Flex;
                view.Count.text = t.Count.ToString();
                view.Drop.style.display = t.Dropped > 0 && t.Popped == false ? DisplayStyle.Flex : DisplayStyle.None;
                view.Drop.text = "-" + t.Dropped;
                view.Score.style.display = t.ShowScore ? DisplayStyle.Flex : DisplayStyle.None;
                view.Score.text = t.Points > 0 ? t.Points + "점" : "빗나감";
                view.Score.EnableInClassList("is-ten", t.Points == 10);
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
            tag.Score = TagLabel(tag.Root, "shootoff-tag-score");
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("shootoff-tag-row");
            tag.Root.Add(row);
            tag.Count = TagLabel(row, "shootoff-tag-count");
            tag.Drop = TagLabel(row, "shootoff-tag-drop");
            tag.Name = TagLabel(tag.Root, "shootoff-tag-name");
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
            _bigHit.EnableInClassList("is-miss", tone == ArcheryHitTone.Miss);
            _bigHit.style.scale = new Scale(new Vector3(scale, scale, 1f));
            _bigHit.style.opacity = alpha;
        }

        //  그 자리에서 글자가 떠오르며 사라진다 — 남의 점수는 "이름 9", 터지면 "펑!!".
        private void SpawnPopup(string text, Vector3 world, Color color, string className, bool outlined)
        {
            if (TryToPanel(world, out var at) == false)
            {
                return;
            }
            var label = new Label(text);
            label.AddToClassList(className);
            label.pickingMode = PickingMode.Ignore;
            if (outlined) { label.style.unityTextOutlineColor = color * 0.55f + Color.black * 0.45f; }
            label.style.color = outlined ? Color.Lerp(color, Color.white, 0.55f) : color;
            label.style.left = at.x;
            label.style.top = at.y;
            _bullPopups.Add(label);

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

        private void DrawResult()
        {
            var byRank = _viewModel.ResultByRank;
            float radius = _viewModel.ResultFaceRadius;

            _face.SetFace(radius, _viewModel.FaceBands, ArcheryShootOffResultLayout.ViewRadius(byRank, radius));

            var pins = new List<(Vector2, Color)>();
            foreach (int i in ArcheryShootOffResultLayout.PinOrder(byRank, radius))
            {
                pins.Add((byRank[i].FaceOffset, _viewModel.ColorOf(byRank[i].ShooterId)));
            }
            _face.SetPins(pins);
            _pinCount = pins.Count;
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
                    if (_dangerTexture != null) { Object.DestroyImmediate(_dangerTexture); }
                    _viewModel.Dispose();
                }
            }

            base.Dispose(disposing);
        }
    }
}
