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
    /// </summary>
    public sealed class KnockbackFxSource : ITickable, IDisposable
    {
        public const int BigDamagePercent = 72;
        //  주인을 정할 때 이보다 멀면 "누가 주웠는지 모름"(사라짐)으로 본다.
        public const float PickRadius = 3f;
        //  1UP이 다시 참이 됐다 꺼지는(되감기) 흔들림을 한 번으로 — 같은 몸은 3초 안에 두 번 안 낸다.
        public const long OneUpCooldownTicks = 150;

        public event Action<KnockbackFx> Fx;

        private readonly KnockbackClientState state;
        private readonly GameFramework.World.EntityRegistry registry;
        private readonly Func<string> myId;
        private readonly Func<long> tick;
        private readonly Func<IReadOnlyList<KnockbackShot>> shots;
        private readonly Func<IReadOnlyList<KnockbackCapsules.Capsule>> capsules;
        private IDisposable subscription;

        private readonly HashSet<(KnockbackFxKind, string, long, string)> fired = new HashSet<(KnockbackFxKind, string, long, string)>();
        private bool seeded;
        private bool capsulesSeeded;
        private readonly HashSet<int> brokenCapsules = new HashSet<int>();
        private readonly Dictionary<int, KnockbackItemInfo> items = new Dictionary<int, KnockbackItemInfo>();
        private readonly List<int> scratch = new List<int>();
        private KnockbackCrateInfo? crate;
        private bool crateLanded;
        private int zoneCount;
        private readonly Dictionary<string, bool> oneUp = new Dictionary<string, bool>();
        private readonly Dictionary<string, long> oneUpFiredAt = new Dictionary<string, long>();

        [Inject]
        public KnockbackFxSource(KnockbackWorld world, KnockbackClientState state, GameFramework.World.EntityRegistry registry,
                                 IPlayerContext player, GameFramework.Runner.IRunner runner, ISubscriber<WorldEventBatchToC> batches)
            : this(state, registry, () => player.entityId, () => runner.tickUpdater.tick,
                   () => world.Shots.Shots, () => world.Capsules.All)
        {
            subscription = batches.Subscribe(OnBatch);
        }

        internal KnockbackFxSource(KnockbackClientState state, GameFramework.World.EntityRegistry registry, Func<string> myId,
                                   Func<long> tick, Func<IReadOnlyList<KnockbackShot>> shots,
                                   Func<IReadOnlyList<KnockbackCapsules.Capsule>> capsules)
        {
            this.state = state;
            this.registry = registry;
            this.myId = myId;
            this.tick = tick;
            this.shots = shots;
            this.capsules = capsules;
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
                        OnHit(rec.KnockbackHit.ShooterId, rec.KnockbackHit.FireTick, rec.KnockbackHit.VictimId);
                        break;
                    case WorldEventToC.EventOneofCase.KnockbackShot:
                    {
                        var e = (KnockbackShotFiredEvent)WorldEventWire.FromWire(rec);
                        OnRemoteShot(e.shooterId, e.fireTick, e.origin, e.direction, e.isBomb);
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

        internal void OnHit(string shooterId, long fireTick, string victimId)
        {
            if (!First(KnockbackFxKind.Hit, shooterId, fireTick, victimId)) return;
            string me = myId();
            bool mine = shooterId == me;
            bool big = mine && state.DamageOf(victimId) >= BigDamagePercent;
            var at = PositionOf(victimId);
            var from = PositionOf(shooterId);
            //  불꽃이 날아간 쪽으로 쏠린다(시안은 탄 방향 — 쏜 몸 → 맞은 몸으로 대신한다).
            var dir = new Vector2(at.x - from.x, at.z - from.z);
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector2.zero;
            Emit(new KnockbackFx(KnockbackFxKind.Hit, at, shooterId, victimId, mine, victimId == me, big, direction: dir, fireTick: fireTick));
        }

        internal void OnRemoteShot(string shooterId, long fireTick, Vector2 origin, Vector2 direction, bool bomb)
        {
            if (shooterId == myId()) return;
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

            if (!seeded) return;

            ScanCapsules();
            ScanSupers(now, me);

            if (crate is KnockbackCrateInfo c && !crateLanded && now >= c.LandTick)
            {
                crateLanded = true;
                if (First(KnockbackFxKind.CrateLanded, null, c.Id))
                {
                    Emit(new KnockbackFx(KnockbackFxKind.CrateLanded, new Vector3(c.Position.x, 0f, c.Position.y)));
                }
            }

            ScanOneUp(now);
        }

        private void ScanCapsules()
        {
            var all = capsules();
            if (all == null) return;
            for (int i = 0; i < all.Count; i++)
            {
                var cap = all[i];
                if (cap.BrokenTick == KnockbackCapsules.Unbroken || !brokenCapsules.Add(cap.Id)) continue;
                if (!capsulesSeeded) continue;
                var pos = new Vector3(cap.Position.x, 0f, cap.Position.y);
                string breaker = NearestAlive(cap.Position);
                Emit(new KnockbackFx(KnockbackFxKind.CapsuleBroken, pos, breaker, mine: breaker != null && breaker == myId()));
            }
            capsulesSeeded = true;
        }

        private void ScanSupers(long now, string me)
        {
            foreach (var kv in state.Supers)
            {
                var s = kv.Value;
                var pos = new Vector3(s.Position.x, 0f, s.Position.y);
                bool mine = s.UserId == me;
                if (First(KnockbackFxKind.SuperWindup, s.UserId, s.StartTick))
                {
                    Emit(new KnockbackFx(KnockbackFxKind.SuperWindup, pos, s.UserId, mine: mine));
                }
                if (now >= s.SlamTick && First(KnockbackFxKind.SuperSlam, s.UserId, s.StartTick))
                {
                    Emit(new KnockbackFx(KnockbackFxKind.SuperSlam, pos, s.UserId, mine: mine));
                }
            }
        }

        private void ScanOneUp(long now)
        {
            foreach (var e in registry.All)
            {
                var loadout = e.Get<KnockbackLoadout>();
                if (loadout == null) continue;
                bool had = oneUp.TryGetValue(e.Id, out var prev) && prev;
                oneUp[e.Id] = loadout.OneUp;
                if (!had || loadout.OneUp || state.IsEliminated(e.Id)) continue;
                if (oneUpFiredAt.TryGetValue(e.Id, out var at) && now - at < OneUpCooldownTicks) continue;
                oneUpFiredAt[e.Id] = now;
                Emit(new KnockbackFx(KnockbackFxKind.OneUpUsed, PositionOf(e.Id), e.Id, mine: e.Id == myId()));
            }
        }

        private void OnStateChanged()
        {
            long now = tick();
            if (!seeded)
            {
                seeded = true;
                crate = state.Crate;
                crateLanded = crate is KnockbackCrateInfo c0 && now >= c0.LandTick;
                if (crate is KnockbackCrateInfo c1) fired.Add((KnockbackFxKind.CrateLanded, null, c1.Id, null));
                foreach (var it in state.Items) items[it.Id] = it;
                zoneCount = state.ZoneStages.Count;
                return;
            }

            //  상자: 새 상자면 착지를 기다리고, 내려앉은 상자가 사라지면 누가 주운 것이다.
            var next = state.Crate;
            if (crate is KnockbackCrateInfo prev && (next == null || next.Value.Id != prev.Id) && crateLanded)
            {
                string picker = NearestAlive(prev.Position);
                if (picker != null && First(KnockbackFxKind.CratePicked, null, prev.Id))
                {
                    Emit(new KnockbackFx(KnockbackFxKind.CratePicked, new Vector3(prev.Position.x, 0f, prev.Position.y), picker,
                                         mine: picker == myId(), itemKind: (int)KnockbackItemKind.Bomb));
                }
            }
            if (next is KnockbackCrateInfo n && (crate == null || crate.Value.Id != n.Id))
            {
                crateLanded = false;
                if (First(KnockbackFxKind.CrateAnnounced, null, n.Id))
                {
                    Emit(new KnockbackFx(KnockbackFxKind.CrateAnnounced, new Vector3(n.Position.x, 0f, n.Position.y)));
                }
            }
            crate = next;

            //  아이템: 생기면 떨어짐, 만료 전에 사라지면 가장 가까운 몸이 주운 것.
            scratch.Clear();
            foreach (var id in items.Keys) scratch.Add(id);
            foreach (var id in scratch)
            {
                bool still = false;
                foreach (var it in state.Items) if (it.Id == id) { still = true; break; }
                if (still) continue;
                var gone = items[id];
                items.Remove(id);
                if (now >= gone.ExpireTick) continue;
                string picker = NearestAlive(gone.Position);
                if (picker == null || !First(KnockbackFxKind.ItemPicked, null, id)) continue;
                Emit(new KnockbackFx(KnockbackFxKind.ItemPicked, new Vector3(gone.Position.x, 0f, gone.Position.y), picker,
                                     mine: picker == myId(), itemKind: (int)gone.Kind));
            }
            foreach (var it in state.Items)
            {
                if (items.ContainsKey(it.Id)) continue;
                items[it.Id] = it;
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

        private string NearestAlive(Vector2 at)
        {
            string best = null;
            float bestSq = PickRadius * PickRadius;
            foreach (var e in registry.All)
            {
                if (e.Get<KnockbackLoadout>() == null && e.Get<KnockbackGun>() == null) continue;
                if (state.IsEliminated(e.Id)) continue;
                var t = e.Get<GameFramework.World.Transform>();
                if (t == null) continue;
                float dx = t.Position.X - at.x, dz = t.Position.Z - at.y;
                float sq = dx * dx + dz * dz;
                if (sq <= bestSq)
                {
                    bestSq = sq;
                    best = e.Id;
                }
            }
            return best;
        }
    }
}
