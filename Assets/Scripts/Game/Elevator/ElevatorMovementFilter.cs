using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 입력이 실리는 틱마다 이동을 잠그거나(비틀·닫힌 칸 안·판 밖) 짐 무게만큼 줄인다.
    /// 서버 게이트와 같은 틱·같은 규칙이라, 한 프레임에 틱이 둘 돌아도 서버가 자르는 걸음을 클라가 미리 걷지 않는다.
    /// </summary>
    public sealed class ElevatorMovementFilter : IStartable, System.IDisposable
    {
        private readonly PlayerInputManager input;
        private readonly ElevatorClientState state;
        private readonly IPlayerContext playerContext;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly GameFramework.World.IWorld world;

        public ElevatorMovementFilter(PlayerInputManager input, ElevatorClientState state, IPlayerContext playerContext,
                                      GameFramework.World.EntityRegistry entityRegistry, GameFramework.World.IWorld world)
        {
            this.input = input;
            this.state = state;
            this.playerContext = playerContext;
            this.entityRegistry = entityRegistry;
            this.world = world;
        }

        public void Start() => input.MovementFilter = Filter;

        public void Dispose()
        {
            if (input.MovementFilter == (System.Func<long, Vector2, Vector2>)Filter) input.MovementFilter = null;
        }

        public bool IsLocked(long tick)
        {
            string id = playerContext.entityId;
            if (string.IsNullOrEmpty(id) || !state.TryGetPlayer(id, out var me)) return false;
            var body = entityRegistry.Get(id);
            if (body == null) return false;
            var p = GameFramework.World.EntityMotionExtensions.GetPosition(body);
            return LOP.Elevator.ElevatorRules.MoveLocked(me, new System.Numerics.Vector2(p.x, p.z), tick, world.GameplayStartTick);
        }

        public Vector2 Filter(long tick, Vector2 move)
            => LOP.UI.ElevatorPadViewModel.MoveFor(move, IsLocked(tick), state.CarriedWeight(playerContext.entityId));
    }
}
