using System;
using System.Collections.Generic;
using LOP.TriGrab;
using LOP.TriGrab.Brick;

namespace LOP
{
    /// <summary>
    /// 벽 허물기 판 상태(클라). 서버가 보낸 상태로 판을 다시 짓고(Match), 내 선수(Me)만 서버가 아직 못 본
    /// 내 쓸기를 다시 얹어 앞서 보여 준다. 남의 선수는 서버 값 그대로다.
    /// </summary>
    public class BrickWallClientState
    {
        private readonly IGameDataStore gameDataStore;
        private readonly List<(long tick, int dir)> localSwipes = new List<(long, int)>();

        private readonly Func<long> gameplayStartTick;
        private List<BrickIncoming> pendingJunk = new List<BrickIncoming>();
        private bool warnedNoState;

        /// <summary>월드의 출발 틱을 모르는 곳(시험)용 — 서버 상태의 시작 틱을 쓴다.</summary>
        public BrickWallClientState(IGameDataStore gameDataStore) : this(gameDataStore, null) { }

        /// <summary>gameplayStartTick: 클라 월드가 아는 출발 틱(MatchStartToC). 서버 Live 상태보다 먼저 안다.</summary>
        public BrickWallClientState(IGameDataStore gameDataStore, Func<long> gameplayStartTick)
        {
            this.gameDataStore = gameDataStore;
            this.gameplayStartTick = gameplayStartTick;
        }

        private long StartTick => gameplayStartTick != null ? BrickConfig.MatchStartTick(gameplayStartTick())
            : (Match != null && Match.StartTick >= 0 ? Match.StartTick : long.MaxValue);

        /// <summary>판을 여는 틱(출발 틱 + 입장 연출). 아직 모르면 long.MaxValue. 입장 연출·카운트다운이 이 틱을 기준으로 그린다.</summary>
        public long OpenTick => StartTick;

        /// <summary>서버 상태 그대로(남의 선수 포함).</summary>
        public BrickMatch Match { get; private set; }

        /// <summary>내 선수 — 서버 사본 위에 미확정 쓸기를 얹은 예측. 상태를 받기 전엔 null.</summary>
        public BrickPlayer Me { get; private set; }

        public long ServerTick { get; private set; } = -1;
        public bool Received => Match != null;
        public string MyEntityId => gameDataStore.userEntityId;

        /// <summary>상태를 받았거나 내가 쓸었을 때마다. 그림·HUD가 다시 읽는다.</summary>
        public event Action Changed;

        public bool Apply(BrickWallStateToC message)
        {
            if (message.Tick < ServerTick)
            {
                return false;
            }
            Match = BrickWallWire.FromWire(message);
            ServerTick = message.Tick;

            var serverMe = Match.Get(MyEntityId);
            if (serverMe == null)
            {
                Me = null;
                localSwipes.Clear();
            }
            else
            {
                if (Me == null) Me = new BrickPlayer();
                pendingJunk = BrickPrediction.Reconcile(Me, serverMe, ServerTick, localSwipes, Match.Incoming,
                    Match.Phase == BrickPhase.Over, Match.EndTick);
            }
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// 이 틱에 쓸어도 서버가 받아 줄까 — 서버·예측과 같은 판단. 서버는 출발 틱 + 입장 연출(MatchStartTick)에 판을 열고
        /// 상한·끝 틱에 닫는다. 서버 Live 상태는 왕복 시간 뒤에야 오므로 단계가 아니라 틱으로 가른다.
        /// </summary>
        public bool CanSwipe(long tick)
        {
            if (Match == null || Me == null || Match.Phase == BrickPhase.Over) return false;
            long start = StartTick;
            if (tick < start || tick - start >= BrickConfig.MatchCapTicks) return false;
            if (Match.EndTick >= 0 && tick >= Match.EndTick) return false;
            return !Me.Done && tick >= Me.StunUntilTick;
        }

        public void PredictSwipe(int dir, long tick)
        {
            if (Match == null || Me == null || Match.Phase == BrickPhase.Over) return;
            long start = StartTick;
            if (tick < start || tick - start >= BrickConfig.MatchCapTicks) return;
            if (Match.EndTick >= 0 && tick >= Match.EndTick) return;
            BrickPrediction.LandBefore(Me, pendingJunk, tick);
            if (BrickMatch.ApplySwipe(Me, dir, tick) == BrickSwipeResult.Ignored)
            {
                Changed?.Invoke();
                return;
            }
            localSwipes.Add((tick, dir));
            Changed?.Invoke();
        }

        /// <summary>출발 5초가 지나도록 상태를 한 번도 못 받았나(한 번만 true). 서버와 클라의 맵이 다를 때 생긴다.</summary>
        public bool ShouldWarnNoState(long tick)
        {
            if (warnedNoState || Received) return false;
            long start = StartTick;
            if (start == long.MaxValue || tick - start < NoStateWarnTicks) return false;
            warnedNoState = true;
            return true;
        }

        private const int NoStateWarnTicks = 250;
    }
}
