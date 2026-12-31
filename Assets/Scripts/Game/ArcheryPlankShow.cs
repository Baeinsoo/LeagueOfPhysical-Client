using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 절벽 양궁의 떨어지는 시간표 — 마지막 칸이 벌어진 뒤 몇 초에 발판이 꺾이고, 허공을 달리고, 바다에 빠지나.
    /// 언제 화살을 하나씩 보여 주고 언제 발판이 벌어지는지는 서버와 같아야 해서 <see cref="ArcheryResultShow"/>에 있다.
    /// </summary>
    public static class ArcheryPlankShow
    {
        /// <summary>남은 칸이 이 이하면 한 발에 떨어질 수 있다.</summary>
        public const int DangerSteps = ArcherySteps.MaxLossPerArrow;

        /// <summary>발판이 아래로 꺾이는 때. 그다음 허공에서 "다다다" 달린다.</summary>
        public const float SnapAt = 0.3f;
        /// <summary>달리기를 멈추고 손을 흔드는 때.</summary>
        public const float WaveAt = 0.8f;
        /// <summary>뚝 떨어지기 시작하는 때.</summary>
        public const float DropAt = 1.2f;
        /// <summary>바다에 닿는 때, 오리 튜브를 타고 솟아오르는 때.</summary>
        public const float SplashAt = DropAt + 0.62f;
        public const float SurfaceAt = SplashAt + 0.35f;

        /// <summary>결과가 열린 뒤 <paramref name="t"/>초까지 벌어진 칸 수(이번에 잃은 만큼까지).</summary>
        public static int StepsDone(float t, int shooters, int loss)
        {
            int done = 0;
            while (done < loss && t >= ArcheryResultShow.StepAt(shooters, done)) { done++; }
            return done;
        }

        /// <summary>남은 칸이 0이 되는 때. 안 떨어지면 무한대.</summary>
        public static float FallAt(int before, int loss, int shooters)
            => loss <= 0 || loss < before ? float.PositiveInfinity
               : ArcheryResultShow.StepAt(shooters, Mathf.Max(1, before) - 1);
    }

    /// <summary>
    /// 절벽 사대의 치수(m). 발판은 바다 위에 서 있고, 절벽은 그 앞(과녁 쪽)에서 시작한다.
    /// 배경·발판·떨어지는 몸·카메라가 같은 숫자를 쓴다.
    /// </summary>
    public static class ArcheryCliff
    {
        /// <summary>시안(키 2.5 m)의 치수를 치비(키 1.47 m)에 맞춰 줄이는 배율.</summary>
        public const float Scale = 0.6f;
        /// <summary>사대 줄에서 절벽 끝까지. 8명이면 양 끝 사람이 0.6 m 앞에 서므로 그만큼 여유가 있다.</summary>
        public const float EdgeAhead = 1.3f;
        /// <summary>사대 바닥 기준 바다 높이.</summary>
        public const float SeaLevel = -5f * Scale;
    }
}
