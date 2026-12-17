using UnityEngine;

namespace LOP
{
    /// <summary>엉덩방아 화면 규칙. 판정은 <see cref="SkydiveLanding"/>(공유) — 여기는 그림만.</summary>
    public static class SkydiveStumbleLook
    {
        /// <summary>엉덩방아 진행률(0~1) 중 가장 납작한 순간.</summary>
        public const float SquashAt = 0.15f;

        /// <summary>
        /// Model 크기 곱. 쿵 하고 납작해졌다가 한 번 길쭉하게 튀어 오르고 가라앉는다.
        /// 위아래가 줄면 옆이 그만큼 퍼진다(부피 유지).
        /// </summary>
        public static Vector3 Squash(float k)
        {
            k = Mathf.Clamp01(k);
            float y;
            if (k < SquashAt)
            {
                float a = k / SquashAt;
                y = 1f - 0.5f * (1f - (1f - a) * (1f - a) * (1f - a));
            }
            else
            {
                float u = (k - SquashAt) / (1f - SquashAt);
                y = 1f - 0.5f * Mathf.Exp(-5f * u) * Mathf.Cos(3f * Mathf.PI * u);
            }
            float side = 1f / Mathf.Sqrt(y);
            return new Vector3(side, y, side);
        }

    }
}
