using GameFramework;
using MessagePipe;

namespace LOP
{
    /// <summary>ElevatorStateToC → ElevatorClientState. DodgeStateHandler와 같은 모양이다.</summary>
    public class ElevatorStateHandler : MessageHandlerBase
    {
        private readonly ElevatorClientState state;
        private readonly ISubscriber<ElevatorStateToC> subscriber;

        public ElevatorStateHandler(ElevatorClientState state, ISubscriber<ElevatorStateToC> subscriber)
        {
            this.state = state;
            this.subscriber = subscriber;
        }

        protected override void Subscribe() => Track(subscriber.Subscribe(message => state.Apply(message)));
    }
}
