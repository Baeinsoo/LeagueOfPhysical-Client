using GameFramework;
using MessagePipe;

namespace LOP
{
    /// <summary>
    /// 서버 WorldEventBatchToC에서 넉백 탄 사건을 월드에 반영한다.
    /// 남의 발사는 목록에 넣고(내 발은 이미 예측으로 있어 거르되, 서버가 늦게 받아 쏜 것은 그 자리로 옮긴다), 맞음은 내 탄이든 남의 탄이든 지운다 —
    /// 서버가 맞았다고 확정했으니 내 화면에서도 탄이 사라져야 한다.
    /// 남의 탄이 이미 지나간 틱에 내 몸을 맞혔어야 했으면 그 틱으로 되감아 다시 계산하게 한다(§3.3.2).
    /// </summary>
    public class KnockbackRemoteShotHandler : MessageHandlerBase
    {
        private readonly KnockbackWorld world;
        private readonly IPlayerContext playerContext;
        private readonly ISubscriber<WorldEventBatchToC> batchSubscriber;
        private readonly Reconciler reconciler;
        private readonly KnockbackClientState state;

        public KnockbackRemoteShotHandler(KnockbackWorld world, KnockbackClientState state, IPlayerContext playerContext,
                                          ISubscriber<WorldEventBatchToC> batchSubscriber, Reconciler reconciler)
        {
            this.world = world;
            this.playerContext = playerContext;
            this.batchSubscriber = batchSubscriber;
            this.reconciler = reconciler;
            this.state = state;
        }

        /// <summary>서버가 방패로 막은 탄을 장부에서 뺀다(맞음 사건은 오지 않는다). 필살기 막음엔 뺄 탄이 없다.</summary>
        public static void ApplyShieldBlock(KnockbackWorld world, KnockbackShieldBlockEvent block, string myId)
        {
            if (block.super)
            {
                return;
            }
            world.RemoveShot(block.shooterId, block.fireTick, block.lane, hitOwnBody: block.blockerId == myId);
        }

        protected override void Subscribe() => Track(batchSubscriber.Subscribe(OnWorldEventBatchToC));

        private void OnWorldEventBatchToC(WorldEventBatchToC msg)
        {
            foreach (var rec in msg.Events)
            {
                switch (rec.EventCase)
                {
                    case WorldEventToC.EventOneofCase.KnockbackShot:
                    {
                        var fired = (KnockbackShotFiredEvent)WorldEventWire.FromWire(rec);
                        var shot = new KnockbackShot(fired.shooterId, fired.fireTick, fired.origin, fired.direction, fired.isBomb, fired.range, fired.lane, fired.glove);
                        if (fired.shooterId == playerContext.entityId)
                        {
                            if (fired.pressedTick != 0)
                            {
                                world.ReplaceOwnShot(shot, fired.pressedTick);
                            }
                            break;
                        }
                        world.IngestRemoteShot(shot,
                                               reconciler.ConfirmedTick, out long? replayFrom);
                        if (replayFrom is long from)
                        {
                            reconciler.RequestReplayFrom(from);
                        }
                        break;
                    }
                    case WorldEventToC.EventOneofCase.KnockbackSuper:
                        state.OnSuper(rec.KnockbackSuper);
                        break;
                    case WorldEventToC.EventOneofCase.KnockbackShieldBlock:
                        ApplyShieldBlock(world, (KnockbackShieldBlockEvent)WorldEventWire.FromWire(rec), playerContext.entityId);
                        break;
                    case WorldEventToC.EventOneofCase.KnockbackHit:
                        //  내 몸이 맞았다는 확인이면 예측 기록을 남긴다 — 맞기 전으로 되감는 재생이 같은 맞음을 다시 넣게.
                        world.RemoveShot(rec.KnockbackHit.ShooterId, rec.KnockbackHit.FireTick, rec.KnockbackHit.Lane,
                                         hitOwnBody: rec.KnockbackHit.VictimId == playerContext.entityId);
                        break;
                }
            }
        }
    }
}
