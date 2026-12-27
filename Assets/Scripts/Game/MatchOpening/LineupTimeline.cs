using UnityEngine;

namespace LOP
{
    public enum LineupStart
    {
        /// <summary>출발이 아직 안 정해졌거나 소개까지 시간이 남았다.</summary>
        Wait,

        Play,

        /// <summary>앞부분을 놓쳤거나 소개가 없는 종목 — 이번 판은 소개하지 않는다.</summary>
        Skip,
    }

    public readonly struct LineupFrame
    {
        /// <summary>지금 차례인 선수(0부터).</summary>
        public readonly int Index;

        /// <summary>줄 가운데에서 카메라가 보는 곳까지의 옆 거리(m). 지나가는 방향이 +.</summary>
        public readonly float CameraX;

        public LineupFrame(int index, float cameraX)
        {
            Index = index;
            CameraX = cameraX;
        }
    }

    /// <summary>선수 소개 시간표. 모두 "소개가 시작된 지 몇 초"만으로 정해져, 누구 화면에서나 같은 순간에 같은 선수가 나온다.</summary>
    public static class LineupTimeline
    {
        public const float Spacing = 1.3f;

        /// <summary>이보다 늦게 알았으면 소개를 건너뛴다.</summary>
        public const double MaxLateSeconds = 1.0;

        /// <summary>끝에서 하얗게 차오르는 시간, 그리고 걷히는 시간.</summary>
        public const double FlashSeconds = 0.16;

        private const double SecondsPerTick = 0.02;
        public const double EnterSeconds = MatchOpening.EnterTicks * SecondsPerTick;
        public const double SecondsPerPlayer = MatchOpening.TicksPerPlayer * SecondsPerTick;

        //  다음 선수로 옮기는 시간. 나머지 동안은 Drift만큼 천천히 흐른다.
        private const float MoveSeconds = 0.42f;
        private const float Drift = 0.16f;
        private const float EnterDistance = 1.5f;

        public static float PlayerX(int index, int count) => (index - (count - 1) * 0.5f) * Spacing;

        public static LineupFrame At(double secondsIn, int count)
        {
            double sinceFirst = secondsIn - EnterSeconds;
            int index = Mathf.Clamp((int)System.Math.Floor(sinceFirst / SecondsPerPlayer), 0, Mathf.Max(0, count - 1));

            //  첫 선수에게는 들어오는 시간까지 합쳐 다가간다.
            float inTurn = (float)(index == 0 ? secondsIn : sinceFirst - index * SecondsPerPlayer);
            float turn = (float)(index == 0 ? SecondsPerPlayer + EnterSeconds : SecondsPerPlayer);
            float move = (float)(index == 0 ? MoveSeconds + EnterSeconds : MoveSeconds);

            float from = index == 0 ? -EnterDistance : Drift - Spacing;
            float x = PlayerX(index, count)
                + from * (1f - Mathf.SmoothStep(0f, 1f, inTurn / move))
                + Drift * Mathf.Clamp01(inTurn / turn);
            return new LineupFrame(index, x);
        }

        /// <summary>차례가 시작된 지 몇 초인가(아직이면 음수).</summary>
        public static double SecondsInTurn(double secondsIn, int index) => secondsIn - EnterSeconds - index * SecondsPerPlayer;

        /// <summary>하얀 덮개의 진하기 — 소개가 끝나는 순간 1.</summary>
        public static float Flash(double secondsIn, double introSeconds)
            => Mathf.Clamp01(1f - (float)(System.Math.Abs(secondsIn - introSeconds) / FlashSeconds));

        /// <summary>소개가 시작된 지 몇 초인가. 출발 틱에서 3·2·1과 소개 길이를 거꾸로 뺀다.</summary>
        public static double SecondsIn(long startTick, double secondsPerTick, double nowSeconds, int gameModeId, int players)
            => nowSeconds - (startTick - MatchOpening.LeadTicks(gameModeId, players)) * secondsPerTick;

        public static LineupStart Decide(long startTick, double secondsPerTick, double nowSeconds, int gameModeId, int players)
        {
            if (!MatchOpening.HasLineup(gameModeId)) return LineupStart.Skip;
            if (startTick == long.MaxValue || secondsPerTick <= 0d) return LineupStart.Wait;
            double secondsIn = SecondsIn(startTick, secondsPerTick, nowSeconds, gameModeId, players);
            if (secondsIn > MaxLateSeconds) return LineupStart.Skip;
            return secondsIn >= 0d && players > 0 ? LineupStart.Play : LineupStart.Wait;
        }
    }
}
