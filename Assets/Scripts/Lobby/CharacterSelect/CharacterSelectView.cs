using Cysharp.Threading.Tasks;
using R3;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>첫 선수 고르기 바인더. 선수는 뒤의 3D 무대가 그리고, 여기는 그 위에 누르는 칸만 놓는다.</summary>
    public sealed class CharacterSelectView : UIView
    {
        public const string StartButton = "character-start";

        private readonly CharacterSelectViewModel _viewModel;
        private VisualElement _zones;

        public CharacterSelectView(CharacterSelectViewModel viewModel)
        {
            _viewModel = viewModel;
        }

        public override UILayer Layer => UILayer.Window;

        //  뒤의 로비 홈은 숨어 있어도 열려 있다 — 누름이 새지 않게 막는다.
        public override bool BlocksUnderlyingInput => true;

        public static string ZoneName(ChibiBodyStyle style) => $"character-{(int)style}";

        public override void OnOpen()
        {
            base.OnOpen();

            _zones = Root.Q("character-zones");
            foreach (var style in _viewModel.Candidates)
            {
                var zone = new Button(() => _viewModel.Choose(style)) { name = ZoneName(style) };
                zone.AddToClassList("kit-press");
                zone.AddToClassList("character-zone");
                _zones.Add(zone);
            }
            _zones.RegisterCallback<GeometryChangedEvent>(OnLayout);

            var start = Root.Q<Button>(StartButton);
            start.clicked += () => _viewModel.ConfirmAsync().Forget();
            _viewModel.Chosen.CombineLatest(_viewModel.Busy, (chosen, busy) => chosen != null && !busy)
                .Subscribe(start.SetEnabled).AddTo(Disposables);

            var later = Root.Q<Button>("character-later");
            later.clicked += _viewModel.Skip;
            var hint = Root.Q("character-hint");
            var message = Root.Q<Label>("character-message");
            _viewModel.Message.Subscribe(text =>
            {
                bool failed = !string.IsNullOrEmpty(text);
                message.text = text;
                message.style.display = failed ? DisplayStyle.Flex : DisplayStyle.None;
                later.style.display = message.style.display;
                hint.style.display = failed ? DisplayStyle.None : DisplayStyle.Flex;
            }).AddTo(Disposables);
        }

        private void OnLayout(GeometryChangedEvent evt)
        {
            if (evt.newRect.height > 0f) PlaceZones(_zones, evt.newRect.width / evt.newRect.height);
        }

        public static void PlaceZones(VisualElement zones, float aspect)
        {
            int count = zones.childCount;
            float step = CharacterSelectLayout.Step(count, aspect);
            for (int i = 0; i < count; i++)
            {
                zones[i].style.left = Length.Percent((CharacterSelectLayout.CenterX(i, count, aspect) - step * 0.5f) * 100f);
                zones[i].style.width = Length.Percent(step * 100f);
            }
        }

        public override void OnClose()
        {
            _zones?.UnregisterCallback<GeometryChangedEvent>(OnLayout);
            base.OnClose();
        }
    }
}
