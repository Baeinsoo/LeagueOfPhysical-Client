using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>
    /// 늦은 발사 살리기의 클라 쪽 이음새(spec 2026-12-27). 한 줄만 빠져도 에러 없이 옛 동작으로 돌아가는 곳들과,
    /// 옮겨진 장갑이 화면에서 어떻게 보이는지를 지킨다.
    /// </summary>
    public class KnockbackLateFireWiringTests
    {
        private sealed class FakeGameDataStore : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; }
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private sealed class FakePlayerContext : IPlayerContext
        {
            public GameFramework.ISession session { get; set; }
            public string entityId { get; set; }
            public LOPActor actor { get; set; }
        }

        private sealed class RecordingSession : GameFramework.ISession
        {
            public readonly List<InputCommandToS> Sent = new List<InputCommandToS>();
            public string sessionId => "s";
            public string userId => "u";
            public bool isConnected => true;
            public void Send<T>(T message, bool reliable = true) where T : GameFramework.IMessage
            {
                if (message is InputCommandToS input) Sent.Add(input);
            }
            public GameFramework.IMessage Receive() => null;
            public void Dispose() { }
        }

        private static readonly KnockbackConfig Config = new KnockbackConfig(120f, 6.2f, 14f, 17f, 1.5f, 0f, 5f, 11f,
            17f, 13f, 0.28f, 0.6f, 3, 0.95f, 0.26f, 1.2f, 12, 7f, 0.12f, 0.2f, 0.18f, 0.006f, 1.6f, 0.8f, 5f,
            new List<MountedArcheryZoneStageConfig>());
        private readonly List<GameObject> spawned = new List<GameObject>();
        private KnockbackShotView view;

        [TearDown]
        public void TearDown()
        {
            view = null;
            foreach (var go in spawned) if (go != null) Object.DestroyImmediate(go);
            spawned.Clear();
            var root = GameObject.Find("KnockbackShots");
            if (root != null) Object.DestroyImmediate(root);
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false;
        }

        [Test]
        public void 내_몸만_늦은_발사_기록을_켠다()
        {
            var registry = new GameFramework.World.EntityRegistry();
            var creator = new KnockbackPlayerCreator(new FakeGameDataStore { userEntityId = "me" }, new FakePlayerContext(), registry, Config);
            creator.Create(new CharacterCreationData { entityId = "me", visualId = "v", maxHP = 1, currentHP = 1 });
            creator.Create(new CharacterCreationData { entityId = "you", visualId = "v", maxHP = 1, currentHP = 1 });
            Assert.AreEqual(KnockbackLateFire.WindowTicks, registry.Get("me").Get<InputBuffer>().LateFireWindow);
            Assert.AreEqual(0, registry.Get("you").Get<InputBuffer>().LateFireWindow);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void 누른_틱과_조준을_뒤의_입력에도_다시_싣는다(bool on)
        {
            var registry = new GameFramework.World.EntityRegistry();
            var me = new GameFramework.World.Entity("me");
            me.Add(new InputBuffer { LateFireWindow = on ? KnockbackLateFire.WindowTicks : 0 });
            registry.Add(me);
            var clock = new RigTickUpdater { interval = 0.02, tick = 300, elapsedTime = 300 * 0.02 };
            var session = new RecordingSession();
            var input = new PlayerInputManager(new RigRunner { tickUpdater = clock }, new PlayerContext { entityId = "me", session = session },
                null, registry, new InputBufferSystem(), new GameFramework.Netcode.SequenceBuffer<InputCommand>(128));

            input.SetFire(37f);
            for (int i = 0; i < 6; i++)
            {
                input.Tick(clock.tick, 0.02f);
                clock.tick++;
            }

            var last = session.Sent.Last();
            Assert.IsFalse(last.RecentInputs.Any(r => r.InputCommand.Fire), "전제: 겹쳐 보내기 창은 이미 지났다");
            Assert.AreEqual(on, last.LateFire);
            if (!on)
            {
                Assert.AreEqual(0, last.RecentFires.Count);
                return;
            }
            var press = last.RecentFires.Single();
            Assert.AreEqual(300, press.Tick);
            Assert.AreEqual(37f, press.AimYaw, 1e-3f);
        }

        private static KnockbackWorld World(out KnockbackFloor floor)
        {
            floor = Config.CreateFloor();
            return new KnockbackWorld(new GameFramework.World.EntityRegistry(), new GameFramework.World.WorldEventBuffer(),
                Config.CreateMoveSystem(floor, FlappyCorrectionFixture.NeverHit, ~0), null, floor, new KnockbackFireSystem(Config),
                new BodyCollisionSystem(BodySizes.CharacterRadius, BodySizes.CharacterHeight, Config.BodyRestitution, new Vector3(1, 0, 1)),
                Config) { GameplayStartTick = 0 };
        }

        private static KnockbackShot Shot(long tick) => new KnockbackShot("me", tick, Vector2.zero, Vector2.up);

        [Test]
        public void 옮겨진_내_발사_사건은_예측_장갑을_대신한다()
        {
            var world = World(out _);
            world.Shots.Add(Shot(100));
            var handler = new KnockbackRemoteShotHandler(world, new KnockbackClientState(), new FakePlayerContext { entityId = "me" }, null, null);
            var receive = typeof(KnockbackRemoteShotHandler).GetMethod("OnWorldEventBatchToC", BindingFlags.NonPublic | BindingFlags.Instance);

            void Send(long tick, long pressed)
            {
                var batch = new WorldEventBatchToC();
                batch.Events.Add(WorldEventWire.ToWire(new KnockbackShotFiredEvent("me", tick, Vector2.zero, Vector2.up, false, 0f, 0, pressed)));
                receive.Invoke(handler, new object[] { batch });
            }

            Send(100, 0);
            Assert.AreEqual(100, world.Shots.Shots.Single().FireTick, "제때 나간 내 발은 예측 그대로");
            Send(103, 100);
            Assert.AreEqual(103, world.Shots.Shots.Single().FireTick);
        }

        private RigTickUpdater clock;

        private KnockbackWorld Screen(Vector2 enemy)
        {
            //  편집 모드라 Object.Destroy가 오류 로그를 낸다 — 이 시험이 보는 것과 무관하다.
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            var world = World(out var floor);
            var actors = new ActorRegistry();
            var body = new GameObject("Actor_you");
            spawned.Add(body);
            var actorView = body.AddComponent<LOPEntityView>();
            var actor = body.AddComponent<LOPActor>();
            actor.SetEntityId("you");
            actor.SetView(actorView);
            var visual = new GameObject("Visual_you");
            visual.transform.SetParent(body.transform, false);
            visual.transform.position = new Vector3(enemy.x, 0f, enemy.y);
            typeof(LOPEntityView).GetField("_visualGameObject", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(actorView, visual);
            actors.Add(actor);
            clock = new RigTickUpdater { interval = 0.02 };
            view = new KnockbackShotView(new RigRunner { tickUpdater = clock }, world, Config, actors, new KnockbackClientState(),
                new KnockbackPillars(new KnockbackPillarLayout(0, 7f, 0.9f, 3f), floor), new FakePlayerContext { entityId = "me" },
                KnockbackTheme.Plain(), new KnockbackGloveModel());
            return world;
        }

        private List<Vector3> DrawAt(double renderTick)
        {
            clock.elapsedTime = (renderTick + 1) * clock.interval;
            typeof(KnockbackShotView).GetMethod("Place", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(view, null);
            var spheres = (Dictionary<(string shooterId, long fireTick, int lane), GameObject>)typeof(KnockbackShotView)
                .GetField("spheres", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(view);
            return spheres.Values.Select(go => go.transform.position).ToList();
        }

        [Test]
        public void 적에게_닿아_사라진_장갑은_옮겨져도_적_뒤에서_다시_나오지_않는다()
        {
            var world = Screen(enemy: new Vector2(0f, 3f));
            world.Shots.Add(Shot(100));
            Assert.AreEqual(1, DrawAt(102).Count, "전제: 날아가는 동안엔 보인다");
            Assert.AreEqual(0, DrawAt(107).Count, "전제: 적에게 닿아 사라졌다");

            world.ReplaceOwnShot(Shot(103), 100);
            Assert.AreEqual(0, DrawAt(117).Count);
            Assert.AreEqual(0, DrawAt(118).Count);
        }

        [Test]
        public void 날아가던_장갑은_있던_자리에서_이어진다()
        {
            var world = Screen(enemy: new Vector2(0f, 30f));
            world.Shots.Add(Shot(100));
            var before = DrawAt(110).Single();

            world.ReplaceOwnShot(Shot(103), 100);
            var after = DrawAt(110).Single();
            Assert.AreEqual(before.z, after.z, 0.05f, "옮긴 첫 프레임에 튀지 않는다");
        }
    }
}
