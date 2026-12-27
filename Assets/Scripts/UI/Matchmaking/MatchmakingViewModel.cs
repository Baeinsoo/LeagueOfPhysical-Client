using Cysharp.Threading.Tasks;
using GameFramework;
using R3;
using System;
using System.Collections.Generic;
using System.Threading;

namespace LOP.UI
{
    /// <summary>로비가 지금 무엇을 하고 있나.</summary>
    public enum LobbyFlow
    {
        /// <summary>하던 경기·매칭이 있는지 서버에 묻는 중.</summary>
        Checking,
        Idle,
        /// <summary>매칭 중이거나 경기로 들어가는 중.</summary>
        Busy,
    }

    /// <summary>
    /// 매칭 기능의 프레젠테이션 어댑터. Model인 MatchStateMachine(FSM)을 주시해 매칭 진행 상태를
    /// R3 신호(IsMatching)로 노출하고, Play/Cancel 커맨드를 FSM 이벤트로 전달한다.
    /// 대기 오버레이 열고/닫기(네비게이션)는 이 VM이 아니라 MatchmakingCoordinator가 담당한다
    /// — VM은 도메인 신호만 노출한다(아키텍처: 작은 흐름=VM / 큰 흐름=코디네이터).
    /// </summary>
    public class MatchmakingViewModel : IDisposable
    {
        private readonly MatchStateMachine _matchStateMachine;
        private readonly IMatchmakingDataStore _matchmakingDataStore;
        private readonly IUserLocationService _userLocationService;
        private readonly LastPlayedSelectionStore _lastPlayed;
        private readonly LOP.MasterData.LOPMasterData _masterData;
        private readonly IUserDataStore _userDataStore;
        private readonly CancellationTokenSource _cts = new();
        private readonly LatestOnly _rankRequests = new();
        private readonly LatestOnly _recentRequests = new();

        private readonly ReactiveProperty<bool> _isMatching = new(false);
        private readonly ReactiveProperty<LobbyFlow> _flow = new(LobbyFlow.Checking);
        private readonly Subject<CancellationReason> _matchmakingFailed = new();
        private readonly ReactiveProperty<int> _selectedGameIndex = new(0);
        private readonly ReactiveProperty<int> _selectedMapIndex = new(0);
        private readonly ReactiveProperty<QueueKind> _selectedQueue = new(QueueKind.Casual);
        private readonly ReactiveProperty<string> _rankSummary = new(string.Empty);
        private readonly ReactiveProperty<RankCard> _rankCard = new(default);
        private readonly ReactiveProperty<IReadOnlyList<int>> _recentPlacements = new(System.Array.Empty<int>());

        /// <summary>일반/랭크. 랭크면 게임·맵 대신 내 티어를 보여 준다(서버가 게임을 고른다).</summary>
        public ReadOnlyReactiveProperty<QueueKind> SelectedQueue => _selectedQueue;

        /// <summary>랭크 요약("골드 II · 45 LP" / "배치 2/5"). 받기 전엔 빈 문자열.</summary>
        public ReadOnlyReactiveProperty<string> RankSummary => _rankSummary;
        /// <summary>로비 랭크 모드의 티어 카드. 받기 전엔 default(Headline null — 빈 칸).</summary>
        public ReadOnlyReactiveProperty<RankCard> RankCard => _rankCard;
        /// <summary>최근 랭크 판의 내 순위(최근 것부터, 최대 5). 못 받으면 빈 목록.</summary>
        public ReadOnlyReactiveProperty<IReadOnlyList<int>> RecentPlacements => _recentPlacements;

        /// <summary>대기 화면에 보여 줄 큐 이름.</summary>
        public string CurrentQueueName => QueueChoice.Name(_selectedQueue.Value, _masterData.Tables.TbQueue);

        /// <summary>매칭 진행 중 여부. 코디네이터가 구독해 대기 오버레이를 열고/닫는다.</summary>
        public ReadOnlyReactiveProperty<bool> IsMatching => _isMatching;

        public ReadOnlyReactiveProperty<LobbyFlow> Flow => _flow;

        /// <summary>매칭이 실패로 끝났다. 코디네이터가 구독해 안내를 띄운다(목적지는 VM이 모른다).</summary>
        public Observable<CancellationReason> MatchmakingFailed => _matchmakingFailed;

