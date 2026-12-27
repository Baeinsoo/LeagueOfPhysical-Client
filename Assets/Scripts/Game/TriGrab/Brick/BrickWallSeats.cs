using UnityEngine;

namespace LOP
{
    /// <summary>서버 BrickWallSeats와 같은 식(클라 사본 — 한쪽만 고치면 몸·탑 자리가 갈린다). 장독 와장창 자리 — 탑을 둥글게 세우고 몸은 탑 바깥에서 탑을 본다. 자리 0이 +z, 번호가 오를수록 +x 쪽으로 돈다.</summary>
    public static class BrickWallSeats
    {
        public const int BrickWallMapId = 24;
        public const float BodyOffset = 1.05f;

        public static float TowerRadius(int n) => Mathf.Max(3.0f, n * 0.52f);

        private static Vector3 Radial(int seat, int n)
        {
            float a = seat * 2f * Mathf.PI / Mathf.Max(1, n);
            return new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
        }

        public static Vector3 TowerPos(int seat, int n) => Radial(seat, n) * TowerRadius(n);

        public static Vector3 BodyPos(int seat, int n) => Radial(seat, n) * (TowerRadius(n) + BodyOffset);

        /// <summary>몸이 원 가운데(탑) 쪽을 보는 각도(도). Unity 관례: yaw 0이 +z, 오른쪽으로 갈수록 커진다.</summary>
        public static float BodyYaw(int seat, int n)
        {
            var inward = -Radial(seat, n);
            return Mathf.Atan2(inward.x, inward.z) * Mathf.Rad2Deg;
        }

        /// <summary>입력의 AimYaw(방향 * 90도)를 쓸기 방향 0~3으로.</summary>
        public static int DirFromYaw(float yaw) => ((int)System.Math.Round(yaw / 90f) % 4 + 4) % 4;
    }
}
