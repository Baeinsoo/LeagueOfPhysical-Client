using GameFramework;
using MessagePipe;

namespace LOP
{
    /// <summary>BrickWallStateToC → BrickWallClientState. TriGrabStateHandler와 같은 모양이다.</summary>
    public class BrickWallStateHandler : MessageHandlerBase
    {
        private readonly BrickWallClientState state;
        private readonly ISubscriber<BrickWallStateToC> subscriber;

        public BrickWallStateHandler(BrickWallClientState state, ISubscriber<BrickWallStateToC> subscriber)
        {
            this.state = state;
            this.subscriber = subscriber;
        }

        protected override void Subscribe() => Track(subscriber.Subscribe(message => state.Apply(message)));
    }
}