        /// <summary>고를 수 있는 게임 목록. 마스터데이터에서 오며 런타임에 변하지 않는다.</summary>
        public IReadOnlyList<GameChoice> Games { get; }

        /// <summary>지금 고른 게임의 <see cref="Games"/> 안 위치. View의 드롭다운이 이 값을 따라간다.</summary>
        public ReadOnlyReactiveProperty<int> SelectedGameIndex => _selectedGameIndex;

        /// <summary>지금 고른 맵의 <see cref="CurrentMaps"/> 안 위치.</summary>
        public ReadOnlyReactiveProperty<int> SelectedMapIndex => _selectedMapIndex;

        /// <summary>지금 고른 게임의 맵들. 게임이 바뀌면 내용이 바뀌므로 View가 목록을 다시 채운다.</summary>
        public IReadOnlyList<MapChoice> CurrentMaps => CurrentGame().Maps ?? System.Array.Empty<MapChoice>();

        public MatchmakingViewModel(
            MatchStateMachine matchStateMachine,
            IMatchmakingDataStore matchmakingDataStore,
            IUserLocationService userLocationService,
            PlayableGameProvider playableGameProvider,
            LastPlayedSelectionStore lastPlayed,
            LOP.MasterData.LOPMasterData masterData,
            IUserDataStore userDataStore)
        {
            _matchStateMachine = matchStateMachine;
            _matchmakingDataStore = matchmakingDataStore;
            _userLocationService = userLocationService;
            _lastPlayed = lastPlayed;
            _masterData = masterData;
            _userDataStore = userDataStore;

            Games = playableGameProvider.Games;

            RestoreLastPlayed();
        }

        /// <summary>
        /// 마지막으로 플레이한 게임·맵을 골라 둔다. 저장된 것이 없거나 그 사이 마스터데이터에서
        /// 사라졌으면 아무 일도 하지 않는다 — 기본값(첫 항목)이 그대로 남는다.
        /// </summary>
        private void RestoreLastPlayed()
        {
            if (_lastPlayed.TryLoadQueue(out var queue))
            {
                _selectedQueue.Value = queue;
            }

            if (_lastPlayed.TryLoad(out int gameModeId, out int mapId) == false)
            {
                return;
            }

            for (int g = 0; g < Games.Count; g++)
            {
                if (Games[g].GameModeId != gameModeId)
                {
                    continue;
                }

                var maps = Games[g].Maps;
                for (int m = 0; m < maps.Count; m++)
                {
                    if (maps[m].MapId != mapId)
                    {
                        continue;
                    }

                    //  맵까지 찾은 뒤에야 게임을 바꾼다. 게임만 먼저 정하고 맵을 못 찾으면
                    //  "저장해 둔 게임 + 엉뚱한 첫 맵"이라는 어중간한 조합이 남는다.
                    _selectedGameIndex.Value = g;
                    _selectedMapIndex.Value = m;
                    return;
                }
                return;   // 그 게임에 그 맵이 없다 — 조합이 깨졌으므로 통째로 기본값을 쓴다
            }
        }

        /// <summary>일반/랭크 전환 커맨드. 랭크로 오면 내 랭크를 다시 받아온다(판을 하고 와서 바뀌었을 수 있다).</summary>
        public void SelectQueue(QueueKind kind)
        {
            //  이미 고른 모드를 다시 누르면 아무 일도 없다 — 같은 요청을 겹쳐 보내지 않는다.
            if (_selectedQueue.Value == kind) return;
            _selectedQueue.Value = kind;
            if (kind == QueueKind.Ranked)
            {
                RefreshRankAsync().Forget();
                RefreshRecentAsync().Forget();
            }
        }

        private const int RecentFormCount = 5;
        private const int RecentFormFetch = 20;

