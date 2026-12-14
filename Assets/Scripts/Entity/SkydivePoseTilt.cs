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
        /// 뿌리(발끝)를 축으로 돌린 몸을 몸 가운데 축으로 돈 것처럼 되돌리는 위치 보정.
        /// 발을 축으로 눕히면 그림이 판정 캡슐에서 0.7m 넘게 빠져 보인다.
        /// </summary>
        public static Vector3 PivotOffset(Quaternion upright, Quaternion tilted)
            => (upright * Vector3.up - tilted * Vector3.up) * PivotHeight;

        /// <summary>
        /// 보간기가 이 프레임에 써 놓은 뿌리 자세(위치·방향) 위에 기울기를 얹는다. 뿌리가 지난번에 내가 쓴
        /// 그대로면 보간기가 이번엔 안 쓴 것이다 — 그 위에 또 얹으면 위치가 쌓이고 방향을 거꾸로 읽으니 건너뛴다.
        /// </summary>
        public sealed class Writer
        {
            private bool wrote;
            private Vector3 writtenPosition;
            private Quaternion writtenRotation;

            public void Apply(Transform visual, float pitch)
            {
                if (wrote && visual.position == writtenPosition && visual.rotation == writtenRotation)
                {
                    return;
                }
                Quaternion upright = Quaternion.Euler(0f, visual.eulerAngles.y, 0f);
                Quaternion tilted = upright * Quaternion.Euler(pitch, 0f, 0f);
                visual.SetPositionAndRotation(visual.position + PivotOffset(upright, tilted), tilted);
                wrote = true;
                writtenPosition = visual.position;
                writtenRotation = visual.rotation;
            }
        }
    }
}
