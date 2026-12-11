using System;
using System.Collections.Generic;
using GameFramework;
using MessagePipe;
using NUnit.Framework;
using R3;

namespace LOP.Tests
{
    public class SkydiveRespawnHandlerTests
    {
        private sealed class FakeStore : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; }
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private sealed class FakeSubscriber : ISubscriber<WorldEventBatchToC>
        {
            public IMessageHandler<WorldEventBatchToC> Handler;
            public IDisposable Subscribe(IMessageHandler<WorldEventBatchToC> handler, params MessageHandlerFilter<WorldEventBatchToC>[] filters)
            {
                Handler = handler;
                return new Empty();
            }
            private sealed class Empty : IDisposable { public void Dispose() { } }
        }

        private static WorldEventBatchToC Batch(string entityId, SkydiveRespawnCause cause)
        {
            var batch = new WorldEventBatchToC { Tick = 10 };
            batch.Events.Add(WorldEventWire.ToWire(new SkydiveRespawnEvent(entityId, cause, 2)));
            return batch;
        }

        private static (SkydiveRespawnHandler handler, FakeSubscriber sub, List<SkydiveRespawnCause> got) Make()
        {
            var sub = new FakeSubscriber();
            var handler = new SkydiveRespawnHandler(new FakeStore { userEntityId = "me" }, sub);
            ((VContainer.Unity.IInitializable)handler).Initialize();
            var got = new List<SkydiveRespawnCause>();
            handler.Respawned.Subscribe(got.Add);
            return (handler, sub, got);
        }

        [Test]
        public void MyRespawn_Emits()
        {
            var (_, sub, got) = Make();
            sub.Handler.Handle(Batch("me", SkydiveRespawnCause.Door));
            Assert.AreEqual(new[] { SkydiveRespawnCause.Door }, got);
        }

        [Test]
        public void OthersRespawn_Ignored()
        {
            var (_, sub, got) = Make();
            sub.Handler.Handle(Batch("other", SkydiveRespawnCause.Laser));
            Assert.IsEmpty(got);
            sub.Handler.Handle(Batch("me", SkydiveRespawnCause.Laser));
            Assert.AreEqual(1, got.Count);
        }
    }
}
