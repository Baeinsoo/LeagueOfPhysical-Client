using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>
    /// 플래피 기수: 코스튬을 입고, 장착한 새를 불러 타고, 못 불러오면 옛 새로 대신한다. 기절색은 치비·코스튬·새 전부에.
    /// 새 불러오기는 가짜(<see cref="IWingMountAssets"/>)로 갈아 끼운다.
    /// </summary>
    public class FlappyWingMountViewTests
    {
        private const string ChibiPath = "Assets/Characters/Chibi/Chibi.prefab";
        private const string Blue = "Assets/Art/Mounts/WingBird/WingBirdBlue.prefab";
        private static readonly Color StunColor = new Color(0.6f, 0.6f, 0.7f);

        private GameObject actorGo;
        private GameObject birdPrefab;
        private Material birdMaterial;
        private StunAppearance appearance;
        private GameObject visual;
        private FakeAssets assets;
        private FlappyWingMountView view;

        private sealed class FakeAssets : IWingMountAssets
        {
            public readonly Dictionary<string, MountLoad> State = new Dictionary<string, MountLoad>();
            public readonly List<string> Requested = new List<string>();
            public GameObject Prefab;
            public MountLoad Poll(string address, out GameObject prefab)
            {
                if (Requested.Contains(address) == false) Requested.Add(address);
                var s = State.TryGetValue(address, out var v) ? v : MountLoad.Loading;
                prefab = s == MountLoad.Ready ? Prefab : null;
                return s;
            }
            public void ReleaseAll() { }
        }

        private sealed class FakeWorld : GameFramework.World.IWorld
        {
            public GameFramework.World.EntityRegistry EntityRegistry => null;
            public GameFramework.World.WorldEventBuffer EventBuffer => null;
            public void Tick(long tick, float deltaTime) { }
            public long GameplayStartTick { get; set; } = long.MaxValue;
            public void SaveState(long tick) { }
            public bool LoadState(long tick) => false;
            public long? FirstSavedTick => null;
            public long? LatestSavedTick => null;
            public bool TryGetSavedMotion(long tick, string entityId, out GameFramework.Netcode.EntitySnapshot motion) { motion = default; return false; }
        }

        private sealed class FakePlayerContext : IPlayerContext
        {
            public GameFramework.ISession session { get; set; }
            public string entityId { get; set; }
            public LOPActor actor { get; set; }
        }

        private sealed class FixedRenderClock : EntityRenderClock
        {
            public FixedRenderClock(IPlayerContext context) : base(context, null, null, null) { }
            public override long TickFor(string entityId) => 0;
        }

        private void Build(Dictionary<string, string> slots)
        {
            var registry = new GameFramework.World.EntityRegistry();
            var entity = new GameFramework.World.Entity("1");
            entity.Add(new PlayerLook(slots, "p", 1));
            registry.Add(entity);

            actorGo = new GameObject("Actor_1");
            var entityView = actorGo.AddComponent<LOPEntityView>();
            var actor = actorGo.AddComponent<LOPActor>();
            actor.SetEntityId("1");
            actor.SetView(entityView);
            appearance = actorGo.AddComponent<StunAppearance>();
            appearance.SetEntity(actor);
            visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ChibiPath));
            visual.transform.SetParent(actorGo.transform, false);
            typeof(LOPEntityView).GetField("_visualGameObject", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(entityView, visual);
            var actors = new ActorRegistry();
            actors.Add(actor);

            birdMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Bird", color = Color.yellow };
            birdPrefab = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            birdPrefab.name = "BirdPrefab";
            birdPrefab.GetComponent<Renderer>().sharedMaterial = birdMaterial;
            assets = new FakeAssets { Prefab = birdPrefab };

            var catalog = new CosmeticCatalog(TestEconomyTables.Cosmetics, TestEconomyTables.CosmeticSlots, TestEconomyTables.Currencies);
            var palette = new AppearanceColorPalette(TestEconomyTables.AppearanceColors);
            var config = new FlappyConfig(forwardSpeed: 4.5f, flapImpulse: 10.125f, gravity: 33.75f, maxFallSpeed: 11.25f,
                                          bodyRadius: 0.45f, bodyHeight: 0.9f, restitution: 0.35f, stunTime: 1.2f, invulnTime: 0.6f,
                                          dashMult: 2.2f, dashDuration: 0.48f, dashChargeBase: 0f, dashChargeDive: 1.3f);
            view = new FlappyWingMountView(actors, registry, new FakeWorld(), new FixedRenderClock(new FakePlayerContext { entityId = "1" }),
                                           catalog, palette, config, assets);
        }

        [TearDown]
        public void TearDown()
        {
            view?.Dispose();
            if (actorGo != null) Object.DestroyImmediate(actorGo);
            if (birdPrefab != null) Object.DestroyImmediate(birdPrefab);
            if (birdMaterial != null) Object.DestroyImmediate(birdMaterial);
        }

        private Transform Model => visual.transform.Find(ChibiRig.ModelChildName);
        private Transform Mount => visual.transform.Find("WingMount");

        [Test]
        public void 모자를_낀_사람은_플래피에서도_모자가_보인다()
        {
            Build(new Dictionary<string, string> { { "hat", "hat_cube_red" } });
            view.LateTick();
            bool hasHat = false;
            foreach (var t in visual.GetComponentsInChildren<Transform>(true)) hasHat |= t.name == "Look_hat";
            Assert.IsTrue(hasHat, "룩의 모자가 치비에 입혀져야 한다");
        }

        [Test]
        public void 장착한_새를_불러_붙이고_붙기_전엔_치비를_숨긴다()
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            view.LateTick();
            Assert.AreEqual(Blue, assets.Requested[0]);
            Assert.IsFalse(Model.gameObject.activeSelf, "새가 오기 전엔 치비를 숨긴다");
            Assert.IsNull(Mount);

            assets.State[Blue] = MountLoad.Ready;
            view.LateTick();
            Assert.IsNotNull(Mount);
            Assert.IsTrue(Model.gameObject.activeSelf);
        }

        [Test]
        public void 새를_못_불러오면_옛_새로_대신_태운다()
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            assets.State[Blue] = MountLoad.Failed;
            assets.State[FlappyWingMountView.FallbackAddress] = MountLoad.Ready;
            view.LateTick();
            view.LateTick();
            CollectionAssert.Contains(assets.Requested, FlappyWingMountView.FallbackAddress);
            Assert.IsNotNull(Mount, "옛 새라도 태운다 — 맨몸 치비가 공 위에 서 있지 않게");
            Assert.IsTrue(Model.gameObject.activeSelf);
        }

        [Test]
        public void 둘_다_못_불러오면_치비라도_보인다()
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            assets.State[Blue] = MountLoad.Failed;
            assets.State[FlappyWingMountView.FallbackAddress] = MountLoad.Failed;
            view.LateTick();
            view.LateTick();
            Assert.IsTrue(Model.gameObject.activeSelf, "영영 숨기지 않는다");
        }

        [Test]
        public void 기절_중에_붙은_새와_모자도_기절색이_된다()
        {
            Build(new Dictionary<string, string> { { "hat", "hat_cube_red" }, { "wing_mount", "wing_bird_blue" } });
            view.LateTick();                       // 입히고 새를 부른다(아직 안 옴)
            appearance.SetState(StunVisual.Stunned);
            assets.State[Blue] = MountLoad.Ready;
            view.LateTick();                       // 새가 붙는다

            var bird = Mount.GetComponentInChildren<Renderer>();
            Assert.AreEqual(StunColor.r, bird.sharedMaterial.color.r, 1e-3f);
            Transform hat = null;
            foreach (var t in visual.GetComponentsInChildren<Transform>(true)) if (t.name == "Look_hat") hat = t;
            Assert.AreEqual(StunColor.r, hat.GetComponent<Renderer>().sharedMaterial.color.r, 1e-3f);
        }

        //  뿌리 방향과 상관없이 새는 진행 방향(+x)을 본다 — 뿌리 각도에 따라 갑자기 튀지 않는다.
        [TestCase(0f)]
        [TestCase(0.5f)]
        [TestCase(30f)]
        [TestCase(180f)]
        public void 뿌리가_어느_쪽을_봐도_새는_진행_방향을_본다(float rootYaw)
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            visual.transform.rotation = Quaternion.Euler(0f, rootYaw, 0f);
            assets.State[Blue] = MountLoad.Ready;
            view.LateTick();
            view.LateTick();
            Assert.Less(Vector3.Angle(Mount.right, Vector3.right), 1f, "새의 앞(+x)이 진행 방향");
            Assert.Less(Vector3.Angle(Model.forward, Vector3.right), 1f, "기수(치비 +z)도 진행 방향");
        }
    }
}
