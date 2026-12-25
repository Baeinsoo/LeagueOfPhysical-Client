using GameFramework;
using MessagePipe;

namespace LOP
{
    /// <summary>PalmTrainingStateToC → PalmClientState.</summary>
    public class PalmStateHandler : MessageHandlerBase
    {
        private readonly PalmClientState state;
        private readonly ISubscriber<PalmTrainingStateToC> subscriber;

        public PalmStateHandler(PalmClientState state, ISubscriber<PalmTrainingStateToC> subscriber)
        {
            this.state = state;
            this.subscriber = subscriber;
        }

        protected override void Subscribe() => Track(subscriber.Subscribe(message => state.Apply(message)));
    }
}
