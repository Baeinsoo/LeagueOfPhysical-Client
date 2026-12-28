using System;
using LOP.TriGrab.Brick;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 서버가 확인한 맞힘·틀림·완주로 개인 기록을 센다(장독 와장창·손바닥 수련이 함께 쓴다).
    /// <list type="bullet">
    /// <item>최고 연속 — 서버 맞힘·틀림 수의 변화로 센다(장독 와장창은 이 값 대신 서버의 최고 콤보를 적는다).
    /// 한 장에 틀림이 끼어 있으면 그 앞 맞힘이 틀림 앞인지 뒤인지 모르므로 이어 세지 않는다(적게 셀지언정 부풀리지 않는다).</item>
    /// <item>완주 시간 — 서버가 확인한 내 완주 틱 − 출발 틱. 완주를 처음 본 장이 이 스코프의 첫 장이면(재접속) 안 적는다. 판당 한 번.</item>
    /// <item>정확도 — 맞힘/(맞힘+틀림). 내가 완주했거나 판이 끝까지 간 경우에만 적는다(쓸기 0번이어도 안 적음).
    /// 최고 연속은 해낸 값 그대로라 중도 나가기에도 적는다.</item>
    /// </list>
    /// </summary>
    public sealed class BrickWallRecordTracker
    {
        public const double SecondsPerTick = 0.02d;

        private bool _seen;
        private bool _finishDone;
        private int _prevHits;
        private int _prevMiss;
        private int _run;

        public int BestStreak { get; private set; }

        /// <summary>적을 정확도(0~100, 소수 첫째 자리). 쓸기가 0번이면 null.</summary>
        public double? Accuracy { get; private set; }

        /// <summary>이번 장에서 새로 적을 완주 시간(초). 아니면 null.</summary>
        public double? Observe(BrickPlayer mine, long startTick, bool matchOver = false)
        {
            if (mine == null)
            {
                return null;
            }
            bool first = !_seen;
            _seen = true;

            int dHits = Math.Max(0, mine.Hits - _prevHits);
            int dMiss = Math.Max(0, mine.Miss - _prevMiss);
            _prevHits = Math.Max(_prevHits, mine.Hits);
            _prevMiss = Math.Max(_prevMiss, mine.Miss);
            if (first)
            {
                //  재접속으로 이미 쌓인 값은 이번 스코프가 본 연속이 아니다.
                dHits = 0;
                dMiss = 0;
            }
            if (dMiss > 0)
            {
                _run = 0;
            }
            else
            {
                _run += dHits;
            }
            if (_run > BestStreak)
            {
                BestStreak = _run;
            }

            int swipes = mine.Hits + mine.Miss;
            //  비율이라 중도 나가기·끊김에서 굳으면(첫 쓸기 100%) 이후 기록이 영영 안 깨진다 — 끝까지 간 판에서만 적는다.
            Accuracy = swipes > 0 && (mine.Done || matchOver) ? Math.Round(100d * mine.Hits / swipes, 1, MidpointRounding.AwayFromZero) : (double?)null;

            if (_finishDone || !mine.Done)
            {
                return null;
            }
            _finishDone = true;
            if (first || startTick < 0)
            {
                return null;
            }
            return (mine.DoneTick - startTick) * SecondsPerTick;
        }
    }

    /// <summary>
    /// 장독 와장창의 개인 기록 → 기록지. 서버가 보낸 상태(<see cref="BrickWallClientState.Match"/>)만 읽는다 —
    /// 내 예측(<see cref="BrickWallClientState.Me"/>)은 서버가 버린 입력을 품을 수 있어 거꾸로 갈 수 있다.
    /// </summary>
    public sealed class BrickWallRecordReporter : ITickable
    {
        private readonly BrickWallClientState _state;
        private readonly MatchRecordSheet _sheet;
        private readonly BrickWallRecordTracker _tracker = new BrickWallRecordTracker();
        private long _lastTick = -1;

        public BrickWallRecordReporter(BrickWallClientState state, MatchRecordSheet sheet)
        {
            _state = state;
            _sheet = sheet;
        }

        public void Tick()
        {
            if (!_state.Received || _state.ServerTick == _lastTick)
            {
                return;
            }
            _lastTick = _state.ServerTick;
            var mine = _state.Match.Get(_state.MyEntityId);
            double? seconds = _tracker.Observe(mine, _state.Match.StartTick, _state.Match.Phase == BrickPhase.Over);
            if (mine == null)
            {
                return;
            }
            if (mine.BestCombo > 0)
            {
                _sheet.Set(BrickWallRecordMetrics.BestCombo, mine.BestCombo);
            }
            if (_tracker.Accuracy.HasValue)
            {
                _sheet.Set(BrickWallRecordMetrics.Accuracy, _tracker.Accuracy.Value);
            }
            if (seconds.HasValue)
            {
                _sheet.Set(BrickWallRecordMetrics.FinishTime, seconds.Value);
            }
        }
    }
}
