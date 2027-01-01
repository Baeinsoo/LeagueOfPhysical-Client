using System.Collections.Generic;

namespace LOP
{
    /// <summary>
    /// 화살이 <b>화면에서 꽂힌 순간</b>과 <b>서버가 점수를 알려 준 순간</b>을 짝짓는다. 둘은 어느 쪽이 먼저 올지 모른다 —
    /// 점수만 먼저 띄우면 화살이 아직 날아가는데 "10점!"이 뜬다. 꽂힐 때 먼저 보여 준 점수가 맞았는지도 이때 확인한다.
    /// </summary>
    public sealed class ArcheryShotScores
    {
        //  점수가 왔는데 화면의 화살이 끝내 안 꽂히면(내 계산만 빗나간 드문 경우) 이만큼 기다렸다 그냥 알린다.
        public const float WaitSeconds = 0.6f;

        private readonly Dictionary<(string shooterId, long fireTick), (int points, float at)> scored
            = new Dictionary<(string, long), (int, float)>();
        private readonly HashSet<(string, long)> landed = new HashSet<(string, long)>();
        private readonly HashSet<(string, long)> told = new HashSet<(string, long)>();
        private readonly Dictionary<(string shooterId, long fireTick), int> shown = new Dictionary<(string, long), int>();
        private (string, long) lastShown;
        private int shownRound = -1;
        private int shownPoints;
        private int resultRound = -1;
        private int resultPoints;

        public void Score(string shooterId, long fireTick, int points, float now) => scored[(shooterId, fireTick)] = (points, now);

        public void Land(string shooterId, long fireTick) => landed.Add((shooterId, fireTick));

        /// <summary>과녁을 못 맞히고 지나갔다. 같은 화살은 한 번만 참이고, 이미 점수가 온 화살은 거짓이다.</summary>
        public bool TryMiss(string shooterId, long fireTick)
        {
            var key = (shooterId, fireTick);
            return landed.Contains(key) == false && scored.ContainsKey(key) == false && told.Add(key);
        }

        /// <summary>서버 점수를 기다리지 않고 이 점수를 먼저 보여 줘도 되나. 이미 알린 화살이면 거짓이다.</summary>
        public bool TryShow(string shooterId, long fireTick, int round, int points)
        {
            if (told.Contains((shooterId, fireTick)))
            {
                return false;
            }
            Show(shooterId, fireTick, round, points);
            return true;
        }

        public void Show(string shooterId, long fireTick, int round, int points)
        {
            lastShown = (shooterId, fireTick);
            shown[lastShown] = points;
            shownRound = round;
            shownPoints = points;
        }

        /// <summary>보여 준 점수를 무른다. 뒤늦게 서버 점수가 오면 처음 보는 것처럼 다시 알린다.</summary>
        public void Forget(string shooterId, long fireTick) => shown.Remove((shooterId, fireTick));

        public bool IsShown(string shooterId, long fireTick) => shown.ContainsKey((shooterId, fireTick));

        public bool IsShown(string shooterId, long fireTick, int points) => shown.TryGetValue((shooterId, fireTick), out int told) && told == points;

        /// <summary>꽂힌 자리로 셈한 점수 대신 보여 줄 점수. 그 라운드 결과가 이미 왔으면 결과가 맞다.</summary>
        public int PointsToShow(int round, int points) => round == resultRound ? resultPoints : points;

        /// <summary>라운드 결과의 내 점수가 보여 준 것과 다른가. 서버가 못 받은 화살은 적중 소식이 아예 없어 여기서만 드러난다.</summary>
        public bool TryFixByResult(int round, int points)
        {
            resultRound = round;
            resultPoints = points;
            if (shownRound < 0 || round != shownRound || points == shownPoints)
            {
                return false;
            }
            shownPoints = points;
            shown[lastShown] = points;
            return true;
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
