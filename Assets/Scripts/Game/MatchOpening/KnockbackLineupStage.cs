using UnityEngine;

namespace LOP
{
    /// <summary>넉백 소개 자리 — 경기장 바깥쪽 바닥에서 가운데를 보고 선다. 뒤로 경기장 밖 풍경이 보인다.</summary>
    public sealed class KnockbackLineupStage : IMatchLineupStage
    {
        private readonly KnockbackClientState state;
        private readonly IGameDataStore gameDataStore;
        private readonly CameraController camera;
        private readonly float arenaRadius;

        public KnockbackLineupStage(KnockbackClientState state, IGameDataStore gameDataStore, CameraController camera, KnockbackConfig config)
        {
            arenaRadius = config.ArenaRadius;
            this.camera = camera;
            this.state = state;
            this.gameDataStore = gameDataStore;
        }

        public Camera Camera => camera != null ? camera.MainCamera : null;
        public Vector3 Center => CenterFor(arenaRadius);
        public float FacingYaw => 180f;
        public Vector3 SunAngles => new Vector3(38f, 52f, 0f);

        /// <summary>경기장 크기는 맵마다 다르다 — 바닥 끝 안쪽이면서 가운데 기둥 고리보다 바깥인 자리.</summary>
        public static Vector3 CenterFor(float arenaRadius) => new Vector3(0f, 0f, arenaRadius * 0.725f);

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
