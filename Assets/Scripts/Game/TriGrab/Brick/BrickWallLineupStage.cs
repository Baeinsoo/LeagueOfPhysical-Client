using UnityEngine;

namespace LOP
{
    /// <summary>장독 와장창 소개 자리 — 경기장이 내 자리 쪽으로 돌아 있으니, 관중석을 비워 둔 내 쪽 입구에서 경기장을 등지고 선다.</summary>
    public sealed class BrickWallLineupStage : IMatchLineupStage
    {
        /// <summary>탑에서 입구까지(m). 양옆 관중석 끝보다 안쪽이라 뒤로 탑과 응원석이 다 보인다.</summary>
        private const float Out = 6f;

        private readonly BrickWallClientState state;
        private readonly CameraController camera;

        public BrickWallLineupStage(BrickWallClientState state, CameraController camera)
        {
            this.state = state;
            this.camera = camera;
        }

        public Camera Camera => camera != null ? camera.MainCamera : null;
        public Vector3 Center => Spot.Center;
        public float FacingYaw => Spot.FacingYaw;
        public Vector3 SunAngles => Spot.SunAngles;
        public int SideOf(string entityId) => 0;

        private LineupSpot Spot => For(state.Me != null ? state.Me.Seat : 0, state.Match != null ? state.Match.Players.Count : 1);

        public static LineupSpot For(int seat, int players)
        {
            int n = Mathf.Max(1, players);
            var outward = BrickWallLayout.RadialOf(seat, n);
            return new LineupSpot(outward * (BrickWallSeats.TowerRadius(n) + Out), Mathf.Atan2(outward.x, outward.z) * Mathf.Rad2Deg);
        }
    }
}
