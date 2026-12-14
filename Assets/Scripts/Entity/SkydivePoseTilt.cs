using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 스카이다이브 자세별 몸 기울기(젤다식). 각도는 몸을 앞으로 숙이는 각(x축)이다 —
    /// 0 = 똑바로 섬, 90 = 배를 땅으로 엎드려 수평, 180 = 머리가 똑바로 아래.
    /// </summary>
    public static class SkydivePoseTilt
    {
        /// <summary>낙하: 큰대자로 엎드려 땅과 수평.</summary>
        public const float SpreadPitch = 90f;

        /// <summary>다이브: 머리부터 거의 수직. 180보다 조금 덜 숙여 가는 쪽으로 살짝 기운다.</summary>
        public const float DivePitch = 165f;

        /// <summary>패러세일: 손잡이에 매달린 듯 살짝 뒤로.</summary>
        public const float GlidePitch = -15f;

        /// <summary>회전 축 높이(치비 뿌리 = 발끝 기준) — 몸 가운데. 정수리가 1.40m라 그 절반.</summary>
        public const float PivotHeight = 0.7f;

        /// <summary>
        /// 이번 프레임 목표 각. 자세 중(Skydiving)일 때만 기운다 — 걷거나 그냥 떨어지는 중이면 똑바로 선다
        /// (뛰어오른 몸·선반에서 막 벗어난 몸이 엎드린 채 그려지지 않게).
        /// </summary>
        public static float TargetPitch(SkydiveMotionState motion, bool gliding, float axis)
        {
            if (motion != SkydiveMotionState.Skydiving)
            {
                return 0f;
            }
            return gliding ? GlidePitch : Mathf.Lerp(SpreadPitch, DivePitch, axis);
        }

        /// <summary>
        /// 치비 Model 자식의 기운 자세(뿌리 기준). 쉬는 자세 위에 몸 가운데(<see cref="PivotHeight"/>)를 축으로 pitch를 얹는다.
        /// 뿌리가 발끝이라 그냥 돌리면 그림이 판정 캡슐에서 0.7m 넘게 빠진다.
        /// </summary>
        public static void ModelPose(float pitch, Vector3 restPosition, Quaternion restRotation,
            out Vector3 position, out Quaternion rotation)
        {
            rotation = Quaternion.Euler(pitch, 0f, 0f) * restRotation;
            position = TiltPoint(pitch, restPosition);
        }

        /// <summary>뿌리 기준 점을 몸과 같은 축(몸 가운데)·같은 각으로 돌린 자리. 몸에 붙는 소품이 손·몸을 따라가게.</summary>
        public static Vector3 TiltPoint(float pitch, Vector3 rootLocalPoint)
        {
            Vector3 pivot = Vector3.up * PivotHeight;
            return pivot + Quaternion.Euler(pitch, 0f, 0f) * (rootLocalPoint - pivot);
        }
    }
}
