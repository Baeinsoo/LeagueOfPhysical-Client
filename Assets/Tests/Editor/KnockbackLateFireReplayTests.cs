using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>
    /// 늦은 발사의 쏜 사람 쪽(spec 2026-12-27 §3). 서버 월드와 클라 월드를 같이 굴려, 끊김이 있는 동안
    /// 내 화면의 장갑이 하나로 이어지는지·거절되면 바로 사라지는지 본다.
    /// 클라는 서버보다 <see cref="Lead"/>틱 앞서 돌고, 스냅·사건은 <see cref="SnapDelay"/>틱 뒤에 온다.
    /// </summary>
    public class KnockbackLateFireReplayTests
    {
        const float Dt = 0.02f;
        const long Lead = 3;
        const long SnapDelay = 2;
        const long Press = 100;

        static readonly KnockbackConfig C = new KnockbackConfig(120f, 6.2f, 14f, 17f, 1.5f, 0f, 5f, 11f,
            17f, 13f, 0.28f, 0.6f, 3, 0.95f, 0.26f, 1.2f, 12, 7f, 0.12f, 0.2f, 0.18f, 0.006f, 1.6f, 0.8f, 5f,
            new List<MountedArcheryZoneStageConfig>());

        class NoopMotionBridge : GameFramework.World.IMotionBridge
        {
            public void SyncTransforms() { }
            public System.Numerics.Vector3 Depenetrate(GameFramework.World.Entity entity) => System.Numerics.Vector3.Zero;
            public void Separate(GameFramework.World.Entity entity) { }
            public void PushMotion(GameFramework.World.Entity entity) { }
        }

        class FakePlayerContext : IPlayerContext
        {
            public GameFramework.ISession session { get; set; }
            public string entityId { get; set; }
            public LOPActor actor { get; set; }
        }

        sealed class Side
        {
            public readonly GameFramework.World.EntityRegistry Registry = new GameFramework.World.EntityRegistry();
            public readonly GameFramework.World.WorldEventBuffer Events = new GameFramework.World.WorldEventBuffer();
            public readonly GameFramework.World.Entity Me = new GameFramework.World.Entity("me");
            public readonly InputBuffer Buffer = new InputBuffer { LateFireWindow = KnockbackLateFire.WindowTicks };
            public readonly KnockbackWorld World;
            public KnockbackGun Gun => Me.Get<KnockbackGun>();
            public IEnumerable<KnockbackShot> Shots => World.Shots.Shots;

            public Side(bool client)
            {
                Me.Add(new GameFramework.World.Transform());
                Me.Add(new GameFramework.World.Velocity());
                Me.Add(new GameFramework.World.CapsuleShape(BodySizes.CharacterRadius, BodySizes.CharacterHeight));
                Me.Add(new GameFramework.World.GroundState { IsGrounded = true });
                Me.Add(Buffer);
                if (!client) Me.Add(new OneShotReadiness());
                Me.Add(new GameFramework.World.Simulated());
                Me.Add(new KnockbackGun(C.AmmoMax));
                Me.Add(new KnockbackBody());
                Me.Add(new EntityKind(EntityType.Character));
                Registry.Add(Me);
                var floor = C.CreateFloor();
                World = new KnockbackWorld(Registry, Events, C.CreateMoveSystem(floor, FlappyCorrectionFixture.NeverHit, ~0),
                    new NoopMotionBridge(), floor, new KnockbackFireSystem(C),
                    new BodyCollisionSystem(BodySizes.CharacterRadius, BodySizes.CharacterHeight, C.BodyRestitution, new Vector3(1, 0, 1)),
                    C, null, null, client ? new KnockbackOwnHitPrediction(_ => 0) : null) { GameplayStartTick = 0 };
            }
        }

        sealed class Match
        {
            public readonly Side Server = new Side(client: false);
            public readonly Side Client = new Side(client: true);
            public readonly Reconciler Reconciler;
            public readonly ReconciliationStats Stats = new ReconciliationStats();
            public readonly GameFramework.Netcode.SequenceBuffer<InputCommand> Inputs = new GameFramework.Netcode.SequenceBuffer<InputCommand>(256);
            readonly LateOneShotSystem late = new LateOneShotSystem();
            readonly Dictionary<long, (EntitySnap snap, List<KnockbackShotFiredEvent> fired)> wire = new Dictionary<long, (EntitySnap, List<KnockbackShotFiredEvent>)>();

            /// <summary>이 구간(서버 틱)에는 클라가 보낸 것이 하나도 안 닿는다.</summary>
            public (long from, long to) Outage = (long.MaxValue, long.MaxValue);
            public System.Func<long, InputCommand> Input = t => new InputCommand { Horizontal = 1f, Fire = t == Press, AimYaw = t == Press ? 0f : 90f };
            public bool ServerAcks = true;
            public System.Action<long> BeforeServerTick;
            /// <summary>틱마다 내 화면에 떠 있던 내 탄.</summary>
            public readonly Dictionary<long, List<KnockbackShot>> Seen = new Dictionary<long, List<KnockbackShot>>();
            public long EventExtraDelay;
            /// <summary>이 서버 틱의 스냅은 유실된다.</summary>
            public System.Func<long, bool> SnapLost = _ => false;

            public Match()
            {
                var context = new FakePlayerContext { entityId = "me" };
                Reconciler = new Reconciler(context, Client.Registry, Client.Events, Inputs, Client.World, new NoopMotionBridge(),
                    Stats, new InputTimingStats(), new ActorRegistry(), new KnockbackServerCorrectionHandler(Client.World),
                    new RemoteInputSystem(context, Client.Registry, new InputBufferSystem()));
            }

            public void Run(long to)
            {
                for (long t = 1; t <= Lead; t++) ClientTick(t);
                for (long s = 1; s <= to; s++)
                {
                    ServerTick(s);
                    ClientTick(s + Lead);
                }
            }

            void ServerTick(long s)
            {
                BeforeServerTick?.Invoke(s);
                bool open = s < Outage.from || s > Outage.to;
                if (open)
                {
                    //  이 틱까지 도착한 마지막 패킷 = 클라 틱 s. 최근 32틱 발사 기록이 실려 있다.
                    for (long t = s - 31; t <= s; t++)
                    {
                        if (Inputs.TryGet(t, out var past) && past.Fire) late.NoteFire(Server.Buffer, t, past.AimYaw, s);
                    }
                }
                Server.Buffer.Current = open && Inputs.TryGet(s, out var c) ? c.Clone() : new InputCommand { Horizontal = 1f };
                Server.Events.Clear();
                late.ResolveFire(Server.Me, Server.Buffer, s);
                Server.World.Tick(s, Dt);
                Server.World.SaveState(s);
                wire[s] = (Snap(s), Server.Events.Snapshot.OfType<KnockbackShotFiredEvent>().ToList());
            }

            EntitySnap Snap(long tick)
            {
                Assert.IsTrue(Server.World.TryGetSavedMotion(tick, "me", out var m));
                var gun = Server.Gun;
                return new EntitySnap
                {
                    entityId = "me", tick = tick,
                    position = new Vector3(m.Position.X, m.Position.Y, m.Position.Z),
                    rotation = new Quaternion(m.Rotation.X, m.Rotation.Y, m.Rotation.Z, m.Rotation.W).eulerAngles,
                    velocity = new Vector3(m.Velocity.X, m.Velocity.Y, m.Velocity.Z),
                    grounded = true, knockbackEndTick = System.Math.Max(0, Server.Me.Get<KnockbackBody>().KnockbackEndTick),
                    knockbackAmmo = gun.Ammo, knockbackNextReloadTick = gun.NextReloadTick,
                    knockbackCooldownEndTick = gun.CooldownEndTick, knockbackSkill = (int)gun.Skill,
                    fireSettledBits = ServerAcks ? Server.Buffer.Fires.SettledBits(tick) : 0,
                    fireShotBits = ServerAcks ? gun.FiredBits(tick) : 0,
                    lateFireAcks = ServerAcks,
                };
            }

            void ClientTick(long t)
            {
                long arrived = t - Lead - SnapDelay;
                if (wire.TryGetValue(arrived - EventExtraDelay, out var e))
                {
                    //  KnockbackRemoteShotHandler가 내 발사 사건을 받았을 때 하는 일.
                    foreach (var f in e.fired)
                    {
                        if (f.pressedTick != 0)
                        {
                            Client.World.ReplaceOwnShot(new KnockbackShot(f.shooterId, f.fireTick, f.origin, f.direction, f.isBomb, f.range, f.lane), f.pressedTick);
                        }
                    }
                }
                if (wire.TryGetValue(arrived, out var w) && SnapLost(arrived) == false) Reconciler.AddServerSnap(w.snap);
                Reconciler.Reconcile(t, Dt);

                var command = Input(t);
                Inputs.Record(t, command);
                Client.Buffer.Current = command;
                Client.World.Tick(t, Dt);
                Client.World.SaveState(t);
                Seen[t] = Client.Shots.ToList();
            }
        }

        [Test]
        public void 늦게_받아_준_발사는_장갑_하나로_이어진다()
        {
            var m = new Match { Outage = (98, 104) };
            m.Run(125);

            var server = m.Server.Shots.Single();
            Assert.AreEqual(105, server.FireTick, "전제: 5틱 늦게 나갔다");
            var mine = m.Client.Shots.Single();
            Assert.AreEqual(server.Key, mine.Key);
            Assert.AreEqual(server.Origin, mine.Origin);
            Assert.AreEqual(1f, mine.Direction.y, 1e-3f, "누른 순간의 방향(위)");
            for (long t = Press; t <= 125; t++)
            {
                Assert.AreEqual(1, m.Seen[t].Count, $"틱 {t}: 장갑이 사라지거나 둘이 되면 안 된다");
            }
            Assert.IsTrue(m.Client.World.TryGetMovedFrom(mine.Key, out var from));
            Assert.AreEqual(("me", Press, 0), from);
        }

        [Test]
        public void 결론이_나기_전에는_탄_수가_흔들리지_않는다()
        {
            var m = new Match { Outage = (98, 104) };
            var ammo = new List<int>();
            m.BeforeServerTick = s => { if (s + Lead > Press) ammo.Add(m.Client.Gun.Ammo); };
            m.Run(125);
            CollectionAssert.AreEqual(Enumerable.Repeat(2, ammo.Count), ammo);
            Assert.AreEqual(m.Server.Gun.CooldownEndTick, m.Client.Gun.CooldownEndTick);
            Assert.AreEqual(m.Server.Gun.NextReloadTick, m.Client.Gun.NextReloadTick);
        }

        [Test]
        public void 너무_늦으면_장갑이_사라지고_탄이_돌아온다()
        {
            var m = new Match { Outage = (98, 115) };
            m.Run(125);
            Assert.AreEqual(0, m.Server.Shots.Count(), "전제: 서버는 안 쐈다");
            Assert.AreEqual(1, m.Seen[Press + 8].Count, "양성 대조 — 결론 전에는 날아가고 있었다");
            //  9틱째 스냅이 닿는 틱.
            long known = Press + KnockbackLateFire.WindowTicks + 1 + Lead + SnapDelay;
            Assert.AreEqual(1, m.Seen[known - 1].Count);
            Assert.AreEqual(0, m.Seen[known].Count);
            Assert.AreEqual(0, m.Client.Shots.Count());
            Assert.AreEqual(3, m.Client.Gun.Ammo);
        }

        [Test]
        public void 서버에서_날아가는_중이라_거절되면_바로_사라진다()
        {
            var m = new Match();
            //  서버에선 누른 틱 직전에 맞았다. 그 소식이 실린 스냅이 유실돼, 클라는 거절까지 난 뒤에야 안다.
            m.SnapLost = s => s == Press - 1 || s == Press;
            m.BeforeServerTick = s => { if (s == Press - 1) m.Server.Me.Get<KnockbackBody>().KnockbackEndTick = Press + 3; };
            m.Run(125);
            Assert.AreEqual(0, m.Server.Shots.Count(), "전제: 서버는 안 쐈다");
            Assert.AreEqual(1, m.Seen[Press].Count, "양성 대조 — 화면엔 나갔다");
            Assert.AreEqual(0, m.Seen[Press + 1 + Lead + SnapDelay].Count, "거절을 안 틱에 사라진다");
            Assert.AreEqual(0, m.Client.Shots.Count());
            Assert.AreEqual(3, m.Client.Gun.Ammo);
        }

        [Test]
        public void 제때_온_발사는_되감지_않는다()
        {
            var m = new Match();
            m.Run(125);
            Assert.AreEqual(m.Server.Shots.Single().Key, m.Client.Shots.Single().Key);
            Assert.AreEqual(Press, m.Client.Shots.Single().FireTick);
            Assert.AreEqual(0, m.Stats.CorrectionCount);
        }

        [Test]
        public void 발사_사건이_스냅보다_늦게_와도_그때까지_예측_장갑이_남는다()
        {
            var m = new Match { Outage = (98, 104), EventExtraDelay = 6 };
            m.Run(125);
            for (long t = Press; t <= 125; t++) Assert.AreEqual(1, m.Seen[t].Count, $"틱 {t}");
            Assert.AreEqual(105, m.Client.Shots.Single().FireTick);
        }

        [Test]
        public void 옮겨진_장갑은_그보다_앞으로_되감아도_남는다()
        {
            var m = new Match { Outage = (98, 104) };
            m.Run(112);
            Assert.AreEqual(105, m.Client.Shots.Single().FireTick, "전제: 이미 옮겨졌다");
            Assert.IsTrue(m.Client.World.LoadState(103));
            Assert.AreEqual(105, m.Client.Shots.Single().FireTick);
        }

        [Test]
        public void 맞음_소식이_먼저_왔으면_옮긴_장갑을_띄우지_않는다()
        {
            var side = new Side(client: true);
            side.World.RemoveShot("me", 105, 0);
            side.World.ReplaceOwnShot(new KnockbackShot("me", 105, Vector2.zero, Vector2.up), 100);
            Assert.AreEqual(0, side.Shots.Count());
        }

        [Test]
        public void 옛_서버면_결론을_묻지_않고_지금까지처럼_맞춘다()
        {
            var m = new Match { ServerAcks = false };
            //  위치가 갈려 보정이 걸려도(서버 값을 덮는 길) 마찬가지여야 한다.
            m.BeforeServerTick = s => { if (s == Press + 10) m.Server.Me.Get<GameFramework.World.Transform>().Position += new System.Numerics.Vector3(0f, 0f, 0.5f); };
            m.Run(125);
            Assert.Greater(m.Stats.CorrectionCount, 0, "전제: 보정이 걸렸다");
            Assert.AreEqual(1, m.Client.Shots.Count(), "비트 0을 거절로 읽으면 제때 나간 장갑이 사라진다");
            Assert.AreEqual(2, m.Client.Gun.Ammo);
        }

        //  복구된 틱에 서버는 두 번째 누름을 늦게 쏘고, 그 틱에 나는 세 번째 누름을 예측으로 쐈다 — 두 탄의 열쇠가 같다.
        [TestCase(-1, TestName = "늦은_발사가_나간_틱에_내가_또_쐈어도_진짜_장갑이_보인다_사건_먼저")]
        [TestCase(0, TestName = "늦은_발사가_나간_틱에_내가_또_쐈어도_진짜_장갑이_보인다_같이")]
        [TestCase(4, TestName = "늦은_발사가_나간_틱에_내가_또_쐈어도_진짜_장갑이_보인다_스냅_먼저")]
        public void 열쇠_충돌(long eventExtraDelay)
        {
            var m = new Match { Outage = (98, 113), EventExtraDelay = eventExtraDelay };
            m.Input = t => new InputCommand { Fire = t == 100 || t == 108 || t == 114, AimYaw = t == 108 ? 90f : 180f };
            m.Run(130);

            var server = m.Server.Shots.Single();
            Assert.AreEqual(114, server.FireTick, "전제: 두 번째 누름이 세 번째 누름의 틱에 나갔다");
            Assert.AreEqual(1f, server.Direction.x, 1e-3f, "전제: 두 번째 누름의 방향");
            var mine = m.Client.Shots.Single();
            Assert.AreEqual(server.Key, mine.Key);
            Assert.AreEqual(server.Direction, mine.Direction);
        }

        [TestCase(-1)]
        [TestCase(6)]
        public void 산탄도_세_갈래가_함께_옮겨진다(long eventExtraDelay)
        {
            var m = new Match { Outage = (98, 104), EventExtraDelay = eventExtraDelay };
            m.Server.Gun.Skill = m.Client.Gun.Skill = KnockbackSkill.Spread;
            m.Run(118);
            Assert.AreEqual(3, m.Server.Shots.Count(), "전제");
            CollectionAssert.AreEquivalent(m.Server.Shots.Select(s => s.Key), m.Client.Shots.Select(s => s.Key));
            for (long t = Press; t <= 118; t++) Assert.AreEqual(3, m.Seen[t].Count, $"틱 {t}");
        }

        [Test]
        public void 캡슐에_막힌_채_거절된_장갑은_캡슐이_깨져도_되살아나지_않는다()
        {
            var side = new Side(client: true);
            side.World.Capsules.Add(1, new Vector2(0f, 3f), 0);
            for (long t = 1; t <= 112; t++)
            {
                side.Buffer.Current = new InputCommand { Fire = t == Press, AimYaw = 0f };
                side.World.Tick(t, Dt);
                side.World.SaveState(t);
            }
            Assert.AreEqual(0, side.Shots.Count(), "전제: 캡슐에 막혔다");

            side.World.DropRefusedFires(side.Me, new KnockbackFireAcks(112, 1u << 12, 0));
            side.World.Capsules.SetBroken(1, 101);
            side.Buffer.Current = new InputCommand();
            side.World.Tick(113, Dt);
            Assert.AreEqual(0, side.Shots.Count());
        }

        [Test]
        public void 끊긴_사이_여러_번_눌러도_하나만_나간다()
        {
            var m = new Match { Outage = (98, 104) };
            m.Input = t => new InputCommand { Fire = t >= 98 && t <= 104, AimYaw = 0f };
            m.Run(125);
            Assert.AreEqual(1, m.Server.Shots.Count());
            Assert.AreEqual(1, m.Client.Shots.Count());
            Assert.AreEqual(m.Server.Shots.Single().Key, m.Client.Shots.Single().Key);
            Assert.AreEqual(2, m.Client.Gun.Ammo);
        }

        [Test]
        public void 결론_비트가_와이어에서_클라_스냅으로_옮겨진다()
        {
            EntitySnap mapped = MapperConfig.mapper.Map<EntitySnap>(
                new global::EntitySnap { FireSettledBits = 0x80000005u, FireShotBits = 2u, LateFireAcks = true });
            Assert.AreEqual(0x80000005u, mapped.fireSettledBits);
            Assert.AreEqual(2u, mapped.fireShotBits);
            Assert.IsTrue(mapped.lateFireAcks);
        }
    }
}
