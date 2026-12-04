using R3;

namespace LOP
{
    /// <summary>
    /// 서버가 보낸 엘리베이터 판 상태(클라). 클라는 판정하지 않고 읽기만 한다.
    /// 같은 상태가 25틱마다 다시 오므로 판본이 오르지 않은 것은 버린다.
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
        /// <summary>마지막으로 상태가 바뀐 메시지가 실려 온 서버 틱(재전송은 무시하므로 "지금"이 아니다).</summary>
        public long ServerTick { get; private set; }
        public Observable<Unit> Changed => changed;

        public bool Apply(ElevatorStateToC message)
        {
            if (message == null || message.Version <= State.Version) return false;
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
