using UnityEngine;

namespace LOP
{
    /// <summary>선수 소개 줄이 서는 자리 하나.</summary>
    public readonly struct LineupSpot
    {
        public readonly Vector3 Center;

        /// <summary>선수들이 바라보는 방향(도).</summary>
        public readonly float FacingYaw;

        public readonly Vector3 SunAngles;

        public LineupSpot(Vector3 center, float facingYaw, float sunPitch = 38f, float sunSide = 52f)
        {
            Center = center;
            FacingYaw = facingYaw;
            //  해는 카메라 쪽에서 옆으로 비춘다 — 어느 쪽을 보고 서도 얼굴 한쪽이 밝다.
            SunAngles = new Vector3(sunPitch, facingYaw + 180f + sunSide, 0f);
        }
    }

    /// <summary>
    /// 맵마다 소개 줄이 설 자리. 뒤로 그 경기장다운 것이 보이고, 실제 선수들과 겹치지 않는 곳을 화면으로 보고 골랐다.
    /// 넉백은 경기장 크기가 맵마다 달라 <see cref="KnockbackLineupStage"/>가 따로 계산한다.
    /// </summary>
    public static class LineupSpots
    {
        public static bool Has(int mapId) => Find(mapId).HasValue;

        /// <summary>자리를 안 정한 맵은 원점에 세운다 — 소개가 빠지는 것보다 낫다.</summary>
        public static LineupSpot For(int mapId) => Find(mapId) ?? new LineupSpot(Vector3.zero, 180f);

        private static LineupSpot? Find(int mapId) => mapId switch
        {
            2 => new LineupSpot(new Vector3(0f, 1.6f, -14f), 180f),        // 그랑프리 현수막과 광부 응원단
            3 => new LineupSpot(new Vector3(0f, 0f, -3.5f), 180f),         // 동전이 놓인 판
            7 or 13 or 28 => new LineupSpot(new Vector3(0f, 0f, 1f), 180f),      // 과녁과 양옆 응원석
            8 => new LineupSpot(new Vector3(0f, 0f, 0f), 180f),            // 체육관 한가운데
            12 => new LineupSpot(new Vector3(0f, 1601.5f, 18.5f), 0f),     // 뛰어내릴 구멍
            14 => new LineupSpot(new Vector3(-11.6f, 0f, 25.6f), 90f),     // 들판
            20 => new LineupSpot(new Vector3(0f, 0f, -4f), 180f),          // 출발선과 첫 울타리
            23 => new LineupSpot(new Vector3(0f, 0f, -8.5f), 180f),        // 트랙과 회전판
            24 => new LineupSpot(new Vector3(0f, 0f, -14f), 180f),         // 장독 탑과 응원석
            27 => new LineupSpot(new Vector3(0f, 0f, 0f), 180f),           // 수련장 매트
            _ => null,
        };
    }
}
