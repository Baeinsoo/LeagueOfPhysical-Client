using System;
using NUnit.Framework;

namespace LOP.Tests
{
    public class ElevatorHandlerTests
    {
        private sealed class FakeSubscriber<T> : MessagePipe.ISubscriber<T>
        {
            public MessagePipe.IMessageHandler<T> Handler;
            public IDisposable Subscribe(MessagePipe.IMessageHandler<T> handler, params MessagePipe.MessageHandlerFilter<T>[] filters)
            {
                Handler = handler;
                return new Noop();
            }
            private sealed class Noop : IDisposable { public void Dispose() { } }
        }

        [Test]
        public void StateHandler_AppliesPublishedMessage()
        {
            var state = new ElevatorClientState();
            var sub = new FakeSubscriber<ElevatorStateToC>();
            var handler = new ElevatorStateHandler(state, sub);
            ((VContainer.Unity.IInitializable)handler).Initialize();

            Assert.IsNotNull(sub.Handler, "구독을 걸었다");
            sub.Handler.Handle(new ElevatorStateToC { Version = 3, Phase = 1, Capacity = 10, Tick = 77 });
            Assert.AreEqual(10, state.State.Capacity);
            Assert.AreEqual(77, state.ServerTick);
        }

        private sealed class FakeInnerCreator : ICharacterCreator
        {
            private readonly GameFramework.World.EntityRegistry registry;
            public FakeInnerCreator(GameFramework.World.EntityRegistry registry) { this.registry = registry; }
            public void Create(CharacterCreationData data)
                => registry.Add(new GameFramework.World.Entity(data.entityId));
        }

        [Test]
        public void CharacterCreator_SetsElevatorMoveSpeed()
        {
            var registry = new GameFramework.World.EntityRegistry();
            var creator = new ElevatorCharacterCreator(new FakeInnerCreator(registry), registry);
            creator.Create(new CharacterCreationData { entityId = "p1" });

            var stats = registry.Get("p1").Get<GameFramework.World.Stats>();
            Assert.IsNotNull(stats);
            Assert.AreEqual(4.8f, stats.BaseStats[(int)GameFramework.World.EntityStatType.MoveSpeed], 1e-4f);
        }
    }
}
