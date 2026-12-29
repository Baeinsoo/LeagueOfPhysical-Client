using UnityEngine;
using R3;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 로비 홈 바인더. 버튼 목적지는 FrontEndRoutes 표, 화면 교체는 FrontEndCoordinator,
    /// 매칭 흐름은 MatchmakingCoordinator가 맡는다. 랭크면 루트에 .ranked를 붙여 톤만 바꾼다.
    /// </summary>
    public class LobbyHomeView : UIView
    {
        private const long CasualHalfBreathMs = 900;
        private const long RankedHalfBreathMs = 1300;
        private const long TickerIntervalMs = 4000;
        private const long NameRefreshMs = 500;
        private const long LiveBlinkMs = 600;

        private static readonly string[] CasualTicker = { "오늘의 경기 · 피지컬 리그", "새 시즌 진행 중" };
        private const string RankedTicker = "리그 경기 · 승점이 걸려 있습니다 · 나가면 꼴찌로 기록";

        private readonly MatchmakingViewModel _matchmaking;
        private readonly LobbyHomeViewModel _viewModel;
        private readonly EconomyStore _economy;
        private readonly IUserDataStore _userData;
        private readonly IRunOutDirector _runOut;
        private readonly QuestStore _quests;
        private readonly LobbyPlayerTurn _turn;
        private readonly CharacterSelectViewModel _characterSelect;
        private readonly CompositeDisposable _subscriptions = new CompositeDisposable();

        private Breather _breather;
        private IVisualElementScheduledItem _tickerItem;
        private IVisualElementScheduledItem _nameItem;
        private IVisualElementScheduledItem _liveItem;
        private bool _liveOn = true;
        private string _shownName;
        private int _tickerIndex;

        public LobbyHomeView(MatchmakingViewModel matchmaking, LobbyHomeViewModel viewModel, EconomyStore economy, IUserDataStore userData, IRunOutDirector runOut, QuestStore quests, LobbyPlayerTurn turn, CharacterSelectViewModel characterSelect)
        {
            _matchmaking = matchmaking;
            _viewModel = viewModel;
            _economy = economy;
            _userData = userData;
            _runOut = runOut;
            _quests = quests;
            _turn = turn;
            _characterSelect = characterSelect;
        }

        public override UILayer Layer => UILayer.Window;

        public override void OnOpen()
        {
            base.OnOpen();

            foreach (var route in FrontEndRoutes.LobbyButtons)
            {
                var destination = route.Value;
                Root.Q<Button>(route.Key).clicked += () => _viewModel.Navigate(destination);
            }
            Root.Q(className: SafeArea.ClassName).RegisterCallback<GeometryChangedEvent>(OnSafeLayout);
            Root.Q<Button>("play-button").clicked += OnPlayClicked;
            Root.Q("player-turn").AddManipulator(new TouchZoneManipulator(delta => _turn.Drag(delta.x)));
            Root.Q<Button>("queue-casual").clicked += () => _matchmaking.SelectQueue(QueueKind.Casual);
            Root.Q<Button>("queue-ranked").clicked += () => _matchmaking.SelectQueue(QueueKind.Ranked);

            RefreshName();
            //  이름 바꾸기는 로비 위 창에서 일어나고 스토어는 알림을 내지 않는다 — 가볍게 자주 다시 읽는다.
            _nameItem = Root.schedule.Execute(RefreshName).Every(NameRefreshMs);

            _breather = new Breather(Root.Q("play-button"), CasualHalfBreathMs);
            _tickerItem = Root.schedule.Execute(AdvanceTicker).Every(TickerIntervalMs);

            _matchmaking.SelectedQueue.Subscribe(OnQueueSelected).AddTo(_subscriptions);
            _matchmaking.SelectedGameIndex.Subscribe(_ => RefreshGameChip()).AddTo(_subscriptions);
            _matchmaking.SelectedMapIndex.Subscribe(_ => RefreshGameChip()).AddTo(_subscriptions);
            _matchmaking.RankCard.Subscribe(OnRankCard).AddTo(_subscriptions);
            _matchmaking.RecentPlacements.Subscribe(OnRecentPlacements).AddTo(_subscriptions);
            _liveItem = Root.schedule.Execute(BlinkLive).Every(LiveBlinkMs);

            _economy.Progress.CombineLatest(_economy.Coins, (progress, coins) => CoinChipText(progress, coins))
                .Subscribe(text => Root.Q<Label>("coin-value").text = text).AddTo(_subscriptions);
            _economy.Progress.Subscribe(progress =>
            {
                Root.Q<Label>("player-meta").text = $"· {LevelChipText(progress)}";
                float xp = progress != null && progress.xpToNext > 0 ? (float)progress.xpIntoLevel / progress.xpToNext : 0;
                KitProgress.SetRatio(Root.Q("xp-fill"), xp);
            }).AddTo(_subscriptions);
            _quests.Daily.CombineLatest(_quests.CompletedDaily, (daily, count) => (total: daily?.quests?.Length ?? 0, count))
                .Subscribe(value =>
                {
                    Root.Q("daily-meter").style.display = value.total > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                    Root.Q<Label>("daily-count").text = $"{value.count}/{value.total}";
                    KitProgress.SetRatio(Root.Q("daily-fill"), (float)value.count / Mathf.Max(1, value.total));
                }).AddTo(_subscriptions);

            //  🎯 배지 = 새로 끝난 퀘스트 수(spec 2026-10-30 §5). 퀘스트 판을 열면 스토어가 0으로 만든다.
            var questBadge = Root.Q<Button>("nav-quests").Q<Label>(className: "kit-badge");
            _quests.UnseenCompleted.Subscribe(n =>
            {
                var (text, on) = QuestBadge(n);
                questBadge.text = text;
                questBadge.EnableInClassList("kit-badge--on", on);
            }).AddTo(_subscriptions);

            //  출전 중과 첫 선수를 고르는 동안엔 로비 UI가 사라지고 입력도 받지 않는다(연출 중 PLAY를 다시 누르지 못하게).
            _runOut.Running.CombineLatest(_characterSelect.State, (running, select) => running || select != CharacterSelectState.Off).Subscribe(hidden =>
            {
                var root = Root.Q("lobbyhome-root");
                root.EnableInClassList("runout", hidden);
                root.SetEnabled(!hidden);
            }).AddTo(_subscriptions);
        }

        //  한 번도 못 받았으면 "0"·"Lv 1"이 아니라 "-" — 실패한 조회를 진짜 0원으로 보이게 하지 않는다.
        //  코인과 진행도는 같은 조회로 함께 오므로 진행도 유무로 "받았나"를 가른다.
        public static string CoinChipText(ProgressDto progress, long coins) => progress == null ? "-" : coins.ToString("N0");

        public static string LevelChipText(ProgressDto progress) => progress == null ? "-" : $"Lv {progress.level}";

        private void OnQueueSelected(QueueKind kind)
        {
            bool ranked = kind == QueueKind.Ranked;
            Root.Q("lobbyhome-root").EnableInClassList("ranked", ranked);
            Root.Q<Label>("play-label").text = ranked ? "랭크 출전" : "플레이";
            Root.Q<Label>("ticker-tag").text = ranked ? "RANKED" : "LIVE";
            _breather.SetHalfPeriod(ranked ? RankedHalfBreathMs : CasualHalfBreathMs);
            _tickerIndex = 0;
            AdvanceTicker();
        }

        private void OnRankCard(RankCard card)
        {
            Root.Q<Label>("rank-head").text = card.Headline ?? "랭크 확인 중";
            Root.Q("league-track").style.display = card.Progress.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            KitProgress.SetRatio(Root.Q("league-fill"), card.Progress.GetValueOrDefault());
            Root.Q<Label>("rank-sub").text = card.Subline ?? string.Empty;
            Root.Q<TierShapeElement>("rank-tier").SetTier(card.TierCode);
            Root.Q<TierShapeElement>("player-tier").SetTier(card.TierCode);
            //  표시 여부는 USS가 정한다(.has-tier, 랭크면 숨김) — 인라인 display는 USS를 이겨서 쓰지 않는다.
            Root.Q("lobbyhome-root").EnableInClassList("has-tier", card.TierCode != null);
            var lower = LowerThirdText.From(card);
            KitEllipsis.SetText(Root.Q<Label>("lower-rank"), lower.Rank);
            Root.Q<Label>("lower-sub").text = lower.Sub;
            RefreshLowerStats();
        }

        private void RefreshName()
        {
            string name = _userData.user?.displayName ?? string.Empty;
            if (name == _shownName) return;
            _shownName = name;
            KitEllipsis.SetText(Root.Q<Label>("player-name"), name);
            KitEllipsis.SetText(Root.Q<Label>("lower-player"), name);
        }

        private void RefreshGameChip()
        {
            var games = _matchmaking.Games;
            int g = _matchmaking.SelectedGameIndex.CurrentValue;
            var maps = _matchmaking.CurrentMaps;
            int m = _matchmaking.SelectedMapIndex.CurrentValue;
            string game = g >= 0 && g < games.Count ? games[g].Name : string.Empty;
            string map = m >= 0 && m < maps.Count ? maps[m].Name : string.Empty;
            if (g >= 0 && g < games.Count)
                LobbyArtwork.ApplySport(Root.Q("game-art"), games[g].GameModeId);
            KitEllipsis.SetText(Root.Q<Label>("game-chip-text"), game);
            KitEllipsis.SetText(Root.Q<Label>("map-name"), string.IsNullOrEmpty(map) ? game : $"‹  {map}  ›");
        }

        private void AdvanceTicker()
        {
            string text;
            if (_matchmaking.SelectedQueue.CurrentValue == QueueKind.Ranked)
            {
                text = RankedTicker;
            }
            else
            {
                var games = _matchmaking.Games;
                int g = _matchmaking.SelectedGameIndex.CurrentValue;
                int i = _tickerIndex++ % (CasualTicker.Length + 1);
                text = i < CasualTicker.Length
                    ? CasualTicker[i]
                    : $"오늘의 종목 · {(g >= 0 && g < games.Count ? games[g].Name : string.Empty)}";
            }
            KitEllipsis.SetText(Root.Q<Label>("ticker-text"), text);
        }

        private void OnSafeLayout(GeometryChangedEvent evt)
        {
            var bounds = evt.newRect;
            ApplyLayout(Root, bounds.size);
        }

        public static void ApplyLayout(VisualElement root, Vector2 size)
        {
            root.Q("lobbyhome-root").EnableInClassList("compact", size.x < 1720 || size.x < 1.55f * size.y);
            // KitEllipsis는 백분율 대신 실제 패널 단위의 상한을 읽는다.
            float textWidth = Mathf.Max(80f, ((size.x - 64f) * .45f - 50f) * .51f);
            root.Q("game-chip-text").style.maxWidth = textWidth;
            root.Q("map-name").style.maxWidth = textWidth;
        }

        public override void OnClose()
        {
            Root.Q(className: SafeArea.ClassName).UnregisterCallback<GeometryChangedEvent>(OnSafeLayout);
            _subscriptions.Clear();
            _breather?.Dispose();
            _breather = null;
            _tickerItem?.Pause();
            _tickerItem = null;
            _nameItem?.Pause();
            _nameItem = null;
            _liveItem?.Pause();
            _liveItem = null;
            base.OnClose();
        }

        public static string PlacementChipText(int placement) => $"{placement}위";

        /// <summary>🎯 배지 표기. 0이면 숨기고, 두 자리는 자리를 넘쳐 "9+".</summary>
        public static (string text, bool on) QuestBadge(int unseen) =>
            unseen <= 0 ? (string.Empty, false) : (unseen > 9 ? "9+" : unseen.ToString(), true);

        private void OnRecentPlacements(System.Collections.Generic.IReadOnlyList<int> placements)
        {
            var chips = Root.Q("lower-chips");
            chips.Clear();
            foreach (int p in placements)
            {
                var chip = new Label(PlacementChipText(p));
                chip.AddToClassList("lobbyhome-lower__chip");
                if (p == 1) chip.AddToClassList("lobbyhome-lower__chip--first");
                chips.Add(chip);
            }
            //  랭크 판이 하나도 없으면 "최근 5경기" 줄을 숨긴다 — 빈 칸으로 두지 않는다.
            Root.Q("lower-form").style.display = placements.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            RefreshLowerStats();
        }

        //  아래 줄에 쓸 것이 하나도 없으면(랭크 판 없음 + 부가 문구 없음) 빈 남색 띠를 남기지 않고 숨긴다.
        private void RefreshLowerStats()
        {
            bool hasForm = Root.Q("lower-chips").childCount > 0;
            bool hasSub = !string.IsNullOrEmpty(Root.Q<Label>("lower-sub").text);
            Root.Q("lower-stats").style.display = hasForm || hasSub ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void BlinkLive()
        {
            _liveOn = !_liveOn;
            Root.Q("broadcast-live").style.visibility = _liveOn ? Visibility.Visible : Visibility.Hidden;
        }

        private void OnPlayClicked() => _matchmaking.Play();
    }
}
