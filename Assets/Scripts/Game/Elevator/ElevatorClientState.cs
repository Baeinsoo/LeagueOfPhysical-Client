using R3;

namespace LOP
{
    /// <summary>
    /// 서버가 보낸 엘리베이터 판 상태(클라). 클라는 판정하지 않고 읽기만 한다.
    /// 같은 상태가 25틱마다 다시 오므로 판본이 오르지 않은 것은 상태를 다시 쓰지 않고 서버 틱만 갱신한다.
    /// </summary>
    public sealed class ElevatorClientState
    {
        private readonly Subject<Unit> changed = new Subject<Unit>();

        public ElevatorClientState()
        {
            // 첫 메시지(판본 0이어도)를 받아들이게 한 칸 낮게 둔다.
            State = new LOP.Elevator.ElevatorMatchState { Phase = LOP.Elevator.ElevatorPhase.Waiting, Version = -1 };
        }

        public LOP.Elevator.ElevatorMatchState State { get; private set; }
        /// <summary>가장 최근에 받은 메시지(재전송 포함)에 실려 온 서버 틱.</summary>
        public long ServerTick { get; private set; }
        public Observable<Unit> Changed => changed;

        public bool Apply(ElevatorStateToC message)
        {
            if (message == null || message.Version < State.Version) return false;
            if (message.Version == State.Version)
            {
                // 같은 판본의 재전송: 상태는 그대로, 서버 시간만 최신으로(HUD·예측이 낡은 시각을 쓰지 않게).
                if (message.Tick > ServerTick) ServerTick = message.Tick;
                return false;
            }
            State = LOP.Elevator.ElevatorWire.FromWire(message);
            ServerTick = message.Tick;
            changed.OnNext(Unit.Default);
            return true;
        }

        public bool TryGetPlayer(string entityId, out LOP.Elevator.ElevatorPlayer player)
        {
            player = null;
            return !string.IsNullOrEmpty(entityId) && State.Players.TryGetValue(entityId, out player);
        }

        public int CarriedWeight(string entityId) => string.IsNullOrEmpty(entityId) ? 0 : State.CarriedWeight(entityId);
    }
}