        private async UniTaskVoid RefreshRecentAsync()
        {
            string userId = _userDataStore.user?.id;
            if (string.IsNullOrEmpty(userId)) return;
            int ticket = _recentRequests.Begin();
            GetMatchHistoryResponse response = null;
            try
            {
                response = await WebAPI.GetMatchHistory(userId, RecentFormFetch, _cts.Token);
            }
            catch (OperationCanceledException)
            {
                return;   //  로비를 떠났다 — 쓸 곳이 없다.
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning($"Failed to load match history. Error: {e.Message}");
            }
            if (_cts.IsCancellationRequested || !_recentRequests.IsLatest(ticket)) return;
            int rankedQueueId = QueueChoice.QueueId(QueueKind.Ranked, _masterData.Tables.TbQueue);
            _recentPlacements.Value = RecentForm.From(response?.matches, userId, rankedQueueId, RecentFormCount);
        }

        private const string RankLoadFailed = "랭크 정보를 불러오지 못했습니다";

        private async UniTaskVoid RefreshRankAsync()
        {
            string userId = _userDataStore.user?.id;
            if (string.IsNullOrEmpty(userId)) return;
            int ticket = _rankRequests.Begin();

            GetRankResponse response = null;
            try
            {
                response = await WebAPI.GetRank(userId, _cts.Token);
            }
            catch (OperationCanceledException)
            {
                return;   //  로비를 떠났다 — 쓸 곳이 없다.
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning($"Failed to load rank. Error: {e.Message}");
            }
            if (_cts.IsCancellationRequested || !_rankRequests.IsLatest(ticket)) return;

            var divisions = _masterData.Tables.TbRankDivision;
            _rankSummary.Value = response?.rank == null ? RankLoadFailed : RankFormat.Summary(response.rank, divisions);
            _rankCard.Value = response?.rank == null ? RankCardFormat.Failed() : RankCardFormat.From(response.rank, divisions);
        }

        /// <summary>
        /// 로비 랭크 요약 문자열. 못 받으면(네트워크·401·빈 응답) 안내 문구 — 요약을 못 받아도 랭크 매칭은 된다.
        /// 취소는 그대로 던진다(화면이 사라진 것이라 쓸 곳이 없다).
        /// </summary>
        public static async UniTask<string> LoadRankSummary(
            Func<CancellationToken, UniTask<GetRankResponse>> fetch, LOP.MasterData.TbRankDivision divisions, CancellationToken ct)
        {
            try
            {
                var response = await fetch(ct);
                return response?.rank == null ? RankLoadFailed : RankFormat.Summary(response.rank, divisions);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning($"Failed to load rank. Error: {e.Message}");
                return RankLoadFailed;
            }
        }

        /// <summary>
        /// 실제로 플레이한 것만 기억한다. 큐는 늘, 게임·맵은 일반일 때만 — 랭크는 게임·맵을 안 골랐으니(0/0)
        /// 덮으면 다음 일반 판이 첫 게임으로 조용히 돌아간다.
        /// </summary>
        public static void RememberPlay(LastPlayedSelectionStore store, QueueKind kind, int gameModeId, int mapId)
        {
            store.SaveQueue(kind);
            if (kind == QueueKind.Casual)
            {
                store.Save(gameModeId, mapId);
            }
        }

        /// <summary>게임 드롭다운 커맨드. 맵은 그 게임의 첫 맵으로 돌아간다.</summary>
        public void SelectGame(int index)
        {
            if (index < 0 || index >= Games.Count)
            {
                return;
            }

            _selectedGameIndex.Value = index;

            //  게임이 바뀌면 이전 게임의 맵 번호를 그대로 쓸 수 없다 — 맵 개수가 달라 범위를 벗어난다.
            _selectedMapIndex.Value = 0;
        }

        /// <summary>맵 드롭다운 커맨드. 지금 고른 게임의 맵 중에서만 고른다.</summary>
        public void SelectMap(int index)
        {
            if (index < 0 || index >= CurrentMaps.Count)
            {
                return;
            }

            _selectedMapIndex.Value = index;
        }

        private GameChoice CurrentGame()
        {
            return Games.Count > 0 && _selectedGameIndex.Value < Games.Count
                ? Games[_selectedGameIndex.Value]
                : default;
        }

        private MapChoice CurrentMap()
        {
            var maps = CurrentMaps;
            return maps.Count > 0 && _selectedMapIndex.Value < maps.Count
                ? maps[_selectedMapIndex.Value]
                : default;
        }

