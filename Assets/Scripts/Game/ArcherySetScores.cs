using System.Collections.Generic;

namespace LOP
{
    /// <summary>이번 세트에 내가 쏜 화살들의 점수. 쏜 순서대로 놓이고, 서버 점수가 다르면 같은 자리를 고친다.</summary>
    public sealed class ArcherySetScores
    {
        private readonly SortedList<long, int> points = new SortedList<long, int>();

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

        /// <summary>새 세트의 화살이면 지난 세트를 지운다. 늦게 온 지난 세트 소식은 버린다.</summary>
        public void Put(int round, long fireTick, int value)
        {
            if (round < Round)
            {
                return;
            }
            if (round > Round)
            {
                points.Clear();
                Round = round;
            }
            points[fireTick] = value;
        }
    }
}
