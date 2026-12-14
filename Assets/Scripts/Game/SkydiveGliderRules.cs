using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 스카이다이브 자세 모습의 계산 규칙 — 자세 → 애니메이터 값, 글라이더 펼침·접힘 크기, 옆으로 움직일 때 기울기.
    /// 규칙(속도·스태미나)은 건드리지 않는다. 보이는 것만 정한다.
    /// </summary>
    public static class SkydiveGliderRules
    {
        public const string SkydivingParam = "Skydiving";
        public const string GlidingParam = "Gliding";
        public const string DiveAxisParam = "DiveAxis";

        public const float OpenSeconds = 0.2f;
        public const float CloseSeconds = 0.12f;
        public const float MaxBankDegrees = 12f;
        //  이 옆 속도(m/s)에서 기울기가 최대가 된다.
        public const float BankFullSpeed = 6f;
        //  펼칠 때 끝에서 살짝 넘쳤다 돌아오는 정도(표준 ease-out-back 값 — 최대 약 1.1배).
        private const float Overshoot = 1.70158f;

        public readonly struct PoseParams
        {
            public readonly bool Skydiving;
            public readonly bool Gliding;
            public readonly float DiveAxis;

            public PoseParams(bool skydiving, bool gliding, float diveAxis)
            {
                Skydiving = skydiving;
                Gliding = gliding;
                DiveAxis = diveAxis;
            }
        }

        /// <summary>스카이다이빙 중이 아니면(걷기·그냥 떨어지기) 셋 다 꺼진다.</summary>
        public static PoseParams For(SkydiveMotionState motion, bool gliding, float axis)
        {
            bool skydiving = motion == SkydiveMotionState.Skydiving;
            return skydiving
                ? new PoseParams(true, gliding, Mathf.Clamp01(axis))
                : new PoseParams(false, false, 0f);
        }

        public static bool ShowGlider(SkydiveMotionState motion, bool gliding)
            => motion == SkydiveMotionState.Skydiving && gliding;

        /// <summary>펼치기 시작한 뒤 지난 시간 → 크기(0~1, 도중에 살짝 넘친다).</summary>
        public static float OpenScale(float secondsSinceOpen)
        {
            float t = Mathf.Clamp01(secondsSinceOpen / OpenSeconds) - 1f;
            return 1f + (Overshoot + 1f) * t * t * t + Overshoot * t * t;
        }

        /// <summary>접기 시작한 뒤 지난 시간 → 크기. 접기 시작할 때의 크기에서 같은 빠르기로 0까지.</summary>
        public static float CloseScale(float secondsSinceClose, float fromScale)
            => fromScale * (1f - Mathf.Clamp01(secondsSinceClose / CloseSeconds));

        /// <summary>몸 기준 옆 속도 → 기울기(도). 양수 = 오른쪽으로 움직임.</summary>
        public static float BankDegrees(float lateralSpeed)
            => Mathf.Clamp(lateralSpeed / BankFullSpeed, -1f, 1f) * MaxBankDegrees;
    }
}
