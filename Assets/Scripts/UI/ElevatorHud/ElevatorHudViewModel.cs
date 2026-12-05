using System.Collections.Generic;

namespace LOP.UI
{
    /// <summary>
    /// 엘리베이터 HUD 값 — 남은 시간·점수판·내가 든 짐. 전부 서버 상태에서 읽기만 한다(점수는 서버가 정한다).
    /// 글은 값이 바뀔 때만 새로 만든다(매 프레임 문자열을 만들지 않게).
    /// </summary>
    public class ElevatorHudViewModel : System.IDisposable
    {
        private const int TicksPerSecond = 50;
        private const int UrgentSeconds = 10;

        private readonly ElevatorClientState state;
        private readonly IPlayerContext playerContext;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly GameFramework.Runner.IRunner runner;

        private int shownSecond = int.MinValue;
        private string timeText = "";
        private int carryKey = int.MinValue;
        private int rowsVersion = int.MinValue;
        private bool rowsUsedFallback;
        private int rowsRetryFrames;
        private int rowsRetries;
        private const int MaxNameRetries = 3;
        private readonly List<(string entityId, string name, int score, int seat)> rows =
            new List<(string, string, int, int)>();

        public ElevatorHudViewModel(ElevatorClientState state, IPlayerContext playerContext,
                                    GameFramework.World.EntityRegistry entityRegistry, GameFramework.Runner.IRunner runner)
        {
            this.state = state;
            this.playerContext = playerContext;
            this.entityRegistry = entityRegistry;
            this.runner = runner;
        }

        private static int SecondsLeft(long now, long endTick)
        {
            long ticks = endTick - now;
            return ticks <= 0 ? 0 : (int)((ticks + TicksPerSecond - 1) / TicksPerSecond);
        }

        /// <summary>"1:05". 10초 미만은 "9"처럼 초만. 끝 틱이 아직 없으면 빈 글.</summary>
        public static string TimeLeftText(long now, long endTick)
        {
            if (endTick < 0) return "";
            int s = SecondsLeft(now, endTick);
            if (s < UrgentSeconds) return s.ToString();
            return $"{s / 60}:{s % 60:00}";
        }

        public static bool TimeLeftUrgent(long now, long endTick) => endTick >= 0 && SecondsLeft(now, endTick) < UrgentSeconds;

        /// <summary>점수 내림차순, 같으면 자리 순.</summary>
        public static List<(string entityId, string name, int score, int seat)> ScoreRows(
            LOP.Elevator.ElevatorMatchState s, System.Func<string, string> nameOf)
        {
            var list = new List<(string entityId, string name, int score, int seat)>(s.Players.Count);
            foreach (var p in s.Players.Values) list.Add((p.EntityId, nameOf(p.EntityId), p.Score, p.Seat));
            list.Sort((a, b) => a.score != b.score ? b.score.CompareTo(a.score) : a.seat.CompareTo(b.seat));
            return list;
        }

        /// <summary>점수판 좌석 색 — 삼색 그랩과 같은 8색 표(좌석 번호로).</summary>
        public static UnityEngine.Color SeatColor(int seat) => TriGrabPalette.Seat(seat);

        /// <summary>"들고 있음: 5층 · 3kg". 짐이 없으면 빈 글.</summary>
        public static string CarryText(LOP.Elevator.ElevatorBox box) =>
            box == null ? "" : $"들고 있음: {box.Floor}층 · {box.Weight}kg";

        public bool Urgent { get; private set; }
        public string TimeText => timeText;
        public string CarryLabel { get; private set; } = "";
        public IReadOnlyList<(string entityId, string name, int score, int seat)> Rows => rows;
        /// <summary>점수판을 새로 짠 프레임에만 true — 뷰가 그때만 줄을 다시 쓴다.</summary>
        public bool RowsChanged { get; private set; }

        public string MyId => playerContext.entityId;

        public void Tick()
        {
            var s = state.State;
            Urgent = false;
            double render = ElevatorRenderTick.Local(runner);
            if (!double.IsNaN(render) && s.EndTick >= 0 && s.Phase == LOP.Elevator.ElevatorPhase.Live)
            {
                long now = (long)System.Math.Floor(render);
                int sec = SecondsLeft(now, s.EndTick);
                if (sec != shownSecond)
                {
                    shownSecond = sec;
                    timeText = TimeLeftText(now, s.EndTick);
                }
                Urgent = TimeLeftUrgent(now, s.EndTick);
            }
            else if (timeText.Length > 0 || shownSecond != int.MinValue)
            {
                shownSecond = int.MinValue;
                timeText = "";
            }

            LOP.Elevator.ElevatorBox carried = null;
            if (state.TryGetPlayer(MyId, out var me) && me.CarriedBoxId >= 0) carried = s.Box(me.CarriedBoxId);
            int key = carried == null ? -1 : (carried.Id * 1000 + carried.Weight) * 100 + carried.Floor;
            if (key != carryKey)
            {
                carryKey = key;
                CarryLabel = CarryText(carried);
            }

            // 이름은 몸의 룩에서 오므로 늦게 풀릴 수 있다 — 못 푼 줄이 있으면 가끔 다시 짠다.
            RowsChanged = false;
            bool sameVersion = rowsVersion == s.Version;
            if (sameVersion)
            {
                if (!rowsUsedFallback || rowsRetries >= MaxNameRetries) return;
                if (++rowsRetryFrames < 60) return;
                rowsRetries++;
            }
            else rowsRetries = 0;
            rowsVersion = s.Version;
            rowsRetryFrames = 0;
            rowsUsedFallback = false;
            var fresh = ScoreRows(s, NameOf);
            rows.Clear();
            rows.AddRange(fresh);
            RowsChanged = true;
        }

        private string NameOf(string id)
        {
            string name = PlayerNames.For(entityRegistry, id, null);
            if (name != null) return name;
            rowsUsedFallback = true;
            return state.TryGetPlayer(id, out var p) ? $"{p.Seat + 1}P" : "?";
        }

        public void Dispose() { }
    }
}
