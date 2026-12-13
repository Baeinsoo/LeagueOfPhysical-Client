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
        private FakeWorld world;
        private GameFramework.World.Entity entity;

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
            entity = new GameFramework.World.Entity("1");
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
            world = new FakeWorld();
            view = new FlappyWingMountView(actors, registry, world, new FixedRenderClock(new FakePlayerContext { entityId = "1" }),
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

        private Animator RiderAnimator => ChibiRig.AnimatorOf(visual);

        private void Ride()
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            assets.State[Blue] = MountLoad.Ready;
            view.LateTick();
            view.LateTick();
        }

        [Test]
        public void 기수는_무릎을_굽혀_새_등에_앉는다()
        {
            Ride();
            var a = RiderAnimator;
            var thigh = a.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position;
            var knee = a.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position;
            var foot = a.GetBoneTransform(HumanBodyBones.LeftFoot).position;
            Assert.Less(Vector3.Angle(thigh - knee, foot - knee), 140f, "서 있으면 무릎이 거의 펴진다(180°) — 앉으면 접힌다");
        }

        [Test]
        public void 기수_엉덩이는_새의_안장_자리에_온다()
        {
            var saddle = new GameObject("Saddle").transform;
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            saddle.SetParent(birdPrefab.transform, false);
            saddle.localPosition = new Vector3(-0.10f, 0.25f, 0f);
            assets.State[Blue] = MountLoad.Ready;
            view.LateTick();
            view.LateTick();

            // 새 원점 = 판정 공 중심(발밑 + 0.45), 새의 앞(+x) = 진행 방향. 새는 0.9배라 안장 자리도 0.9배,
            // 엉덩이는 안장보다 SeatLift만큼 위 — 몸통이 새 등 위로 드러나 "탄" 것으로 보이게.
            var seatLocal = (new Vector3(-0.10f, 0.25f, 0f) + new Vector3(0f, FlappyWingMountView.SeatLift, 0f)) * FlappyWingMountView.BirdScale;
            var expected = visual.transform.position + new Vector3(0f, 0.45f, 0f) + seatLocal;
            Assert.AreEqual(0.9f, Mount.localScale.x, 1e-4f, "새는 0.9배");
            var hips = RiderAnimator.GetBoneTransform(HumanBodyBones.Hips).position;
            Assert.Less(Vector3.Distance(hips, expected), 0.03f, "엉덩이 " + hips.ToString("F3") + " / 안장 " + expected.ToString("F3"));
        }

        //  출발 뒤엔 앞(+x, 진행 방향)으로 숙여 앉는다. 몸통 기준을 기울기가 섞인 값으로 잡았을 땐 뒤로 젖혀 홈 위로 떠 있었다(판에서 겪음).
        [Test]
        public void 출발하면_기수가_앞으로_숙여_앉는다()
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            world.GameplayStartTick = 0;
            assets.State[Blue] = MountLoad.Ready;
            for (int i = 0; i < 60; i++) view.LateTick(1f / 30f);   // 숙임은 시간에 걸쳐 다가간다 — 2초

            var hips = RiderAnimator.GetBoneTransform(HumanBodyBones.Hips).position;
            var head = RiderAnimator.GetBoneTransform(HumanBodyBones.Head).position;
            Assert.Greater(head.y - hips.y, 0.1f, "머리가 엉덩이 위 " + head.ToString("F3") + " / " + hips.ToString("F3"));
            Assert.Greater(head.x - hips.x, 0.05f, "머리가 엉덩이보다 앞(+x)");
        }

        //  기수 다리는 앞으로 걸쳐 새를 낀다 — 이 치비 뼈대는 허벅지 근육값이 음수일 때 앞이다(양수로 넣어 무릎 꿇은 자세가 됐었다).
        [Test]
        public void 기수_무릎은_엉덩이보다_앞에_있다()
        {
            Ride();
            var a = RiderAnimator;
            var hips = a.GetBoneTransform(HumanBodyBones.Hips).position;
            var knee = a.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position;
            Assert.Greater(knee.x - hips.x, 0.03f, "무릎 " + knee.ToString("F3") + " / 엉덩이 " + hips.ToString("F3"));
        }

        //  손에서 새 목까지 고삐 두 가닥 — 옆에서 볼 때 "새를 타고 있다"로 읽히는 신호.
        [Test]
        public void 고삐가_양손에서_새_목으로_이어진다()
        {
            Ride();
            var a = RiderAnimator;
            var reins = new List<Transform>();
            foreach (var t in Mount.GetComponentsInChildren<Transform>()) if (t.name == "Rein") reins.Add(t);
            Assert.AreEqual(2, reins.Count, "고삐 두 가닥");
            foreach (var (bone, rein) in new[] { (HumanBodyBones.LeftHand, reins[0]), (HumanBodyBones.RightHand, reins[1]) })
            {
                var hand = a.GetBoneTransform(bone).position;
                var end = rein.position - rein.up * rein.lossyScale.y;   // 원기둥 아래 끝 = 손 쪽
                Assert.Less(Vector3.Distance(end, hand), 0.03f, bone + " 손 " + hand.ToString("F3") + " / 고삐 끝 " + end.ToString("F3"));
            }
        }

        //  출발 전(카운트다운)에도 같은 숙인 자세 — 허리를 펴면 머리가 불쑥 솟아 둥근 모양이 깨진다(사용자 12-10).
        //  새가 붙자마자 숙인 채로 나타난다(서 있다가 숙이는 장면 없이).
        [Test]
        public void 출발_전에도_새가_붙자마자_숙여_앉아_있다()
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });   // GameplayStartTick = 아직 안 옴
            assets.State[Blue] = MountLoad.Ready;
            view.LateTick(1f / 30f);

            var hips = RiderAnimator.GetBoneTransform(HumanBodyBones.Hips).position;
            var head = RiderAnimator.GetBoneTransform(HumanBodyBones.Head).position;
            Assert.Greater(head.x - hips.x, 0.05f, "머리가 엉덩이보다 앞(+x) " + head.ToString("F3") + " / " + hips.ToString("F3"));
        }

        //  애니메이터가 뼈를 안 움직이는 프레임(화면 밖 컬링, 에디터 시험)에도 앉은 자세를 되읽어 쌓지 않는다 —
        //  쌓이면 몸통 위치가 프레임마다 밀려 수백만 m까지 달아났다(판에서 겪음).
        [Test]
        public void 숙인_채로_오래_타도_엉덩이가_안장에서_달아나지_않는다()
        {
            var saddle = new GameObject("Saddle").transform;
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            world.GameplayStartTick = 0;   // 출발 뒤 — 앞으로 숙인 자세
            saddle.SetParent(birdPrefab.transform, false);
            saddle.localPosition = new Vector3(-0.10f, 0.25f, 0f);
            assets.State[Blue] = MountLoad.Ready;
            float maxTilt = 0f;
            for (int i = 0; i < 200; i++)
            {
                visual.transform.position = new Vector3(0f, Mathf.Sin(i * 0.4f) * 0.5f, 0f);   // 오르내림 — 새 기울기가 매 프레임 바뀐다
                view.LateTick(1f / 30f);   // 에디터 시험의 Time.deltaTime은 0이라 그대로 두면 기울기가 안 바뀐다
                if (Mount != null) maxTilt = Mathf.Max(maxTilt, Mathf.Abs(DrawnTilt()));
            }
            Assert.Greater(maxTilt, 5f, "기울기가 한 번도 안 바뀌어 이 시험이 지키는 상황이 안 생겼다");

            // 기울기만큼 안장 자리도 돌지만 공 중심에서 0.3 m 안이다 — 달아나면 수 m를 넘는다.
            var ballCenter = visual.transform.position + new Vector3(0f, 0.45f, 0f);
            var hips = RiderAnimator.GetBoneTransform(HumanBodyBones.Hips).position;
            Assert.Less(Vector3.Distance(hips, ballCenter), 0.35f, "엉덩이 " + hips.ToString("F3"));
        }

        //  그린 새의 기울기(도) — 부리(+x)가 위로 들리면 +.
        private float DrawnTilt() => Vector3.SignedAngle(Vector3.right, Mount.right, Vector3.forward);

        //  내 새(시뮬하는 새)는 시뮬 기울기를 그대로 그린다 — 머리 판정 원이 그 각도로 돌므로 그림과 판정이 같다(spec 2026-12-10 §1.1).
        //  그림이 따로 기울기를 계산하면 판정 원에서 머리가 25 cm쯤 벗어났다(12-12 겹쳐 본 그림).
        [TestCase(-20f)]
        [TestCase(18f)]
        public void 시뮬하는_새는_시뮬_기울기_그대로_그린다(float tilt)
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            world.GameplayStartTick = 0;
            entity.Add(new GameFramework.World.Simulated());
            entity.Add(new FlappyHeadShape(new FlappyHead(0.31f, 0.70f, 0.07f)) { TiltDegrees = tilt });
            assets.State[Blue] = MountLoad.Ready;
            view.LateTick(1f / 30f);
            view.LateTick(1f / 30f);

            Assert.AreEqual(tilt, DrawnTilt(), 0.5f);
        }

        //  몸을 통째로 바꾸면(외형 교체) 새 자리를 다시 만든다 — 이전 자리의 자세 핸들러(네이티브)를 놓아야 한다.
        [Test]
        public void 몸이_바뀌면_이전_자세_핸들러를_놓는다()
        {
            Ride();
            Assert.AreEqual(1, view.LivePoseHandlers, "앉힌 기수의 핸들러");
            var entityView = actorGo.GetComponent<LOPEntityView>();
            visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ChibiPath));
            visual.transform.SetParent(actorGo.transform, false);
            typeof(LOPEntityView).GetField("_visualGameObject", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(entityView, visual);

            view.LateTick();
            view.LateTick();

            Assert.AreEqual(1, view.LivePoseHandlers, "옛 몸의 핸들러가 남았다");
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
            // 기수는 늘 앞으로 숙여 있으니 수평으로 눕혀 방향만 본다.
            Assert.Less(Vector3.Angle(Vector3.ProjectOnPlane(Model.forward, Vector3.up), Vector3.right), 1f, "기수(치비 +z)도 진행 방향");
        }
    }
}
