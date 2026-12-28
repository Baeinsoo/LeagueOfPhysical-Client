using GameFramework.Runner;

namespace LOP
{
    /// <summary>
    /// 틱 끝(End)에 내 몸이 이번 틱에 보낸 입력을 읽어 미리 반영하고, 입력 큐에서 다음 틱 몫을 내보낸다.
    /// 서버가 그 입력을 처리하는 틱과 같은 틱 번호로 쓰므로 서버 상태가 오면 틱으로 맞춰진다.
    /// </summary>
    public class BrickWallPredictSystem : ITickSystem
    {
        private readonly BrickWallClientState state;
        private readonly BrickWallSwipeInput swipeInput;
        private readonly IPlayerContext playerContext;
        private readonly GameFramework.World.EntityRegistry entityRegistry;

        public BrickWallPredictSystem(BrickWallClientState state, BrickWallSwipeInput swipeInput,
            IPlayerContext playerContext, GameFramework.World.EntityRegistry entityRegistry)
        {
            this.state = state;
            this.swipeInput = swipeInput;
            this.playerContext = playerContext;
            this.entityRegistry = entityRegistry;
        }

        public void Tick(long tick, float deltaTime)
        {
            if (state.ShouldWarnNoState(tick))
            {
                UnityEngine.Debug.LogError("[BrickWall] 출발한 지 5초가 지나도록 BrickWallStateToC를 못 받았다 — 서버 맵이 24(장독 와장창)가 아닌 듯하다(서버 ConfigureRoomComponent 픽스처의 mapId·gameModeId 확인)");
            }
            if (playerContext.entityId == null) return;
            var entity = entityRegistry.Get(playerContext.entityId);
            var command = entity?.Get<InputBuffer>()?.Current;
            if (command != null && command.Fire)
            {
                state.PredictSwipe(LOP.TriGrab.Brick.BrickAim.DirOf(command.AimYaw), tick, LOP.TriGrab.Brick.BrickAim.QuestionOf(command.AimYaw));
            }
            swipeInput.Release();
        }
    }
}