        /// <summary>흐름 시작. FSM 구독 + 시작(현재 위치 확인 → 적절한 상태로 진입). 코디네이터가 호출한다.</summary>
        public void StartFlow()
        {
            _matchStateMachine.onStateChange += OnStateChange;
            _matchStateMachine.Start();

            //  지난번에 랭크를 골랐으면 들어오자마자 요약을 채운다.
            if (_selectedQueue.Value == QueueKind.Ranked)
            {
                RefreshRankAsync().Forget();
                RefreshRecentAsync().Forget();
            }
        }

        /// <summary>Play 버튼 커맨드. 매칭 파라미터 세팅 후 FSM에 PlayClicked 발행.</summary>
        public void Play()
        {
            //  게임과 맵은 짝으로 보내야 한다 — 서버가 "이 맵이 이 게임 소속인지"를 검사하고,
            //  어긋나면 티켓이 INVALID_MAP으로 거절된다. 그래서 목록이 게임에 맵을 붙여 두고,
            //  맵 선택도 그 게임 안에서만 넘어간다.
            if (Games.Count == 0)
            {
                //  고를 수 있는 게임이 하나도 없다는 뜻 — 마스터데이터가 잘못된 것이라 조용히 넘기지 않는다.
                UnityEngine.Debug.LogError("입장 가능한 게임이 없다. TbGameMode의 씬 경로와 TbMap 연결을 확인할 것.");
                return;
            }

            var (queueId, gameModeId, mapId) = QueueChoice.Request(
                _selectedQueue.Value, CurrentGame().GameModeId, CurrentMap().MapId, _masterData.Tables.TbQueue);
            _matchmakingDataStore.queueId = queueId;
            _matchmakingDataStore.gameModeId = gameModeId;
            _matchmakingDataStore.mapId = mapId;

            //  고른 순간이 아니라 실제로 플레이한 것만 기억한다 — 드롭다운을 뒤적이다 만 것까지
            //  남으면 "마지막에 한 게임"이 아니게 된다.
            RememberPlay(_lastPlayed, _selectedQueue.Value, gameModeId, mapId);

            _matchStateMachine.Fire(MatchEvent.PlayClicked);
        }

        /// <summary>취소 커맨드(대기 화면 취소 버튼). FSM에 CancelClicked 발행.</summary>
        public void Cancel()
        {
            _matchStateMachine.Fire(MatchEvent.CancelClicked);
        }

        private void OnStateChange(IState<MatchEvent> previous, IState<MatchEvent> current)
        {
            _isMatching.Value = current is InMatchmaking;
            _flow.Value = FlowOf(current);

            //  대기를 벗어나는 순간에만 본다. FSM이 벗어나는 계기가 위치 변화 구독이므로,
            //  여기 도달했을 때 위치 값은 이미 새것(None + 사유)이다.
            if (previous is InMatchmaking && current is not InMatchmaking)
            {
                //  사유가 붙어 있으면 안내한다. 유저가 직접 취소한 것(User)은 자기가 아는 일이라 뺀다.
                //  사유가 없는 것(None)은 자가치유로 풀린 경우다 — 서버도 왜인지 모르니 할 말이 없다.
                if (_userLocationService.UserLocation.CurrentValue.locationDetail is NoneLocationDetail detail
                    && detail.cancellationReason != CancellationReason.None
                    && detail.cancellationReason != CancellationReason.User)
                {
                    _matchmakingFailed.OnNext(detail.cancellationReason);
                }
            }
        }

        public static LobbyFlow FlowOf(IState<MatchEvent> state) => state switch
        {
            null => LobbyFlow.Checking,
            CheckMatch => LobbyFlow.Checking,
            Idle => LobbyFlow.Idle,
            _ => LobbyFlow.Busy,
        };

        public void Dispose()
        {
            _matchStateMachine.onStateChange -= OnStateChange;
            _matchStateMachine.Stop();
            _cts.Cancel();
            _cts.Dispose();
            _selectedQueue.Dispose();
            _rankSummary.Dispose();
            _rankCard.Dispose();
            _recentPlacements.Dispose();
            _isMatching.Dispose();
            _flow.Dispose();
            _matchmakingFailed.Dispose();
            _selectedGameIndex.Dispose();
            _selectedMapIndex.Dispose();
        }
    }
}
