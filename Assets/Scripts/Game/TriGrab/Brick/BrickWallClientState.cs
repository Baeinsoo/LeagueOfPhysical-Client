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

        public BrickWallClientState(IGameDataStore gameDataStore)
        {
            this.gameDataStore = gameDataStore;
        }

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
                BrickPrediction.Reconcile(Me, serverMe, ServerTick, localSwipes);
            }
            Changed?.Invoke();
            return true;
        }

        /// <summary>이 틱에 쓸어도 서버가 받아 줄까 — 서버·예측과 같은 판단.</summary>
        public bool CanSwipe(long tick)
        {
            if (Match == null || Me == null || Match.Phase != BrickPhase.Live) return false;
            if (Match.EndTick >= 0 && tick >= Match.EndTick) return false;
            return !Me.Done && tick >= Me.StunUntilTick;
        }

        public void PredictSwipe(int dir, long tick)
        {
            if (Match == null || Me == null || Match.Phase != BrickPhase.Live) return;
            if (Match.EndTick >= 0 && tick >= Match.EndTick) return;
            if (BrickMatch.ApplySwipe(Me, dir, tick) == BrickSwipeResult.Ignored) return;
            localSwipes.Add((tick, dir));
            Changed?.Invoke();
        }
    }
}
