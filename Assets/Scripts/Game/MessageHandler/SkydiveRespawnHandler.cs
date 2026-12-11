using GameFramework;
using MessagePipe;
using R3;

namespace LOP
{
    /// <summary>
    /// 서버가 알려 주는 "저장 지점으로 되돌려졌다" 사건 중 내 몸 것만 내보낸다.
    /// 내 몸 판별은 몸이 사라져도 남는 userEntityId로 한다.
    /// </summary>
    public class SkydiveRespawnHandler : MessageHandlerBase
    {
        private readonly IGameDataStore gameDataStore;
        private readonly ISubscriber<WorldEventBatchToC> batchSubscriber;
        private readonly Subject<SkydiveRespawnCause> respawned = new();

        public Observable<SkydiveRespawnCause> Respawned => respawned;

        public SkydiveRespawnHandler(IGameDataStore gameDataStore, ISubscriber<WorldEventBatchToC> batchSubscriber)
        {
            this.gameDataStore = gameDataStore;
            this.batchSubscriber = batchSubscriber;
        }

        protected override void Subscribe() => Track(batchSubscriber.Subscribe(OnWorldEventBatchToC));

        public override void Dispose()
        {
            base.Dispose();
            respawned.Dispose();
        }

        private void OnWorldEventBatchToC(WorldEventBatchToC msg)
        {
            foreach (var rec in msg.Events)
            {
                if (rec.EventCase != WorldEventToC.EventOneofCase.SkydiveRespawn)
                {
                    continue;
                }
                var e = (SkydiveRespawnEvent)WorldEventWire.FromWire(rec);
                if (e.entityId == gameDataStore.userEntityId)
                {
                    respawned.OnNext(e.cause);
                }
            }
        }
    }
}
