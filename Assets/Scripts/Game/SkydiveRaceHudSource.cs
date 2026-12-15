using System;
using UnityEngine;

namespace LOP.UI
{
    /// <summary>
    /// 스카이다이브 정보 HUD 한 장. <see cref="RaceHudSource"/>의 y축 짝이다.
    /// <para>진행 좌표는 <b>−y</b>다 — 높이 올라갈수록 작아져서, <see cref="RaceProgress.Ratio"/>가 그대로 "위 = 출발, 아래 = 결승"이 된다.</para>
    /// 눈금은 세이브 발판 윗면 높이다.
    /// </summary>
    public class SkydiveRaceHudSource : IRaceHudSource
    {
        private readonly GameFramework.World.EntityRegistry _entityRegistry;
        private readonly ActorRegistry _actorRegistry;
        private readonly IGameDataStore _gameDataStore;
        private readonly MatchStartState _matchStart;
        private readonly GameFramework.Runner.IRunner _runner;
        private readonly FinishLineBounds _finishLine;
        private readonly SavePadField _savePads;

        //  테스트 seam — 실제로는 맵 씬의 SpawnPoint 중 가장 높은 y(서버가 몸을 세우는 자리라 출발 높이다).
        internal Func<float?> spawnTopY = FindSpawnTopY;

        //  예측은 결승을 못 봤는데 서버가 등수를 준 판에서 시계를 세울 틱 — 등수가 처음 보인 시각.
        private long? _placedAtTick;

        //  한 번 정하면 판 내내 그대로 둔다 — 떨어지면서 출발 높이가 따라오면 막대가 줄어든다.
        private float? _startY;
        private double _lastLookupAt = double.NegativeInfinity;

        //  출발 높이를 못 찾았을 때 다시 찾는 최소 간격(초) — 맵 씬이 아직 안 떴을 수 있다.
        private const double SpawnRetrySeconds = 1d;

        public SkydiveRaceHudSource(GameFramework.World.EntityRegistry entityRegistry,
                                    ActorRegistry actorRegistry,
                                    IGameDataStore gameDataStore,
                                    MatchStartState matchStart,
                                    GameFramework.Runner.IRunner runner,
                                    FinishLineBounds finishLine,
                                    SavePadField savePads)
        {
            _entityRegistry = entityRegistry;
            _actorRegistry = actorRegistry;
            _gameDataStore = gameDataStore;
            _matchStart = matchStart;
            _runner = runner;
            _finishLine = finishLine;
            _savePads = savePads;
        }

        //  보통은 내 예측이 결승선을 넘은 틱. 예측이 정령을 놓쳤는데 서버는 결승이라 했으면(결승 틱은 스냅에 안 실린다)
        //  결승 화면은 서버 등수로 뜨므로, 시계도 등수가 처음 보인 시각에 세운다.
        private long MyFinishedTick(GameFramework.World.Entity me, int placement, GameFramework.Runner.ITickUpdater ticker)
        {
            long predicted = me.Get<FinishState>()?.FinishedTick ?? FinishState.NotFinished;
            if (predicted != FinishState.NotFinished || placement <= 0)
            {
                return predicted;
            }
            if (_placedAtTick == null && ticker != null && ticker.interval > 0d)
            {
                _placedAtTick = (long)Math.Floor(ticker.elapsedTime / ticker.interval);
            }
            return _placedAtTick ?? FinishState.NotFinished;
        }

        public void Fill(RaceHudFrame frame)
        {
            frame.MyId = _gameDataStore.userEntityId;
            frame.StartTick = _matchStart.StartTick.CurrentValue;
            var ticker = _runner.tickUpdater;
            frame.NowSeconds = ticker?.elapsedTime ?? 0d;
            frame.SecondsPerTick = ticker?.interval ?? 0d;
            frame.Vertical = true;

            foreach (var entity in _entityRegistry.All)
            {
                if (entity.Get<EntityKind>()?.Kind != EntityType.Character)
                {
                    continue;
                }
                var body = entity.Get<GameFramework.World.Transform>();
                if (body == null || entity.Has<SkydiveDowned>())   //  얼린 채 가장 낮은 자리라 순위 맨 앞에 뜬다
                {
                    continue;
                }

                var visual = _actorRegistry.Get(entity.Id)?.visualGameObject;
                float y = visual != null ? visual.transform.position.y : body.Position.Y;
                int placement = entity.Get<FinishPlacement>()?.Value ?? 0;
                frame.Birds.Add(new RaceBirdSample(entity.Id, placement, -y));

                if (entity.Id == frame.MyId)
                {
                    frame.MyFinishedTick = MyFinishedTick(entity, placement, ticker);
                }
            }

            bool hasFinish = _finishLine.TryGet(out var bounds);
            //  맵이 올라온 뒤(결승선이 스스로 등록한 뒤) 찾는다. 못 찾으면 1초에 한 번만 다시 찾는다 —
            //  매 프레임 씬을 훑으면 낭비고, 스카이다이브 결승선은 맵 없이도 등록돼 맵이 늦게 뜰 수 있다.
            if (_startY == null && hasFinish && frame.NowSeconds - _lastLookupAt >= SpawnRetrySeconds)
            {
                _lastLookupAt = frame.NowSeconds;
                _startY = spawnTopY();
            }

            frame.StartX = _startY.HasValue ? -_startY.Value : 0f;
            //  위에서 떨어지니 결승 판정이 먼저 닿는 면은 윗면(max.y)이다.
            frame.FinishX = hasFinish ? -bounds.max.y : 0f;
            frame.HasCourse = _startY != null && hasFinish && frame.FinishX > frame.StartX;

            var pads = _savePads.All;
            for (int i = 0; i < pads.Count; i++)
            {
                frame.Marks.Add(-pads[i].TopY);
            }
        }

        private static float? FindSpawnTopY()
        {
            var points = UnityEngine.Object.FindObjectsByType<SpawnPoint>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (points.Length == 0)
            {
                return null;
            }
            float max = float.NegativeInfinity;
            foreach (var point in points)
            {
                max = Mathf.Max(max, point.transform.position.y);
            }
            return max;
        }
    }
}
