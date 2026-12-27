using System;
using System.Collections.Generic;
using GameFramework;
using MessagePipe;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 연출 사건의 원천(spec §5.2). 서버가 확정해 보낸 메시지·상태와 내 예측 탄에서 사건을 뽑아 <see cref="Fx"/>로 한 번씩만 낸다.
    /// 내 몸은 예측·되감기로 같은 탄·같은 상태를 여러 번 지나므로, 사건마다 열쇠를 두고 한 번 낸 열쇠는 판이 끝날 때까지 기억한다.
    /// 첫 상태(재접속·판 중간 입장)에 이미 있던 것은 "본 것"으로만 적고 연출하지 않는다.
    /// 누가 줍고 깼는지·어느 쪽으로 밀렸는지는 서버 사건이 말한 그대로만 쓴다 — 가까운 몸이나 몸 위치로 짐작하지 않는다.
    /// </summary>
    public sealed class KnockbackFxSource : ITickable, IDisposable
    {
        public const int BigDamagePercent = 72;
        //  예측 필살기와 서버 필살기는 시작 틱이 몇 틱 어긋날 수 있다 — 한 사람의 필살기는 이 틱 안에서 하나로 본다.
        public const long SuperEpisodeSlackTicks = 25;

        public event Action<KnockbackFx> Fx;
        /// <summary>서버가 알린 방패 막음(막은 몸). 내 예측 막음과 겹쳐도 매번 낸다 — 보호막이 "서버가 확인했다"를 알게.</summary>
        public event Action<string> ServerShieldBlocked;

        private readonly KnockbackClientState state;
        private readonly GameFramework.World.EntityRegistry registry;
        private readonly Func<string> myId;
        private readonly Func<long> tick;
        private readonly Func<bool> clockReady;
        private readonly Func<IReadOnlyList<KnockbackShot>> shots;
        private readonly Action<List<(string blockerId, KnockbackShot shot, Vector2 direction)>> collectPredictedBlocks;
        private readonly List<(string blockerId, KnockbackShot shot, Vector2 direction)> predictedBlocks = new List<(string, KnockbackShot, Vector2)>();
        private IDisposable subscription;

        private readonly HashSet<(KnockbackFxKind, string, long, string)> fired = new HashSet<(KnockbackFxKind, string, long, string)>();
        private readonly int damagePerHit;
        private bool seeded;
        private readonly HashSet<int> seenItems = new HashSet<int>();
        private readonly Dictionary<string, (long start, long slam, bool slammed)> superEpisode = new Dictionary<string, (long, long, bool)>();
        private KnockbackCrateInfo? crate;
        private bool crateLanded;
        private int zoneCount;

        [Inject]
        public KnockbackFxSource(KnockbackWorld world, KnockbackClientState state, GameFramework.World.EntityRegistry registry,
                                 IPlayerContext player, GameFramework.Runner.IRunner runner, ISubscriber<WorldEventBatchToC> batches,
                                 KnockbackConfig config)
            : this(state, registry, () => player.entityId, () => runner.tickUpdater.tick, () => world.Shots.Shots,
                   world.CollectPredictedShieldBlocks, config.DamagePerHit, () => runner.tickUpdater != null)
        {
            subscription = batches.Subscribe(OnBatch);
        }

        internal KnockbackFxSource(KnockbackClientState state, GameFramework.World.EntityRegistry registry, Func<string> myId,
                                   Func<long> tick, Func<IReadOnlyList<KnockbackShot>> shots,
                                   Action<List<(string blockerId, KnockbackShot shot, Vector2 direction)>> collectPredictedBlocks = null,
                                   int damagePerHit = 0, Func<bool> clockReady = null)
        {
            this.collectPredictedBlocks = collectPredictedBlocks;
            this.clockReady = clockReady ?? (() => true);
            this.damagePerHit = damagePerHit;
            this.state = state;
            this.registry = registry;
            this.myId = myId;
            this.tick = tick;
            this.shots = shots;
            state.Changed += OnStateChanged;
        }

        public void Dispose()
        {
            state.Changed -= OnStateChanged;
            subscription?.Dispose();
            subscription = null;
        }

        private void OnBatch(WorldEventBatchToC msg)
        {
            foreach (var rec in msg.Events)
            {
                switch (rec.EventCase)
                {
                    case WorldEventToC.EventOneofCase.KnockbackHit:
                        OnHit(rec.KnockbackHit.ShooterId, rec.KnockbackHit.FireTick, rec.KnockbackHit.VictimId,
                              new Vector2(rec.KnockbackHit.DirX, rec.KnockbackHit.DirZ));
                        break;
                    case WorldEventToC.EventOneofCase.KnockbackPickup:
                    {
                        var e = (KnockbackPickupEvent)WorldEventWire.FromWire(rec);
                        OnPickup(e.actorId, e.source, e.itemKind, e.position, e.id, e.toGauge, e.gaugeGain);
                        break;
                    }
                    case WorldEventToC.EventOneofCase.KnockbackShot:
                    {
                        var e = (KnockbackShotFiredEvent)WorldEventWire.FromWire(rec);
                        OnRemoteShot(e.shooterId, e.fireTick, e.origin, e.direction, e.isBomb, e.pressedTick);
                        break;
                    }
                    case WorldEventToC.EventOneofCase.KnockbackShieldBlock:
                    {
                        var e = (KnockbackShieldBlockEvent)WorldEventWire.FromWire(rec);
                        ServerShieldBlocked?.Invoke(e.blockerId);
                        OnShieldBlock(e.blockerId, e.shooterId, e.fireTick, e.lane, e.direction, e.super);
                        break;
                    }
                    case WorldEventToC.EventOneofCase.KnockbackBlast:
                    {
                        var e = (KnockbackBlastEvent)WorldEventWire.FromWire(rec);
                        OnBlast(e.shooterId, e.tick, e.position);
                        break;
                    }
                }
            }
        }

        private bool First(KnockbackFxKind kind, string a, long b = 0, string c = null) => fired.Add((kind, a, b, c));

        private void Emit(in KnockbackFx fx) => Fx?.Invoke(fx);

        internal void OnHit(string shooterId, long fireTick, string victimId, Vector2 direction)
        {
            if (!First(KnockbackFxKind.Hit, shooterId, fireTick, victimId)) return;
            string me = myId();
            bool mine = shooterId == me;
            bool big = mine && state.DamageOf(victimId) >= BigDamagePercent;
            Emit(new KnockbackFx(KnockbackFxKind.Hit, PositionOf(victimId), shooterId, victimId, mine, victimId == me, big,
                                 direction: direction, fireTick: fireTick, amount: damagePerHit));
        }

        internal void OnPickup(string actorId, KnockbackPickupSource source, int itemKind, Vector2 position, int id, bool toGauge = false, int gaugeGain = 0)
        {
            var kind = source == KnockbackPickupSource.Capsule ? KnockbackFxKind.CapsuleBroken
                : source == KnockbackPickupSource.Crate ? KnockbackFxKind.CratePicked
                : toGauge ? KnockbackFxKind.ItemToGauge : KnockbackFxKind.ItemPicked;
            if (!First(kind, null, id)) return;
            bool mine = !string.IsNullOrEmpty(actorId) && actorId == myId();
            Emit(new KnockbackFx(kind, new Vector3(position.x, 0f, position.y), actorId, mine: mine, itemKind: itemKind, amount: gaugeGain, itemId: id));
        }

        //  서버 사건과 내 예측이 같은 쏨(쏜 사람·쏜 틱, 필살기면 시작 틱)을 가리키면 한 번만 낸다. 갈래는 보지 않는다 —
        //  방패는 한 산탄에 한 번만 막고, 내 예측이 고른 갈래와 서버가 고른 갈래가 다를 수 있다.
        internal void OnShieldBlock(string blockerId, string shooterId, long fireTick, int lane, Vector2 direction, bool super = false)
        {
            if (!First(KnockbackFxKind.ShieldBlocked, blockerId, fireTick, (super ? "super/" : "shot/") + shooterId)) return;
            string me = myId();
            Emit(new KnockbackFx(KnockbackFxKind.ShieldBlocked, PositionOf(blockerId), shooterId, blockerId, mine: shooterId == me,
                                 aboutMe: blockerId == me, direction: direction, fireTick: fireTick));
        }

        internal void OnRemoteShot(string shooterId, long fireTick, Vector2 origin, Vector2 direction, bool bomb, long pressedTick = 0)
        {
            if (shooterId == myId())
            {
                //  늦게 받아 준 내 쏨: 누른 순간에 이미 소리·동작을 냈으면 옮겨진 탄으로 또 내지 않는다.
                if (pressedTick != 0 && fired.Contains((KnockbackFxKind.ShotFired, shooterId, pressedTick, null)))
                {
                    fired.Add((KnockbackFxKind.ShotFired, shooterId, fireTick, null));
                }
                //  내 쏨의 소리·불꽃은 예측 때 났다. 서버가 받아 줬다는 사실만 기록용으로 낸다.
                if (First(KnockbackFxKind.ShotConfirmed, shooterId, fireTick))
                {
                    Emit(new KnockbackFx(KnockbackFxKind.ShotConfirmed, ShotPosition(shooterId, origin), shooterId, mine: true, fireTick: fireTick));
                }
                return;
            }
            if (!First(KnockbackFxKind.ShotFired, shooterId, fireTick)) return;
            Emit(new KnockbackFx(KnockbackFxKind.ShotFired, ShotPosition(shooterId, origin), shooterId, bomb: bomb, direction: direction, fireTick: fireTick));
        }

        internal void OnBlast(string shooterId, long blastTick, Vector2 position)
        {
            if (!First(KnockbackFxKind.Blast, shooterId, blastTick)) return;
            Emit(new KnockbackFx(KnockbackFxKind.Blast, new Vector3(position.x, 0f, position.y), shooterId, mine: shooterId == myId()));
        }

        public void Tick()
        {
            //  방을 나갈 때 러너가 먼저 정리되고, 그 뒤에도 몇 프레임 더 불린다.
            if (!clockReady()) return;

            long now = tick();
            string me = myId();

            var list = shots();
            if (list != null && !string.IsNullOrEmpty(me))
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var s = list[i];
                    if (s.ShooterId != me || !First(KnockbackFxKind.ShotFired, me, s.FireTick)) continue;
                    Emit(new KnockbackFx(KnockbackFxKind.ShotFired, ShotPosition(me, s.Origin), me, mine: true, bomb: s.IsBomb, direction: s.Direction, fireTick: s.FireTick));
                }
            }

            if (collectPredictedBlocks != null)
            {
                collectPredictedBlocks(predictedBlocks);
                foreach (var (blockerId, shot, direction) in predictedBlocks)
                {
                    OnShieldBlock(blockerId, shot.ShooterId, shot.FireTick, shot.Lane, direction);
                }
            }

            if (!seeded) return;

            ScanSupers(now, me);

            if (crate is KnockbackCrateInfo c && !crateLanded && now >= c.LandTick)
            {
                crateLanded = true;
                if (First(KnockbackFxKind.CrateLanded, null, c.Id))
                {
                    Emit(new KnockbackFx(KnockbackFxKind.CrateLanded, new Vector3(c.Position.x, 0f, c.Position.y)));
                }
            }

        }

        private void ScanSupers(long now, string me)
        {
            //  한 사람의 필살기는 "한 판"(episode)으로 센다: 예측(누른 틱)과 서버(받은 틱)가 몇 틱 어긋나도 같은 것.
            foreach (var kv in state.Supers)
            {
                var s = kv.Value;
                var pos = new Vector3(s.Position.x, 0f, s.Position.y);
                bool mine = s.UserId == me;
                bool known = superEpisode.TryGetValue(s.UserId, out var ep) && SameSuper(ep.start, ep.slam, s.StartTick);
                if (!known)
                {
                    ep = (s.StartTick, s.SlamTick, false);
                    Emit(new KnockbackFx(KnockbackFxKind.SuperWindup, pos, s.UserId, mine: mine));
                }
                if (!ep.slammed && now >= s.SlamTick)
                {
                    ep.slammed = true;
                    Emit(new KnockbackFx(KnockbackFxKind.SuperSlam, pos, s.UserId, mine: mine));
                }
                superEpisode[s.UserId] = ep;
            }
        }

        /// <summary>같은 사람의 두 필살기 시작 틱이 한 번의 필살기인가 — 내려치기 전에 시작한 것만 같은 것(내려친 뒤 시작했으면 새 필살기).</summary>
        public static bool SameSuper(long knownStart, long knownSlam, long start)
            => start < knownSlam && start >= knownStart - SuperEpisodeSlackTicks;

        private void OnStateChanged()
        {
            if (!clockReady()) return;

            long now = tick();
            if (!seeded)
            {
                seeded = true;
                crate = state.Crate;
                crateLanded = crate is KnockbackCrateInfo c0 && now >= c0.LandTick;
                //  이미 내려앉은 상자만 "본 것" — 떨어지던 중이면 착지를 보여 준다.
                if (crate is KnockbackCrateInfo c1 && crateLanded) fired.Add((KnockbackFxKind.CrateLanded, null, c1.Id, null));
                foreach (var it in state.Items) seenItems.Add(it.Id);
                zoneCount = state.ZoneStages.Count;
                return;
            }

            //  상자: 새 상자면 착지를 기다린다. 누가 주웠는지는 줍기 사건(OnPickup)이 말한다.
            var next = state.Crate;
            if (next is KnockbackCrateInfo n && (crate == null || crate.Value.Id != n.Id))
            {
                crateLanded = false;
                if (First(KnockbackFxKind.CrateAnnounced, null, n.Id))
                {
                    Emit(new KnockbackFx(KnockbackFxKind.CrateAnnounced, new Vector3(n.Position.x, 0f, n.Position.y)));
                }
            }
            crate = next;

            //  아이템: 새로 생긴 것만 떨어짐으로. 사라짐(주움·만료)은 연출하지 않는다 — 주움은 줍기 사건이 말한다.
            foreach (var it in state.Items)
            {
                if (!seenItems.Add(it.Id)) continue;
                if (First(KnockbackFxKind.ItemDropped, null, it.Id))
                {
                    Emit(new KnockbackFx(KnockbackFxKind.ItemDropped, new Vector3(it.Position.x, 0f, it.Position.y), itemKind: (int)it.Kind));
                }
            }

            var stages = state.ZoneStages;
            for (int i = zoneCount; i < stages.Count; i++)
            {
                bool last = stages[i].toRadius <= 0.01f;
                Emit(new KnockbackFx(KnockbackFxKind.ZoneRevealed, new Vector3(stages[i].toCenter.x, 0f, stages[i].toCenter.y), lastZone: last));
            }
            zoneCount = Mathf.Max(zoneCount, stages.Count);
        }

        private Vector3 ShotPosition(string shooterId, Vector2 origin)
        {
            var p = PositionOf(shooterId);
            return new Vector3(origin.x, p.y + 1f, origin.y);
        }

        private Vector3 PositionOf(string id)
        {
            var t = id != null && registry.TryGet(id, out var e) ? e.Get<GameFramework.World.Transform>() : null;
            return t == null ? Vector3.zero : new Vector3(t.Position.X, t.Position.Y, t.Position.Z);
        }
    }
}
