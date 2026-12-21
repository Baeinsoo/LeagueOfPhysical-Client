using UnityEngine;

namespace LOP
{
    /// <summary>엉덩방아 화면 규칙. 판정은 <see cref="SkydiveLanding"/>(공유) — 여기는 그림만.</summary>
    public static class SkydiveStumbleLook
    {
        /// <summary>엉덩방아 진행률(0~1) 중 가장 납작한 순간.</summary>
        public const float SquashAt = 0.15f;

        /// <summary>처음 본 진행률이 이보다 늦으면 따라잡지 않고 그 자리부터(재접속 등). 남의 엉덩방아는 서버 확정을 기다려 0.4쯤에 처음 보인다.</summary>
        private const float CatchUpMaxLate = 0.6f;

        /// <summary>처음 본 진행률로 따라잡기 시작점을 정한다. 0이면 따라잡지 않는다 — 쓰러짐 장면과 같은 방식(<see cref="SkydiveDownedLook.CatchUpFrom"/>).</summary>
        public static float CatchUpFrom(float firstSeen) => firstSeen > 0f && firstSeen <= CatchUpMaxLate ? firstSeen : 0f;

        /// <summary>보여 줄 진행률 — 처음 본 순간 쿵 직전(0)부터 두 배로 감다가 실제 진행을 따라잡으면 그대로.</summary>
        public static float Shown(float k, float from) => SkydiveDownedLook.CatchUp(k, from);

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
