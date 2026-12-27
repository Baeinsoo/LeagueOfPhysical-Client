using System.Collections.Generic;

namespace LOP
{
    /// <summary>지금 내 등수와 바로 위(1등이면 바로 아래) 사람과의 점수 차. 동점은 같은 등수다.</summary>
    public readonly struct ArcheryStanding : System.IEquatable<ArcheryStanding>
    {
        public readonly int Rank;
        public readonly bool Tied;
        /// <summary>견줄 사람의 등수. 모두 동점이면 0.</summary>
        public readonly int OtherRank;
        public readonly int Gap;

        public ArcheryStanding(int rank, bool tied, int otherRank, int gap)
        {
            Rank = rank; Tied = tied; OtherRank = otherRank; Gap = gap;
        }

        public bool Equals(ArcheryStanding o) => Rank == o.Rank && Tied == o.Tied && OtherRank == o.OtherRank && Gap == o.Gap;

        /// <summary><paramref name="scores"/>는 나를 포함한 모두의 점수.</summary>
        public static ArcheryStanding Of(List<int> scores, int mine)
        {
            int above = 0, same = 0, nextUp = int.MaxValue, nextDown = int.MinValue;
            foreach (int s in scores)
            {
                if (s > mine) { above++; if (s < nextUp) { nextUp = s; } }
                else if (s == mine) { same++; }
                else if (s > nextDown) { nextDown = s; }
            }
            int rank = above + 1;
            bool tied = same > 1;
            if (above > 0)
            {
                int higher = 0;
                foreach (int s in scores) { if (s > nextUp) { higher++; } }
                return new ArcheryStanding(rank, tied, higher + 1, nextUp - mine);
            }
            return nextDown == int.MinValue
                ? new ArcheryStanding(rank, tied, 0, 0)
                : new ArcheryStanding(rank, tied, rank + same, mine - nextDown);
        }
    }

    /// <summary>남이 먹은 그 과녁에 내 화살도 맞을 참이었나 — "가로챘다!"를 띄울지 정한다.</summary>
    public static class ArcheryRobbery
    {
        //  과녁까지는 길어야 0.6초다(55 m, 초속 90 m).
        private const int LookTicks = 50;

        public static bool WasAimedAt(in ArcheryShot shot, in ArcheryTarget target, long takenTick, float tickInterval)
        {
            for (long tick = System.Math.Max(shot.FireTick + 1, target.SpawnTick); tick <= shot.FireTick + LookTicks; tick++)
            {
                double at = tick - 0.5;
                if (ArcheryTargetMotion.IsAlive(target, at, tickInterval) == false)
                {
                    continue;
                }
                float to = (tick - shot.FireTick) * tickInterval;
                if (ArcheryHitTest.SegmentHitsTarget(ArcheryTrajectory.PositionAt(shot, to - tickInterval),
                                                     ArcheryTrajectory.PositionAt(shot, to),
                                                     ArcheryTargetMotion.PositionAt(target, at, tickInterval), target,
                                                     ArcheryTargetMotion.RadiusAt(target, at, tickInterval), out _, out _))
                {
                    return tick >= takenTick;
                }
            }
            return false;
        }
    }

    /// <summary>경기 속 인물이 한마디 한다(사과맨). 말은 화면이 그 자리에 띄운다 — 한 스코프 안의 알림이라 C# 이벤트로 충분하다.</summary>
    public sealed class ArcheryShouts
    {
        public event System.Action<UnityEngine.Vector3, string> Said;

        public void Say(UnityEngine.Vector3 at, string text) => Said?.Invoke(at, text);
    }
}
