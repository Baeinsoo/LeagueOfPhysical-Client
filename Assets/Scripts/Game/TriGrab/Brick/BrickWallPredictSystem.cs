using GameFramework.Runner;

namespace LOP
{
    /// <summary>
    /// 틱 끝(End)에 내 몸이 이번 틱에 보낸 쓸기를 읽어 미리 반영하고, 쓸기 큐에서 다음 틱 몫을 내보낸다.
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
            if (playerContext.entityId == null) return;
            var entity = entityRegistry.Get(playerContext.entityId);
            var command = entity?.Get<InputBuffer>()?.Current;
            if (command != null && command.Fire)
            {
                state.PredictSwipe(BrickWallSeats.DirFromYaw(command.AimYaw), tick);
            }
            swipeInput.Release();
        }
    }
}
