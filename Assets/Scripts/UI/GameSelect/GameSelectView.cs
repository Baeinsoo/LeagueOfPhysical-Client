using System;
using R3;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>종목 선택 화면 바인더. 카드·경기장 칩을 VM 값으로 그리고, 고르기/뒤로는 VM과 닫기 콜백으로 넘긴다.</summary>
    public class GameSelectView : UIView
    {
        private readonly GameSelectViewModel _vm;
        private Action _onClose;
        private VisualElement _cards;
        private ScrollView _maps;
        private ScrollView _grid;
        private KitCarousel _carousel;

        public GameSelectView(GameSelectViewModel vm) => _vm = vm;

        public override UILayer Layer => UILayer.Window;

        public void SetCloseCallback(Action onClose) => _onClose = onClose;

        public override void OnOpen()
        {
            base.OnOpen();
            _cards = Root.Q("card-row");
            _maps = Root.Q<ScrollView>("map-row");
            _grid = Root.Q<ScrollView>("map-grid");
            Root.Q<Button>("map-all").clicked += () => Root.AddToClassList("show-maps");
            Root.Q<Button>("map-close").clicked += () => Root.RemoveFromClassList("show-maps");
            Root.Q<Button>("back-button").clicked += () => _onClose?.Invoke();
            Root.Q<Button>("confirm-button").clicked += () =>
            {
                _vm.Confirm();
                _onClose?.Invoke();
            };

            BuildCards();
            _carousel = new KitCarousel((ScrollView)_cards, Root.Q<Button>("card-prev"), Root.Q<Button>("card-next"), Root.Q("card-dots"));
            _vm.GameIndex.Subscribe(OnGameChanged).AddTo(Disposables);
            _vm.MapIndex.Subscribe(_ => MarkPickedMap()).AddTo(Disposables);
        }

        private void BuildCards()
        {
            for (int i = 0; i < _vm.Games.Count; i++)
            {
                int index = i;
                var game = _vm.Games[i];
                var button = new Button(() => _vm.SelectGame(index));
                button.AddToClassList("kit-press");
                button.AddToClassList("kit-card");
                KitPlate.AddBackground(button, "kit-choice");

                var art = new VisualElement();
                art.AddToClassList("kit-card__art");
                LobbyArtwork.ApplySport(art, game.GameModeId);

                var name = new Label();
                name.AddToClassList("kit-card__name");
                name.AddToClassList("kit-title");
                KitEllipsis.SetText(name, game.Name);
                var desc = new Label();
                desc.AddToClassList("kit-card__desc");
                KitEllipsis.SetText(desc, game.Description);

                button.Add(art);
                button.Add(name);
                button.Add(desc);
                _cards.Add(button);
            }
        }

        private void OnGameChanged(int gameIndex)
        {
            for (int i = 0; i < _cards.childCount; i++)
            {
                _cards[i].EnableInClassList("kit-card--picked", i == gameIndex);
            }
            //  고른 카드가 화면 밖(여섯째 이후)이면 보이게 넘긴다.
            _carousel.Reveal(gameIndex);

            _maps.Clear();
            _grid.Clear();
            Root.Q("map-all").style.display = _vm.Maps.Count > 2 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _vm.Maps.Count; i++)
            {
                _maps.Add(MapButton(i));
                if (_vm.Maps.Count > 2) _grid.Add(MapButton(i, true));
            }
            MarkPickedMap();
        }

        private Button MapButton(int index, bool grid = false)
        {
            var map = _vm.Maps[index];
            var chip = new Button(() =>
            {
                _vm.SelectMap(index);
                Root.RemoveFromClassList("show-maps");
            });
            chip.AddToClassList("kit-press");
            chip.name = (grid ? "grid-map-" : "row-map-") + map.MapId;
            chip.AddToClassList("venue");
            KitPlate.AddBackground(chip, "kit-choice");
            var art = new VisualElement { pickingMode = PickingMode.Ignore };
            art.AddToClassList("venue-art");
            LobbyArtwork.ApplyMap(art, _vm.Games[_vm.GameIndex.CurrentValue].GameModeId, map.MapId);
            chip.Add(art);
            var text = new Label { pickingMode = PickingMode.Ignore };
            text.AddToClassList("venue-title");
            KitEllipsis.SetText(text, map.Name);
            chip.Add(text);
            var check = new Label("✓") { pickingMode = PickingMode.Ignore };
            check.AddToClassList("venue-check");
            chip.Add(check);
            return chip;
        }

        private void MarkPickedMap()
        {
            int selected = _vm.MapIndex.CurrentValue;
            Mark(_maps, selected);
            Mark(_grid, selected);
            _maps.schedule.Execute(() =>
            {
                if (selected >= 0 && selected < _maps.childCount && _maps.panel != null)
                    _maps.ScrollTo(_maps[selected]);
            });
        }

        private static void Mark(ScrollView list, int selected)
        {
            for (int i = 0; i < list.childCount; i++)
                list[i].EnableInClassList("venue--picked", i == selected);
        }

        private bool _disposed;

        protected override void Dispose(bool disposing)
        {
            if (!_disposed && disposing)
            {
                _carousel?.Dispose();
                _vm.Dispose();
            }
            _disposed = true;
            base.Dispose(disposing);
        }
    }
}
