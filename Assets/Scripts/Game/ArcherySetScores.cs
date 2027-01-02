using System.Collections.Generic;

namespace LOP
{
    /// <summary>
    /// 이번 세트에 내가 쏜 화살들의 점수. 쏜 순서대로 놓이고, 서버 점수가 다르면 같은 자리를 고친다.
    /// 꽂히자마자 내 셈으로 먼저 적으므로, 서버가 끝내 말이 없는 화살은 <see cref="TrySettle"/>이 바로잡는다.
    /// </summary>
    public sealed class ArcherySetScores
    {
        /// <summary>꽂힌 뒤 이만큼 지나도 서버 점수가 안 오면 맞지 않은 것으로 본다.</summary>
        public const float HearSeconds = 1f;

        private readonly SortedList<long, int> points = new SortedList<long, int>();
        private readonly Dictionary<long, float> unheard = new Dictionary<long, float>();

        public int Round { get; private set; } = -1;
        public IList<int> Points => points.Values;

        public int Sum
        {
            get
            {
                int sum = 0;
                foreach (int p in points.Values) { sum += p; }
                return sum;
            }
        }

        /// <summary>한 세트의 화살 <paramref name="arrows"/>발이 모두 10점인가.</summary>
        public bool IsPerfect(int arrows) => points.Count == arrows && Sum == arrows * ArcherySteps.TopPoints;

        /// <summary>새 세트의 화살이면 지난 세트를 지운다. 늦게 온 지난 세트 소식은 버린다.</summary>
        public void Put(int round, long fireTick, int value, float now = 0f)
        {
            if (round < Round)
            {
                return;
            }
            if (round > Round)
            {
                points.Clear();
                unheard.Clear();
                Round = round;
            }
            points[fireTick] = value;
            unheard[fireTick] = now;
        }

        /// <summary>서버가 이 화살의 점수를 알려 왔다.</summary>
        public void Hear(long fireTick) => unheard.Remove(fireTick);

        /// <summary>
        /// 서버가 말이 없는 화살 하나를 바로잡는다. 서버가 아예 못 받은 화살(적은 수가 <paramref name="fired"/>보다 많다)은
        /// 빼고, 나머지는 빗나간 것이라 0점으로 고친다. 고친 것이 없으면 거짓.
        /// </summary>
        /// <param name="fired">서버 기준으로 이 세트에 쏜 화살 수.</param>
        public bool TrySettle(float now, int fired, out long fireTick, out bool lost)
        {
            lost = points.Count > fired;
            foreach (var pair in unheard)
            {
                fireTick = pair.Key;
                if (now - pair.Value < HearSeconds || (lost == false && points[fireTick] == 0))
                {
                    continue;
                }
                if (lost)
                {
                    points.Remove(fireTick);
                    unheard.Remove(fireTick);
                }
                else
                {
                    points[fireTick] = 0;
                }
                return true;
            }
            fireTick = 0;
            return false;
        }
    }
}
