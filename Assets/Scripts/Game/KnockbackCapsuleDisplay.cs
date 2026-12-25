using UnityEngine;

namespace LOP
{
    /// <summary>캡슐 그림의 높이·크기·시간 식. 화면(뷰)과 시험이 같은 식을 쓴다.</summary>
    public static class KnockbackCapsuleDisplay
    {
        public const float DropHeight = 5f;
        public const float LandSeconds = 0.35f;
        public const float PopInSeconds = 0.18f;
        public const float BreakSeconds = 0.55f;

        /// <summary>떨어지는 높이(m). 처음엔 천천히, 닿을 때 가장 빠르다.</summary>
        public static float FallHeight(float progress01) => DropHeight * (1f - progress01 * progress01);

        /// <summary>
        /// 떨어지는 동안의 크기 배율. 카메라가 위에 있어 높이 뜬 물건은 크게 보인다 — 가까워진 만큼 줄여 화면에서는 늘 같은 크기로 보이게 한다.
        /// </summary>
        public static float PerspectiveScale(Vector3 camera, Vector3 cameraForward, Vector3 at, Vector3 ground)
        {
            float landed = Vector3.Dot(ground - camera, cameraForward);
            float now = Vector3.Dot(at - camera, cameraForward);
            if (landed <= 0.01f) return 1f;
            return Mathf.Clamp(now / landed, 0.2f, 1f);
        }

        /// <summary>착지 뒤 눌렸다 튀는 모양. x = 옆 배율, y = 높이 배율. 끝나면 (1, 1).</summary>
        public static Vector2 LandSquash(float secondsSinceLanding)
        {
            if (secondsSinceLanding < 0f || secondsSinceLanding >= LandSeconds) return Vector2.one;
            float t = secondsSinceLanding / LandSeconds;
            float wave = Mathf.Cos(t * Mathf.PI * 2.5f) * (1f - t);
            return new Vector2(1f + 0.16f * wave, 1f - 0.24f * wave);
        }
    }
}
