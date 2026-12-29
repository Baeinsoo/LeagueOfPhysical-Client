using UnityEngine;

namespace LOP
{
    /// <summary>맵마다 정해 둔 자리(<see cref="LineupSpots"/>)를 쓰는 소개 자리. 팀이 없는 종목용이다.</summary>
    public sealed class MapLineupStage : IMatchLineupStage
    {
        private readonly LineupSpot spot;

        public MapLineupStage(Camera camera, LineupSpot spot)
        {
            Camera = camera;
            this.spot = spot;
        }

        public Camera Camera { get; }
        public Vector3 Center => spot.Center;
        public float FacingYaw => spot.FacingYaw;
        public Vector3 SunAngles => spot.SunAngles;
        public int SideOf(string entityId) => 0;
    }
}
