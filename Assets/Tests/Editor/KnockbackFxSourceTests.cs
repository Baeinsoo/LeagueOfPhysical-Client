using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>연출 사건 원천(spec §5.2): 열쇠로 한 번만, 첫 상태는 씨앗만, 상태·탄·캡슐 비교로 사건을 뽑는다.</summary>
    public class KnockbackFxSourceTests
    {
        private KnockbackClientState state;
        private GameFramework.World.EntityRegistry registry;
        private List<KnockbackShot> shots;
        private List<KnockbackCapsules.Capsule> capsules;
        private long now;
        private KnockbackFxSource source;
        private List<KnockbackFx> fx;
        private int version;

        private static GameFramework.World.Entity Body(string id, float x, float z)
        {
            var e = new GameFramework.World.Entity(id);
            e.Add(new GameFramework.World.Transform { Position = new System.Numerics.Vector3(x, 0f, z) });
            e.Add(new KnockbackGun(3));
            e.Add(new KnockbackLoadout());
            return e;
        }

        [SetUp]
        public void SetUp()
        {
            state = new KnockbackClientState();
            registry = new GameFramework.World.EntityRegistry();
            registry.Add(Body("me", 0f, 0f));
            registry.Add(Body("you", 10f, 0f));
            shots = new List<KnockbackShot>();
            capsules = new List<KnockbackCapsules.Capsule>();
            now = 100;
            version = 0;
            source = new KnockbackFxSource(state, registry, () => "me", () => now, () => shots, damagePerHit: 8);
            fx = new List<KnockbackFx>();
            source.Fx += f => fx.Add(f);
        }

        [TearDown]
        public void TearDown() => source.Dispose();

        private KnockbackStateToC Msg(int meDamage = 0, int youDamage = 0, long youGone = -1)
        {
            var m = new KnockbackStateToC { Version = ++version };
            m.Players.Add(new KnockbackPlayerWire { EntityId = "me", EliminatedTick = -1, DamagePercent = meDamage });
            m.Players.Add(new KnockbackPlayerWire { EntityId = "you", EliminatedTick = youGone, DamagePercent = youDamage });
            return m;
        }

        private static MountedZoneStageWire Stage(int index, float toRadius)
            => new MountedZoneStageWire { Index = index, RevealTick = 10, ShrinkStartTick = 20, ShrinkEndTick = 30, FromRadius = 20f, ToRadius = toRadius };

        private int Count(KnockbackFxKind kind) => fx.FindAll(f => f.Kind == kind).Count;

        //  맵을 받는 사이 판이 끝나면 러너가 먼저 정리되고, 이 객체는 몇 프레임 더 돈다(2026-12-27).
        [Test]
        public void 시계가_없는_동안엔_쉬고_생기면_다시_낸다()
        {
            source.Dispose();
            bool ready = false;
            source = new KnockbackFxSource(state, registry, () => "me", () => ready ? now : throw new System.NullReferenceException(), () => shots,
                clockReady: () => ready);
            fx.Clear();
            source.Fx += f => fx.Add(f);
            shots.Add(new KnockbackShot("me", 90, Vector2.zero, Vector2.right));

            Assert.DoesNotThrow(() => source.Tick());
            Assert.AreEqual(0, Count(KnockbackFxKind.ShotFired));

            ready = true;
            source.Tick();
            Assert.AreEqual(1, Count(KnockbackFxKind.ShotFired));
        }

        [Test]
        public void OwnShot_ReplayedSameKey_FiresOnce()
        {
            var shot = new KnockbackShot("me", 90, Vector2.zero, Vector2.right);
            shots.Add(shot);
            source.Tick();
            shots.Clear();
            source.Tick();
            shots.Add(shot);
            source.Tick();
            Assert.AreEqual(1, Count(KnockbackFxKind.ShotFired));
            Assert.IsTrue(fx[0].Mine);
            shots.Add(new KnockbackShot("me", 95, Vector2.zero, Vector2.right));
            source.Tick();
            Assert.AreEqual(2, Count(KnockbackFxKind.ShotFired), "다른 틱 탄은 새 사건");
        }

        [Test]
        public void RemoteShot_OwnIgnored_OthersOnce()
        {
            source.OnRemoteShot("me", 5, Vector2.zero, Vector2.right, false);
            source.OnRemoteShot("you", 5, Vector2.zero, Vector2.right, false);
            source.OnRemoteShot("you", 5, Vector2.zero, Vector2.right, false);
            Assert.AreEqual(1, Count(KnockbackFxKind.ShotFired));
            Assert.IsFalse(fx.Find(f => f.Kind == KnockbackFxKind.ShotFired).Mine, "내 쏨은 다시 쏘는 연출을 내지 않는다");
        }

        [Test]
        public void Hit_SameMessageTwice_FiresOnce()
        {
            source.OnHit("you", 50, "me", Vector2.zero);
            source.OnHit("you", 50, "me", Vector2.zero);
            Assert.AreEqual(1, Count(KnockbackFxKind.Hit));
            Assert.IsTrue(fx[0].AboutMe);
            Assert.IsFalse(fx[0].Mine);
            Assert.AreEqual(8, fx[0].Amount, "글자는 설정의 맞을 때 위험도를 따른다");
        }

        [Test]
        public void Hit_Big_WhenVictimAtLeast72AndMine()
        {
            state.Apply(Msg(youDamage: 71));
            source.OnHit("me", 1, "you", Vector2.zero);
            state.Apply(Msg(youDamage: 72));
            source.OnHit("me", 2, "you", Vector2.zero);
            source.OnHit("you", 3, "me", Vector2.zero);
            state.Apply(Msg(meDamage: 90, youDamage: 72));
            source.OnHit("you", 4, "me", Vector2.zero);
            Assert.IsFalse(fx[0].Big, "71");
            Assert.IsTrue(fx[1].Big, "72 + 내 탄");
            Assert.IsTrue(fx[1].Mine);
            Assert.IsFalse(fx[3].Big, "남의 탄은 크게 아님");
            Assert.AreEqual(new Vector3(10f, 0f, 0f), fx[1].Position, "맞은 몸 자리");
        }

        [Test]
        public void FirstState_SeedsWithoutFx()
        {
            capsules.Add(new KnockbackCapsules.Capsule(1, new Vector2(10f, 0f), 0, 50));
            var first = Msg(youGone: 40);
            first.Crate = new KnockbackCrateWire { Id = 3, LandTick = 50, X = 0, Z = 0 };
            first.Items.Add(new KnockbackItemWire { Id = 7, Kind = 1, X = 5, Z = 5, DropTick = 1, ExpireTick = 900 });
            first.ZoneStages.Add(Stage(0, 10f));
            first.ZoneStages.Add(Stage(1, 5f));
            state.Apply(first);
            source.Tick();
            source.Tick();
            Assert.AreEqual(0, fx.Count, "첫 상태에 이미 있던 것은 연출하지 않는다");

            capsules.Add(new KnockbackCapsules.Capsule(2, new Vector2(0.5f, 0f), 0, 99));
            source.Tick();
            Assert.AreEqual(0, Count(KnockbackFxKind.CapsuleBroken), "누가 깼는지는 서버 사건만 말한다 — 가까운 몸으로 짐작하지 않는다");
            source.OnPickup("you", KnockbackPickupSource.Capsule, 0, new Vector2(0.5f, 0f), 2);
            source.OnPickup("you", KnockbackPickupSource.Capsule, 0, new Vector2(0.5f, 0f), 2);
            Assert.AreEqual(1, Count(KnockbackFxKind.CapsuleBroken));
            Assert.AreEqual("you", fx[0].ActorId, "나보다 멀어도 서버가 말한 사람");
            Assert.IsFalse(fx[0].Mine);
        }

        [Test]
        public void Crate_InAirAtJoin_StillLands()
        {
            var first = Msg();
            first.Crate = new KnockbackCrateWire { Id = 3, LandTick = 150, X = 0, Z = 0 };
            state.Apply(first);
            source.Tick();
            now = 150;
            source.Tick();
            Assert.AreEqual(1, Count(KnockbackFxKind.CrateLanded), "들어올 때 떨어지던 상자는 착지를 보여 준다");
        }

        [Test]
        public void Hit_UsesServerDirection()
        {
            state.Apply(Msg());
            source.OnHit("you", 10, "me", new Vector2(0f, 1f));
            Assert.AreEqual(new Vector2(0f, 1f), fx[0].Direction, "쏜 몸 → 맞은 몸(−x)이 아니라 서버가 준 탄 방향");
        }

        [Test]
        public void OwnShot_ServerEcho_IsConfirmedOnce_NotFiredAgain()
        {
            state.Apply(Msg());
            source.OnRemoteShot("me", 40, Vector2.zero, Vector2.right, false);
            source.OnRemoteShot("me", 40, Vector2.zero, Vector2.right, false);
            Assert.AreEqual(0, Count(KnockbackFxKind.ShotFired), "내 쏨 연출은 예측 때 이미 났다");
            Assert.AreEqual(1, Count(KnockbackFxKind.ShotConfirmed));
            Assert.IsTrue(fx[0].Mine);
            Assert.AreEqual(40, fx[0].FireTick);
        }

        [Test]
        public void 늦게_받아_준_내_쏨은_소리를_또_내지_않는다()
        {
            state.Apply(Msg());
            shots.Add(new KnockbackShot("me", 40, Vector2.zero, Vector2.right));
            source.Tick();
            Assert.AreEqual(1, Count(KnockbackFxKind.ShotFired), "양성 대조 — 누른 순간에 났다");

            source.OnRemoteShot("me", 45, Vector2.zero, Vector2.right, false, pressedTick: 40);
            shots.Clear();
            shots.Add(new KnockbackShot("me", 45, Vector2.zero, Vector2.right));
            source.Tick();
            Assert.AreEqual(1, Count(KnockbackFxKind.ShotFired));
            Assert.AreEqual(1, Count(KnockbackFxKind.ShotConfirmed));
        }

        [Test]
        public void Super_SecondRealSuperAfterSlam_FiresAgain()
        {
            state.Apply(Msg());
            state.OnSuper(new KnockbackSuperToC { UserId = "you", StartTick = 100, SlamTick = 115, X = 0, Z = 0 });
            source.Tick();
            now = 115;
            source.Tick();
            state.OnSuper(new KnockbackSuperToC { UserId = "you", StartTick = 118, SlamTick = 133, X = 0, Z = 0 });
            source.Tick();
            now = 133;
            source.Tick();
            Assert.AreEqual(2, Count(KnockbackFxKind.SuperWindup), "내려친 뒤 곧바로 다시 쓴 필살기는 새 필살기");
            Assert.AreEqual(2, Count(KnockbackFxKind.SuperSlam));
        }

        [Test]
        public void Super_PredictedThenServerStartDiffers_FiresOnce()
        {
            state.Apply(Msg());
            state.PredictOwnSuper("me", 100, 15, Vector2.zero);
            source.Tick();
            state.OnSuper(new KnockbackSuperToC { UserId = "me", StartTick = 102, SlamTick = 117, X = 0, Z = 0 });
            source.Tick();
            now = 120;
            source.Tick();
            source.Tick();
            Assert.AreEqual(1, Count(KnockbackFxKind.SuperWindup), "예측과 서버 시작 틱이 달라도 한 번");
            Assert.AreEqual(1, Count(KnockbackFxKind.SuperSlam));
        }

        [Test]
        public void Crate_LandsThenPickedByServerFact()
        {
            state.Apply(Msg());
            var m = Msg();
            m.Crate = new KnockbackCrateWire { Id = 1, LandTick = 120, X = 9.5f, Z = 0f };
            state.Apply(m);
            source.Tick();
            Assert.AreEqual(0, Count(KnockbackFxKind.CrateLanded), "아직 떨어지는 중");
            now = 120;
            source.Tick();
            source.Tick();
            Assert.AreEqual(1, Count(KnockbackFxKind.CrateLanded));
            state.Apply(Msg());
            Assert.AreEqual(0, Count(KnockbackFxKind.CratePicked), "사라지기만 한 상자는 짐작하지 않는다");
            source.OnPickup("you", KnockbackPickupSource.Crate, (int)KnockbackItemKind.Bomb, new Vector2(9.5f, 0f), 1);
            Assert.AreEqual(1, Count(KnockbackFxKind.CratePicked));
            var picked = fx.Find(f => f.Kind == KnockbackFxKind.CratePicked);
            Assert.AreEqual("you", picked.ActorId);
            Assert.IsFalse(picked.Mine);
        }

        [Test]
        public void Item_DroppedThenPickedByServerFact()
        {
            state.Apply(Msg());
            var m = Msg();
            m.Items.Add(new KnockbackItemWire { Id = 7, Kind = 2, X = 0.5f, Z = 0f, DropTick = 100, ExpireTick = 900 });
            m.Items.Add(new KnockbackItemWire { Id = 8, Kind = 3, X = 10f, Z = 0f, DropTick = 100, ExpireTick = 150 });
            state.Apply(m);
            Assert.AreEqual(2, Count(KnockbackFxKind.ItemDropped));
            now = 200;
            state.Apply(Msg());
            Assert.AreEqual(0, Count(KnockbackFxKind.ItemPicked), "사라지기만 해선 누가 주웠는지 모른다");
            //  만료 직전(클라 틱이 앞서 이미 지났어도) 주운 것도 서버가 말하면 연출한다.
            source.OnPickup("me", KnockbackPickupSource.Item, 2, new Vector2(0.5f, 0f), 7);
            Assert.AreEqual(1, Count(KnockbackFxKind.ItemPicked));
            var picked = fx.Find(f => f.Kind == KnockbackFxKind.ItemPicked);
            Assert.IsTrue(picked.Mine);
            Assert.AreEqual(2, picked.ItemKind);
        }

        [Test]
        public void Zone_SecondStage_Reveal_Last()
        {
            var a = Msg();
            a.ZoneStages.Add(Stage(0, 10f));
            state.Apply(a);
            var b = Msg();
            b.ZoneStages.Add(Stage(0, 10f));
            b.ZoneStages.Add(Stage(1, 0f));
            state.Apply(b);
            Assert.AreEqual(1, Count(KnockbackFxKind.ZoneRevealed));
            Assert.IsTrue(fx[0].LastZone);
        }

        [Test]
        public void Super_WindupThenSlamOnce()
        {
            state.Apply(Msg());
            state.OnSuper(new KnockbackSuperToC { UserId = "you", StartTick = 100, SlamTick = 115, X = 1, Z = 1 });
            source.Tick();
            source.Tick();
            Assert.AreEqual(1, Count(KnockbackFxKind.SuperWindup));
            Assert.AreEqual(0, Count(KnockbackFxKind.SuperSlam));
            now = 115;
            source.Tick();
            source.Tick();
            Assert.AreEqual(1, Count(KnockbackFxKind.SuperSlam));
        }
    
        [Test]
        public void Fx_ShieldBlocked_OncePerKey()
        {
            var predicted = new List<(string blockerId, KnockbackShot shot, Vector2 direction)>();
            source.Dispose();
            source = new KnockbackFxSource(state, registry, () => "me", () => now, () => shots,
                into => { into.Clear(); into.AddRange(predicted); });
            fx.Clear();
            source.Fx += f => fx.Add(f);

            predicted.Add(("me", new KnockbackShot("you", 50, Vector2.zero, Vector2.right, lane: 1), Vector2.right));
            source.Tick();
            source.Tick();
            Assert.AreEqual(1, Count(KnockbackFxKind.ShieldBlocked), "예측 막음은 한 번");
            var f0 = fx.Find(f => f.Kind == KnockbackFxKind.ShieldBlocked);
            Assert.IsTrue(f0.AboutMe);
            Assert.AreEqual("you", f0.ActorId);

            source.OnShieldBlock("me", "you", 50, 1, Vector2.right);
            Assert.AreEqual(1, Count(KnockbackFxKind.ShieldBlocked), "같은 탄의 서버 막음은 겹치지 않는다");

            //  같은 산탄의 다른 갈래 — 방패는 한 산탄에 한 번만 막으므로 같은 막음이다(예측 갈래와 서버 갈래가 달라도).
            source.OnShieldBlock("me", "you", 50, 2, Vector2.right);
            Assert.AreEqual(1, Count(KnockbackFxKind.ShieldBlocked), "한 산탄의 막음은 한 번");
            source.OnShieldBlock("you", "me", 50, 0, Vector2.left, super: true);
            source.OnShieldBlock("me", "you", 51, 0, Vector2.right);
            Assert.AreEqual(3, Count(KnockbackFxKind.ShieldBlocked), "필살기 막음·다른 탄 막음은 따로");
        }

        [Test]
        public void Fx_ItemToGauge_FromPickupFlag()
        {
            source.OnPickup("me", KnockbackPickupSource.Item, (int)KnockbackItemKind.Speed, Vector2.zero, 7, toGauge: true, gaugeGain: 9);
            source.OnPickup("me", KnockbackPickupSource.Item, (int)KnockbackItemKind.Range, Vector2.zero, 8);
            Assert.AreEqual(1, Count(KnockbackFxKind.ItemToGauge));
            Assert.AreEqual(1, Count(KnockbackFxKind.ItemPicked));
            Assert.IsTrue(fx.Find(f => f.Kind == KnockbackFxKind.ItemToGauge).Mine);
            Assert.AreEqual(9, fx.Find(f => f.Kind == KnockbackFxKind.ItemToGauge).Amount);
            Assert.AreEqual(7, fx.Find(f => f.Kind == KnockbackFxKind.ItemToGauge).ItemId, "어느 아이템이 빨려 드는지");
            Assert.AreEqual(8, fx.Find(f => f.Kind == KnockbackFxKind.ItemPicked).ItemId);
        }
}
}
