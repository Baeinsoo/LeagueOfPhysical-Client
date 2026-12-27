using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 화면 속 내 활의 모양 계산 — 얼마나 당겼는지로 활대 휨·시위 자리·떨림을 정한다. 그림일 뿐이라 판정과 무관하다.
    /// 활의 좌표: 원점이 손잡이, +Y가 위쪽 활대, +Z가 과녁 쪽, −Z가 내 쪽(시위를 당기는 쪽).
    /// </summary>
    public static class ArcheryBowPose
    {
        public const float LimbLength = 0.5f;
        /// <summary>안 당겼을 때 활 끝이 내 쪽으로 휘어 나온 거리.</summary>
        public const float RestBend = 0.13f;
        /// <summary>다 당겼을 때 더 휘는 거리.</summary>
        public const float DrawnBend = 0.12f;
        /// <summary>다 당겼을 때 시위 가운데가 활 끝에서 더 물러나는 거리.</summary>
        public const float DrawLength = 0.3f;
        public const float VibrateSeconds = 0.3f;

        /// <summary>손잡이(0)에서 활 끝(1)까지 활대 위의 점. 위쪽 활대 기준이고 아래쪽은 y만 뒤집는다.</summary>
        public static Vector3 LimbPoint(float along01, float draw01)
        {
            float a = Mathf.Clamp01(along01);
            float d = Mathf.Clamp01(draw01);
            //  많이 휠수록 끝이 손잡이 쪽으로 조금 내려와 활대 길이가 늘어나 보이지 않는다.
            float y = a * LimbLength * (1f - 0.1f * d * a);
            float z = -(RestBend + DrawnBend * d) * a * a;
            return new Vector3(0f, y, z);
        }

        /// <summary>시위 가운데(화살 꼬리가 걸리는 곳)의 z. 놓은 뒤 떨림 <paramref name="wobble"/>을 더한다.</summary>
        public static float NockZ(float draw01, float wobble = 0f)
            => LimbPoint(1f, draw01).z - DrawLength * Mathf.Clamp01(draw01) + wobble;

        /// <summary>놓은 뒤 t초의 시위 떨림(m). 점점 작아져 <see cref="VibrateSeconds"/>에 멈춘다.</summary>
        public static float WobbleAt(float secondsSinceRelease)
        {
            if (secondsSinceRelease < 0f || secondsSinceRelease >= VibrateSeconds)
            {
                return 0f;
            }
            float left = 1f - secondsSinceRelease / VibrateSeconds;
            return 0.05f * left * left * Mathf.Cos(secondsSinceRelease * 90f);
        }

        /// <summary>
        /// 화각이 좁아져도 활이 화면에서 같은 크기로 보이게 하는 배수. 안 하면 당길 때 활이 두 배로 커져 과녁을 덮는다.
        /// </summary>
        public static float ScreenLock(float fieldOfView)
            => Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(ArcheryAimView.WideFov * 0.5f * Mathf.Deg2Rad);
    }
}
