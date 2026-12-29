using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 물풍선 양궁 결과 연출의 시간표 — 결과가 열린 뒤 몇 초에 바늘이 "철컥" 내려오고 풍선이 터지고 바다에 빠지나.
    /// 소리·그림·HUD가 모두 여기서 답을 얻어 한 박자로 움직인다. 라운드 사이 결과 시간(3.8초) 안에 끝난다.
    /// </summary>
    public static class ArcheryNeedleShow
    {
        /// <summary>머리 위에 점수가 뜨는 때.</summary>
        public const float ScoreAt = 0.35f;

        /// <summary>철컥 세 번. 뒤로 갈수록 뜸을 들인다. 모두의 바늘이 같은 박자에 내려온다.</summary>
        private static readonly float[] ClunkTimes = { 0.95f, 1.3f, 1.75f };
        private const float DropSeconds = 0.09f;

        /// <summary>바늘이 닿고 나서 터지기까지. 다들 숨을 참는 시간이다.</summary>
        public const float HoldSeconds = 0.5f;
        /// <summary>터진 뒤 물에 떠밀리기 시작하기까지, 그리고 바다에 빠지기까지.</summary>
        public const float SwayAt = 0.25f;
        public const float SplashAt = 0.95f;
        /// <summary>빠진 뒤 튜브를 끼고 떠오르기까지.</summary>
        public const float SurfaceAt = 1.55f;

        /// <summary>남은 칸이 이 이하면 풍선이 삐걱이고 몸이 떨린다. 한 발이면 터질 수 있는 거리다.</summary>
        public const int DangerSteps = ArcheryNeedle.MaxLossPerArrow;

        public static int MaxClunks => ClunkTimes.Length;

        public static float ClunkAt(int index) => ClunkTimes[Mathf.Clamp(index, 0, ClunkTimes.Length - 1)];

        public static int ClunksDone(float t)
        {
            int done = 0;
            while (done < ClunkTimes.Length && t >= ClunkTimes[done]) { done++; }
            return done;
        }

        /// <summary>바늘 끝에서 풍선까지의 칸 수(그리는 값이라 소수). 닿으면 0에서 멈춘다.</summary>
        public static float StepsAt(int before, int loss, float t)
        {
            float steps = before;
            for (int i = 0; i < loss && i < ClunkTimes.Length; i++)
            {
                steps -= Mathf.Clamp01((t - ClunkTimes[i]) / DropSeconds);
            }
            return Mathf.Max(0f, steps);
        }

        /// <summary>바늘이 풍선에 닿는 때. 안 닿으면 무한대.</summary>
        public static float TouchAt(int before, int loss)
            => loss < before || loss <= 0 ? float.PositiveInfinity : ClunkAt(Mathf.Max(1, before) - 1) + DropSeconds;

        public static float PopAt(int before, int loss) => TouchAt(before, loss) + HoldSeconds;

        /// <summary>
        /// 안 깎인 사람의 헛방 — 첫 철컥에 바늘이 반 칸 내려오는 척하다 튕겨 올라간다(칸 수, 양수가 아래).
        /// </summary>
        public static float FakeOut(float t)
        {
            float s = t - ClunkTimes[0];
            if (s < 0f || s > 0.7f) { return 0f; }
            if (s < DropSeconds) { return 0.7f * s / DropSeconds; }
            float after = s - DropSeconds;
            return 0.7f * Mathf.Exp(-after * 6f) * Mathf.Cos(after * 28f);
        }

        /// <summary>몸이 움찔하는 세기(0~1). 자기 바늘이 내려올 때마다 한 번.</summary>
        public static float FlinchAt(int loss, float t)
        {
            float strongest = 0f;
            for (int i = 0; i < loss && i < ClunkTimes.Length; i++)
            {
                float s = t - ClunkTimes[i];
                if (s >= 0f) { strongest = Mathf.Max(strongest, 1f - s / 0.28f); }
            }
            return strongest;
        }
    }

    /// <summary>터진 뒤 그 사람의 몸 — 물벼락에 얼었다가, 절벽 뒤로 떠밀려 빙글 돌며 떨어지고, 튜브를 끼고 떠오른다.</summary>
    public readonly struct ArcheryWashPose
    {
        /// <summary>제자리에서 과녁 반대쪽으로 밀린 거리(m).</summary>
        public readonly float Back;
        public readonly float Up;
        /// <summary>뒤로 넘어가며 도는 각(도).</summary>
        public readonly float Tumble;
        /// <summary>바다에서는 절벽 쪽이 아니라 카메라 쪽을 본다(도).</summary>
        public readonly float Turn;

        public ArcheryWashPose(float back, float up, float tumble, float turn)
        {
            Back = back; Up = up; Tumble = tumble; Turn = turn;
        }

        private const float SinkDepth = 1.6f;
        //  튜브를 끼고 가슴까지 잠긴 높이.
        private const float FloatDepth = 0.85f;

        /// <param name="age">터진 뒤 지난 시간(초).</param>
        /// <param name="phase">사람마다 다른 출렁임 박자.</param>
        public static ArcheryWashPose At(float age, float phase)
        {
            const float sea = ArcheryCliff.SeaLevel;
            const float back = ArcheryCliff.FloatBack;
            if (age < ArcheryNeedleShow.SwayAt)
            {
                return new ArcheryWashPose(0f, 0f, 0f, 0f);
            }
            if (age < ArcheryNeedleShow.SplashAt)
            {
                float t = (age - ArcheryNeedleShow.SwayAt) / (ArcheryNeedleShow.SplashAt - ArcheryNeedleShow.SwayAt);
                //  먼저 옆으로 밀리고 나중에 떨어진다 — 절벽 끝을 넘은 뒤에 가라앉아야 바위를 뚫지 않는다.
                float slide = 1f - (1f - t) * (1f - t);
                float up = 0.5f * Mathf.Sin(t * Mathf.PI) + (sea - FloatDepth) * t * t * t;
                return new ArcheryWashPose(back * slide, up, -360f * t * t, 180f * t);
            }
            if (age < ArcheryNeedleShow.SurfaceAt)
            {
                float t = (age - ArcheryNeedleShow.SplashAt) / (ArcheryNeedleShow.SurfaceAt - ArcheryNeedleShow.SplashAt);
                float dip = Mathf.Sin(t * Mathf.PI) * SinkDepth;
                return new ArcheryWashPose(back, sea - FloatDepth - dip, -360f, 180f);
            }
            float since = age - ArcheryNeedleShow.SurfaceAt;
            float bob = 0.12f * Mathf.Sin(since * 2.2f) + 0.05f * Mathf.Sin(since * 3.7f + phase);
            return new ArcheryWashPose(back, sea - FloatDepth + bob, -360f + 7f * Mathf.Sin(since * 1.7f),
                                       180f + 12f * Mathf.Sin(since * 0.9f));
        }
    }

    /// <summary>절벽 사대의 치수(m). 배경·떨어지는 몸·카메라가 같은 숫자를 쓴다.</summary>
    public static class ArcheryCliff
    {
        /// <summary>발밑에서 절벽 끝까지. 뒤로 한 발이면 떨어진다.</summary>
        public const float EdgeBack = 1.1f;
        /// <summary>사대 바닥 기준 바다 높이.</summary>
        public const float SeaLevel = -3.4f;
        /// <summary>떨어진 사람이 떠 있는 자리(사대에서 뒤로).</summary>
        public const float FloatBack = 3.4f;
    }
}
