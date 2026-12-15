using UnityEngine;

namespace LOP
{
    /// <summary>쓰러진 몸의 만화 장면 수치 — 크기·흔들림·숨김. 시간은 0~1 진행률(<see cref="Progress"/>)로만 말한다.</summary>
    public static class SkydiveDownedLook
    {
        /// <summary>이 진행률부터 몸이 "펑" 하고 줄어 사라진다.</summary>
        public const float PoofAt = 0.85f;

        public static readonly Color ScorchColor = new Color(0.08f, 0.08f, 0.08f);

        private const float LandingSquashEnd = 0.08f;
        private static readonly Vector3 LandingFlat = new Vector3(1.4f, 0.15f, 1.4f);
        private const float DoorFlatZ = 0.08f;
        private const float DoorSwingAmplitude = 0.3f;
        private const float DoorSwingTrips = 2f;
        private const float DoorDrop = 1.5f;

        public static float Progress(float renderTick, long startTick, long endTick)
        {
            if (endTick <= startTick)
            {
                return 1f;
            }
            return Mathf.Clamp01((renderTick - startTick) / (endTick - startTick));
        }

        public static Vector3 ModelScale(SkydiveRespawnCause cause, float t)
        {
            Vector3 scale = Vector3.one;
            switch (cause)
            {
                case SkydiveRespawnCause.Landing:
                {
                    float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / LandingSquashEnd));
                    scale = Vector3.Lerp(Vector3.one, LandingFlat, k);
                    //  납작해진 뒤 한두 번 살짝 튀어 가라앉는다 — 0.08~0.3 사이만, 그 뒤엔 정확히 납작.
                    float after = (t - LandingSquashEnd) / 0.22f;
                    if (after > 0f && after < 1f)
                    {
                        float bounce = 0.15f * Mathf.Sin(after * Mathf.PI * 2f) * (1f - after);
                        scale.y *= 1f + bounce * 2f;
                        scale.x *= 1f - bounce * 0.3f;
                        scale.z *= 1f - bounce * 0.3f;
                    }
                    break;
                }
                case SkydiveRespawnCause.Door:
                {
                    float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.05f));
                    scale = new Vector3(1f, 1f, Mathf.Lerp(1f, DoorFlatZ, k));
                    break;
                }
            }

            float shrink = 1f - Mathf.Clamp01((t - PoofAt) / (1f - PoofAt));
            return scale * shrink;
        }

        public static Vector3 ModelOffset(SkydiveRespawnCause cause, float t)
        {
            if (cause != SkydiveRespawnCause.Door)
            {
                return Vector3.zero;
            }
            float u = Mathf.Clamp01(t / PoofAt);
            return new Vector3(DoorSwingAmplitude * Mathf.Sin(u * DoorSwingTrips * 2f * Mathf.PI), -DoorDrop * Mathf.SmoothStep(0f, 1f, u), 0f);
        }

        public static bool Hidden(float t) => t >= 1f;
    }

    /// <summary>머리 위에서 도는 별 셋 — 폭풍 기절과 쓰러짐이 같은 모양을 쓴다.</summary>
    public static class SkydiveStarsDraw
    {
        public static GameObject Make(Transform parent, Material starMaterial, string name = "StunStars")
        {
            var node = CardRushDraw.Node(name, parent);
            for (int k = 0; k < 3; k++)
            {
                float a = k * Mathf.PI * 2f / 3f;
                var s = CardRushDraw.Box("Star", node.transform, new Vector3(Mathf.Cos(a) * 1.3f, 0f, Mathf.Sin(a) * 1.3f), Vector3.one * 0.6f, starMaterial);
                s.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
            }
            return node;
        }
    }
}
