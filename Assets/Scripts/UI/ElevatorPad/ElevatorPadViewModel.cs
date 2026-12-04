using UnityEngine;

namespace LOP.UI
{
    /// <summary>
    /// 엘리베이터 조작판 판단 — 이동 스틱 + 들기/놓기 버튼. 짐 무게만큼 느리게, 비틀·닫힌 칸 안에서는 선다.
    /// 서버 게이트도 같은 틱에 같은 규칙으로 자르기만 하므로(이중으로 줄지 않는다) 클라는 미리 같은 만큼 줄여 보낸다.
    /// </summary>
    public class ElevatorPadViewModel : System.IDisposable
    {
        private readonly PlayerInputManager input;
        private readonly CameraController cameraController;
        private readonly ElevatorClientState state;
        private readonly IPlayerContext playerContext;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly GameFramework.World.IWorld world;

        public ElevatorPadViewModel(PlayerInputManager input, CameraController cameraController, ElevatorClientState state,
                                    IPlayerContext playerContext, GameFramework.World.EntityRegistry entityRegistry,
                                    GameFramework.World.IWorld world)
        {
            this.input = input;
            this.cameraController = cameraController;
            this.state = state;
            this.playerContext = playerContext;
            this.entityRegistry = entityRegistry;
            this.world = world;
        }

        public static Vector2 MoveFor(Vector2 worldMove, bool locked, int carriedKg)
        {
            if (locked) return Vector2.zero;
            var clamped = LOP.Elevator.ElevatorRules.ClampMove(new System.Numerics.Vector2(worldMove.x, worldMove.y), carriedKg);
            return new Vector2(clamped.X, clamped.Y);
        }

        private string MyId => playerContext.entityId;

        private bool TryGetMyPosition(out System.Numerics.Vector2 position)
        {
            position = default;
            var body = string.IsNullOrEmpty(MyId) ? null : entityRegistry.Get(MyId);
            if (body == null) return false;
            // 서버가 재는 자리는 시뮬 위치라 그려진 몸이 아니라 월드 값을 쓴다.
            var p = GameFramework.World.EntityMotionExtensions.GetPosition(body);
            position = new System.Numerics.Vector2(p.x, p.z);
            return true;
        }

        /// <summary>이번 입력 틱에 서버가 이동을 막는가.</summary>
        public bool MoveLocked
        {
            get
            {
                if (!state.TryGetPlayer(MyId, out var me) || !TryGetMyPosition(out var pos)) return false;
                return LOP.Elevator.ElevatorRules.MoveLocked(me, pos, input.NextInputTick, world.GameplayStartTick);
            }
        }

        public bool Holding => state.TryGetPlayer(MyId, out var me) && me.CarriedBoxId >= 0;

        public string GrabLabel => Holding ? "놓기" : "들기";

        /// <summary>빈손이고 1 m 안에 바닥 짐이 있다(서버 상태 기준).</summary>
        public bool GrabHint
        {
            get
            {
                if (Holding || !TryGetMyPosition(out var pos)) return false;
                foreach (var box in state.State.Boxes)
                {
                    if (box.Held) continue;
                    if (System.Numerics.Vector2.Distance(box.Pos, pos) <= LOP.Elevator.ElevatorConfig.PickupRadius) return true;
                }
                return false;
            }
        }

        public void Move(Vector2 stick)
        {
            var camera = cameraController != null ? cameraController.MainCamera : null;
            var world = camera != null ? DodgePadViewModel.CameraRelative(stick, camera) : Vector2.zero;
            var send = MoveFor(world, MoveLocked, state.CarriedWeight(MyId));
            input.SetMovement(send.x, send.y);
        }

        /// <summary>데스크톱 WASD·화살표. 스틱을 잡고 있지 않을 때만 부른다.</summary>
        public void MoveByKeyboard()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            var dir = Vector2.zero;
            if (keyboard != null)
            {
                if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) dir.y += 1f;
                if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) dir.y -= 1f;
                if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) dir.x += 1f;
                if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) dir.x -= 1f;
            }
            Move(dir == Vector2.zero ? Vector2.zero : dir.normalized);
        }

        public void PressGrab() => input.SetGrab();

        public void Dispose() { }
    }
}
