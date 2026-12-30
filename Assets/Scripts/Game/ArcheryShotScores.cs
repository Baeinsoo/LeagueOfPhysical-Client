using System.Collections.Generic;

namespace LOP
{
    /// <summary>
    /// 화살이 <b>화면에서 꽂힌 순간</b>과 <b>서버가 점수를 알려 준 순간</b>을 짝짓는다. 둘은 어느 쪽이 먼저 올지 모른다 —
    /// 점수만 먼저 띄우면 화살이 아직 날아가는데 "10점!"이 뜨고, 꽂힌 것만 보고 띄우면 서버와 다른 점수가 뜰 수 있다.
    /// </summary>
    public sealed class ArcheryShotScores
    {
        //  점수가 왔는데 화면의 화살이 끝내 안 꽂히면(내 계산만 빗나간 드문 경우) 이만큼 기다렸다 그냥 알린다.
        public const float WaitSeconds = 0.6f;

        private readonly Dictionary<(string shooterId, long fireTick), (int points, float at)> scored
            = new Dictionary<(string, long), (int, float)>();
        private readonly HashSet<(string, long)> landed = new HashSet<(string, long)>();
        private readonly HashSet<(string, long)> told = new HashSet<(string, long)>();

        public void Score(string shooterId, long fireTick, int points, float now) => scored[(shooterId, fireTick)] = (points, now);

        public void Land(string shooterId, long fireTick) => landed.Add((shooterId, fireTick));

        /// <summary>과녁을 못 맞히고 지나갔다. 같은 화살은 한 번만 참이고, 이미 점수가 온 화살은 거짓이다.</summary>
        public bool TryMiss(string shooterId, long fireTick)
        {
            var key = (shooterId, fireTick);
            return landed.Contains(key) == false && scored.ContainsKey(key) == false && told.Add(key);
        }

        /// <summary>이제 알려도 되는 화살 하나를 꺼낸다.</summary>
        public bool TryTake(float now, out string shooterId, out long fireTick, out int points)
        {
            foreach (var pair in scored)
            {
                if (landed.Contains(pair.Key) || now - pair.Value.at >= WaitSeconds)
                {
                    (shooterId, fireTick) = pair.Key;
                    points = pair.Value.points;
                    scored.Remove(pair.Key);
                    told.Add(pair.Key);
                    return true;
                }
            }
            shooterId = null;
            fireTick = 0;
            points = 0;
            return false;
        }
    }
}
