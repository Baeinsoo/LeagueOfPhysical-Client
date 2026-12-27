using LOP.TriGrab.Brick;
using LOP.TriGrab.Palm;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 손바닥 수련의 개인 기록 → 기록지. 세는 법은 장독 와장창과 같아(<see cref="BrickWallRecordTracker"/>) 맞힘·틀림·완주 틱만 옮겨 넣는다.
    /// 서버가 확인한 값만 읽는다 — 내 예측은 서버가 버린 쓸기를 품을 수 있다.
    /// </summary>
    public sealed class PalmRecordReporter : ITickable
    {
        private readonly PalmClientState state;
        private readonly MatchRecordSheet sheet;
        private readonly BrickWallRecordTracker tracker = new BrickWallRecordTracker();
        private readonly BrickPlayer mine = new BrickPlayer();
        private long lastTick = -1;

        public PalmRecordReporter(PalmClientState state, MatchRecordSheet sheet)
        {
            this.state = state;
            this.sheet = sheet;
        }

        public void Tick()
        {
            if (!state.Received || state.ServerTick == lastTick) return;
            lastTick = state.ServerTick;
            var p = state.Match.Get(state.MyEntityId);
            if (p == null) return;
            mine.Hits = p.Hits;
            mine.Miss = p.Miss;
            mine.DoneTick = p.DoneTick;
            double? seconds = tracker.Observe(mine, state.Match.StartTick, state.Match.Phase == PalmPhase.Over);
            if (tracker.BestStreak > 0) sheet.Set(PalmRecordMetrics.BestStreak, tracker.BestStreak);
            if (tracker.Accuracy.HasValue) sheet.Set(PalmRecordMetrics.Accuracy, tracker.Accuracy.Value);
            if (seconds.HasValue) sheet.Set(PalmRecordMetrics.FinishTime, seconds.Value);
        }
    }
}
