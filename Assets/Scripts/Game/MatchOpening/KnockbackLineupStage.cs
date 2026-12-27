using UnityEngine;

namespace LOP
{
    /// <summary>넉백 소개 자리 — 경기장 바깥쪽 바닥에서 가운데를 보고 선다. 뒤로 경기장 밖 풍경이 보인다.</summary>
    public sealed class KnockbackLineupStage : IMatchLineupStage
    {
        private readonly KnockbackClientState state;
        private readonly IGameDataStore gameDataStore;
        private readonly CameraController camera;

        public KnockbackLineupStage(KnockbackClientState state, IGameDataStore gameDataStore, CameraController camera)
        {
            this.camera = camera;
            this.state = state;
            this.gameDataStore = gameDataStore;
        }

        public Camera Camera => camera != null ? camera.MainCamera : null;
        public Vector3 Center => new Vector3(0f, 0f, 23.2f);
        public float FacingYaw => 180f;
        public Vector3 SunAngles => new Vector3(38f, 52f, 0f);

        public int SideOf(string entityId)
        {
            if (state.TeamCount < 2) return 0;
            int mine = state.MyTeamOf(gameDataStore.userEntityId, gameDataStore.formerEntityId);
            int team = state.TeamOf(entityId);
            if (mine == 0 || team == 0) return 0;
            return team == mine ? 1 : 2;
        }
    }
}
