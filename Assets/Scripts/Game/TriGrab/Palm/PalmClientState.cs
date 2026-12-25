using System;
using System.Collections.Generic;
using LOP.TriGrab;
using LOP.TriGrab.Palm;

namespace LOP
{
    /// <summary>
    /// 손바닥 수련 판 상태(클라). 서버가 보낸 상태로 판을 다시 짓고(Match), 내 선수(Me)만 서버가 아직 못 본
    /// 내 쓸기를 다시 얹어 앞서 보여 준다. 남의 선수는 서버 값 그대로다.
    /// </summary>
    public class PalmClientState
    {
        private const int NoStateWarnTicks = 250;

        private readonly IGameDataStore gameDataStore;
        private readonly Func<long> gameplayStartTick;
        private readonly List<(long tick, int dir)> localSwipes = new List<(long, int)>();
        private bool warnedNoState;

        /// <summary>gameplayStartTick: 클라 월드가 아는 출발 틱(MatchStartToC). 서버 Live 상태보다 먼저 안다.</summary>
        public PalmClientState(IGameDataStore gameDataStore, Func<long> gameplayStartTick)
        {
            this.gameDataStore = gameDataStore;
            this.gameplayStartTick = gameplayStartTick;
        }

        /// <summary>판을 여는 틱. 아직 모르면 long.MaxValue.</summary>
        public long OpenTick => gameplayStartTick();

        /// <summary>서버 상태 그대로(남의 선수 포함).</summary>
        public PalmMatch Match { get; private set; }

        /// <summary>내 선수 — 서버 사본 위에 미확정 쓸기를 얹은 예측. 상태를 받기 전엔 null.</summary>
        public PalmPlayer Me { get; private set; }

        public long ServerTick { get; private set; } = -1;
        public bool Received => Match != null;
        public string MyEntityId => gameDataStore.userEntityId;

        public bool Apply(PalmTrainingStateToC message)
        {
            if (message.Tick < ServerTick) return false;
            Match = PalmTrainingWire.FromWire(message);
            ServerTick = message.Tick;

            var serverMe = Match.Get(MyEntityId);
            if (serverMe == null)
            {
                Me = null;
                localSwipes.Clear();
                return true;
            }
            if (Me == null) Me = new PalmPlayer();
            PalmPrediction.Reconcile(Match.Sequence, Me, serverMe, ServerTick, localSwipes, Match.Phase == PalmPhase.Over, Match.EndTick);
            return true;
        }

        /// <summary>
        /// 이 틱에 쓸어도 서버가 받아 줄까 — 서버·예측과 같은 판단. 서버 Live 상태는 왕복 시간 뒤에야 오므로 단계가 아니라 틱으로 가른다.
        /// </summary>
        public bool CanSwipe(long tick) => IsOpen(tick) && !Me.Done && tick >= Me.StunUntilTick;

        public bool IsOpen(long tick)
        {
            if (Match == null || Me == null || Match.Phase == PalmPhase.Over) return false;
            long start = OpenTick;
            if (tick < start || tick - start >= PalmConfig.MatchCapTicks) return false;
            return Match.EndTick < 0 || tick < Match.EndTick;
        }

        public void PredictSwipe(int dir, long tick)
        {
            if (!IsOpen(tick)) return;
            if (PalmMatch.ApplySwipe(Match.Sequence, Me, dir, tick) != PalmSwipeResult.Ignored) localSwipes.Add((tick, dir));
        }

        /// <summary>선수들을 자리 순서로. 내 것은 예측 값이다.</summary>
        public void Collect(List<PalmPlayer> into)
        {
            into.Clear();
            if (Match == null) return;
            foreach (var p in Match.Players) into.Add(Me != null && p.EntityId == Me.EntityId ? Me : p);
        }

        /// <summary>출발 5초가 지나도록 상태를 한 번도 못 받았나(한 번만 true). 서버와 클라의 맵이 다를 때 생긴다.</summary>
        public bool ShouldWarnNoState(long tick)
        {
            if (warnedNoState || Received) return false;
            long start = OpenTick;
            if (start == long.MaxValue || tick - start < NoStateWarnTicks) return false;
            warnedNoState = true;
            return true;
        }
    }
}
