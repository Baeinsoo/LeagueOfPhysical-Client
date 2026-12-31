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
        /// <summary>지금 차례인 쌍(0부터).</summary>
        public readonly int Pair;

        /// <summary>이름표에 띄울 쌍. 카메라가 절반쯤 옮겨 간 뒤에 바뀐다 — 먼저 바꾸면 앞 사람 발밑에 새 이름이 뜬다.</summary>
        public readonly int NamedPair;

        /// <summary>줄 가운데에서 카메라가 보는 곳까지의 옆 거리(m). 지나가는 방향이 +.</summary>
        public readonly float CameraX;

        public LineupFrame(int pair, int namedPair, float cameraX)
        {
            Pair = pair;
            NamedPair = namedPair;
            CameraX = cameraX;
        }
    }

    /// <summary>선수 소개 시간표. 모두 "소개가 시작된 지 몇 초"만으로 정해져, 누구 화면에서나 같은 순간에 같은 선수가 나온다.</summary>
    public static class LineupTimeline
    {
        public const float PairSpacing = 3.1f;

        /// <summary>쌍의 가운데에서 한 사람까지의 옆 거리(m).</summary>
        public const float HalfPair = 0.62f;

        //  서로를 조금 향해 선다(도).
        private const float TurnToPartner = 10f;

        /// <summary>이보다 늦게 알았으면 소개를 건너뛴다.</summary>
        public const double MaxLateSeconds = 1.0;

        /// <summary>끝에서 하얗게 차오르는 시간, 그리고 걷히는 시간.</summary>
        public const double FlashSeconds = 0.16;

        private const double SecondsPerTick = 0.02;
        public const double EnterSeconds = MatchOpening.EnterTicks * SecondsPerTick;
        public const double SecondsPerPair = MatchOpening.TicksPerPair * SecondsPerTick;

        //  다음 쌍으로 옮기는 시간. 나머지 동안은 Drift만큼 천천히 흐른다.
        private const float MoveSeconds = 0.3f;
        private const float Drift = 0.14f;
        private const float EnterDistance = 1.5f;

        /// <summary>한 쌍 앞에 머무는 동안 카메라가 쌍의 가운데에서 벗어나 있는 평균 거리(m).</summary>
        public const float RestingCameraX = Drift * 0.5f;

        /// <summary>짝 없이 혼자 서는 선수인가 — 홀수일 때 마지막 한 명.</summary>
        public static bool IsAlone(int index, int count) => index % 2 == 0 && index == count - 1;

        private static float PairX(int pair, int count) => (pair - (MatchOpening.PairCount(count) - 1) * 0.5f) * PairSpacing;

        public static float PlayerX(int index, int count)
            => PairX(index / 2, count) + (IsAlone(index, count) ? 0f : index % 2 == 0 ? -HalfPair : HalfPair);

        /// <summary>정면에서 짝 쪽으로 돌아선 각도(도).</summary>
        public static float PlayerTurn(int index, int count)
            => IsAlone(index, count) ? 0f : index % 2 == 0 ? -TurnToPartner : TurnToPartner;

        public static LineupFrame At(double secondsIn, int count)
        {
            double sinceFirst = secondsIn - EnterSeconds;
            int pair = Mathf.Clamp((int)System.Math.Floor(sinceFirst / SecondsPerPair), 0, Mathf.Max(0, MatchOpening.PairCount(count) - 1));

            //  첫 쌍에게는 들어오는 시간까지 합쳐 다가간다.
            float inTurn = (float)(pair == 0 ? secondsIn : sinceFirst - pair * SecondsPerPair);
            float turn = (float)(pair == 0 ? SecondsPerPair + EnterSeconds : SecondsPerPair);
            float move = (float)(pair == 0 ? MoveSeconds + EnterSeconds : MoveSeconds);

            float from = pair == 0 ? -EnterDistance : Drift - PairSpacing;
            float x = PairX(pair, count)
                + from * (1f - Mathf.SmoothStep(0f, 1f, inTurn / move))
                + Drift * Mathf.Clamp01(inTurn / turn);
            int named = pair > 0 && inTurn < move * 0.5f ? pair - 1 : pair;
            return new LineupFrame(pair, named, x);
        }

        /// <summary>그 선수의 쌍 차례가 시작된 지 몇 초인가(아직이면 음수).</summary>
        public static double SecondsInTurn(double secondsIn, int index) => secondsIn - EnterSeconds - index / 2 * SecondsPerPair;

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
