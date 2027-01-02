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
            public readonly Dictionary<long, GameFramework.Netcode.EntitySnapshot> Motion = new Dictionary<long, GameFramework.Netcode.EntitySnapshot>();
            public bool TryGetSavedMotion(long tick, string entityId, out GameFramework.Netcode.EntitySnapshot motion) => Motion.TryGetValue(tick, out motion);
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
            public override double SecondsPerTick => secondsPerTick;
            public override double TimeFor(string entityId) => time;
            public double secondsPerTick;
            public double time;
        }

        private FixedRenderClock clock;
        private readonly FakeFlappyBirdLooks crashLooks = new FakeFlappyBirdLooks();
        private FlappyCrashReactions crashes;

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
            UnityEngine.Object.DestroyImmediate(birdPrefab.GetComponent<Collider>());   // 새 발밑의 땅으로 잡히지 않게
            birdPrefab.name = "BirdPrefab";
            birdPrefab.GetComponent<Renderer>().sharedMaterial = birdMaterial;
            assets = new FakeAssets { Prefab = birdPrefab };

            var catalog = new CosmeticCatalog(TestEconomyTables.Cosmetics, TestEconomyTables.CosmeticSlots, TestEconomyTables.Currencies);
            var appearanceCatalog = new AppearanceCatalog(TestEconomyTables.AppearanceColors, TestEconomyTables.AppearanceParts);
            var config = new FlappyConfig(forwardSpeed: 4.5f, flapImpulse: 10.125f, gravity: 33.75f, maxFallSpeed: 11.25f,
                                          bodyRadius: 0.45f, bodyHeight: 0.9f, restitution: 0.35f, stunTime: 1.2f, invulnTime: 0.6f,
                                          dashMult: 2.2f, dashDuration: 0.48f, dashChargeBase: 0f, dashChargeDive: 1.3f);
            world = new FakeWorld();
            clock = new FixedRenderClock(new FakePlayerContext { entityId = "1" });
            view = new FlappyWingMountView(actors, registry, world, clock,
                                           catalog, appearanceCatalog, config, assets, crashes = new FlappyCrashReactions(crashLooks, registry, config));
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
        // ── 둥근 새(뼈대 있는 진짜 프리팹) ──

        private const float BirdYawDeg = FlappyRoundMountPose.BirdYaw;

        private void RideRound(bool started = false)
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            assets.Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Blue);
            if (started) world.GameplayStartTick = 0;
            assets.State[Blue] = MountLoad.Ready;
            view.LateTick(1f / 30f);
            view.LateTick(1f / 30f);
        }

        //  둥근 새의 기울기 — 새는 세로축으로 BirdYaw만큼 돌려 둔 위에 기운다.
        private float RoundTilt() =>
            Vector3.SignedAngle(Vector3.right, Mount.rotation * Quaternion.Inverse(Quaternion.Euler(0f, BirdYawDeg, 0f)) * Vector3.right, Vector3.forward);

        private static Transform BoneOf(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name && t.GetComponent<Renderer>() == null) return t;
            return null;
        }

        [Test]
        public void 둥근_새에는_고삐가_없다()
        {
            RideRound();
            foreach (var t in visual.GetComponentsInChildren<Transform>(true)) StringAssert.DoesNotContain("Rein", t.name);
        }

        //  엎드려 새 목을 안는다 — 머리가 엉덩이보다 앞이고, 높이는 거의 같다(걸터앉으면 머리가 0.3 m쯤 위).
        [Test]
        public void 둥근_새의_기수는_엎드려_새_목을_안는다()
        {
            RideRound(started: true);
            var hips = RiderAnimator.GetBoneTransform(HumanBodyBones.Hips).position;
            var head = RiderAnimator.GetBoneTransform(HumanBodyBones.Head).position;
            Assert.Greater(head.x - hips.x, 0.1f, "머리 " + head.ToString("F3") + " / 엉덩이 " + hips.ToString("F3"));
            Assert.Less(Mathf.Abs(head.y - hips.y), 0.15f, "머리 " + head.ToString("F3") + " / 엉덩이 " + hips.ToString("F3"));
        }

        [Test]
        public void 날개_뼈가_퍼덕인다()
        {
            RideRound(started: true);
            var wing = BoneOf(Mount, "WingL");
            Assert.IsNotNull(wing);
            var before = wing.localRotation;
            view.LateTick(0.05f);
            Assert.Greater(Quaternion.Angle(before, wing.localRotation), 1f);
        }

        //  안장도 뼈대도 없는 옛 플래피 새(대체 새)에는 엎드린 자세가 맞지 않는다 — 걸터앉는다(머리가 엉덩이보다 확실히 위).
        [Test]
        public void 대체_새에는_옛_걸터앉기_자세()
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            world.GameplayStartTick = 0;
            assets.State[Blue] = MountLoad.Failed;
            assets.State[FlappyWingMountView.FallbackAddress] = MountLoad.Ready;   // 가짜 자산 = 공 모양(뼈대 없음)
            for (int i = 0; i < 4; i++) view.LateTick(1f / 30f);
            var hips = RiderAnimator.GetBoneTransform(HumanBodyBones.Hips).position;
            var head = RiderAnimator.GetBoneTransform(HumanBodyBones.Head).position;
            Assert.Greater(head.y - hips.y, 0.2f);
        }

        //  머리 판정 원이 없으면(원 하나 판정) 내 새도 그림 쪽 기울기를 쓴다 — 출발 전엔 기울지 않는다.
        [Test]
        public void 머리_없는_내_새도_출발_전엔_기울지_않는다()
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            assets.Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Blue);
            entity.Add(new GameFramework.World.Simulated());
            assets.State[Blue] = MountLoad.Ready;
            for (int i = 0; i < 30; i++)
            {
                visual.transform.position = new Vector3(0f, i * 0.2f, 0f);   // 오르는 중이어도
                view.LateTick(1f / 30f);
            }
            Assert.AreEqual(0f, RoundTilt(), 0.5f);
        }

        //  오래 타도 자세가 쌓여 달아나지 않는다(옛 걸터앉기에서 수백만 m 달아난 적이 있다).
        [Test]
        public void 둥근_새에서_오래_타도_기수가_달아나지_않는다()
        {
            RideRound(started: true);
            var restHips = RiderAnimator.GetBoneTransform(HumanBodyBones.Hips).position - (visual.transform.position + new Vector3(0f, 0.45f, 0f));
            float maxTilt = 0f;
            for (int i = 0; i < 300; i++)
            {
                visual.transform.position = new Vector3(0f, Mathf.Sin(i * 0.4f) * 0.5f, 0f);
                view.LateTick(1f / 30f);
                maxTilt = Mathf.Max(maxTilt, Mathf.Abs(RoundTilt()));
            }
            Assert.Greater(maxTilt, 5f, "기울기가 안 바뀌어 이 시험이 지키는 상황이 안 생겼다");

            // 멈춰서 기울기가 0으로 돌아오면 엉덩이도 처음 자리(공 중심 기준)로 돌아와야 한다 — 조금씩 쌓이면 여기서 어긋난다.
            for (int i = 0; i < 120; i++) view.LateTick(1f / 30f);
            Assert.AreEqual(0f, RoundTilt(), 0.5f, "멈춘 뒤 기울기가 0으로 돌아오지 않아 비교할 수 없다");
            var after = RiderAnimator.GetBoneTransform(HumanBodyBones.Hips).position - (visual.transform.position + new Vector3(0f, 0.45f, 0f));
            Assert.Less(Vector3.Distance(after, restHips), 0.01f, "처음 " + restHips.ToString("F3") + " / 나중 " + after.ToString("F3"));
        }

        [TestCase(0f)]
        [TestCase(30f)]
        [TestCase(180f)]
        public void 뿌리가_어느_쪽을_봐도_둥근_새는_같은_쪽을_본다(float rootYaw)
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            assets.Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Blue);
            visual.transform.rotation = Quaternion.Euler(0f, rootYaw, 0f);
            assets.State[Blue] = MountLoad.Ready;
            view.LateTick();
            view.LateTick();
            Assert.Less(Vector3.Angle(Mount.right, Quaternion.Euler(0f, BirdYawDeg, 0f) * Vector3.right), 1f, "새는 진행 방향에서 카메라 쪽으로 돌려 둔 그대로");
            var head = RiderAnimator.GetBoneTransform(HumanBodyBones.Head).position;
            var hips = RiderAnimator.GetBoneTransform(HumanBodyBones.Hips).position;
            Assert.Greater(head.x - hips.x, 0.1f, "기수도 진행 방향(+x)으로 엎드림");
        }

        //  내 새는 그려진 높이가 아니라 시뮬 속도로 기운다 — 보정 때 그림이 몇 cm 튀어도 부리가 따라 튀지 않게.
        [Test]
        public void 내_새_기울기는_그려진_높이가_아니라_시뮬_속도를_따른다()
        {
            RideRound(started: true);
            entity.Add(new GameFramework.World.Simulated());
            entity.Add(new GameFramework.World.Velocity { Linear = new System.Numerics.Vector3(4.5f, -8f, 0f) });   // 떨어지는 중
            for (int i = 0; i < 30; i++)
            {
                visual.transform.position = new Vector3(0f, i * 0.3f, 0f);   // 그림은 오르는 것처럼(보정으로 위로 튐)
                view.LateTick(1f / 30f);
            }
            Assert.Less(RoundTilt(), -5f, "떨어지는 새는 부리가 아래로");
        }

        //  시뮬 속도(떨어짐)와 그린 움직임(오름)을 엇갈려 둔다 — 결승 분기가 빠지면 어느 속도를 쓰든 0°가 아니다.
        //  결승 전(대조)은 같은 입력에서 시뮬 속도 쪽(부리 아래)으로 기운다.
        [TestCase(true)]
        [TestCase(false)]
        public void 결승한_내_새는_기울지_않는다(bool finished)
        {
            RideRound(started: true);
            entity.Add(new GameFramework.World.Simulated());
            entity.Add(new GameFramework.World.Velocity { Linear = new System.Numerics.Vector3(4.5f, -8f, 0f) });
            if (finished) entity.Add(new FinishState { FinishedTick = 10 });
            for (int i = 0; i < 30; i++)
            {
                visual.transform.position = new Vector3(0f, i * 0.3f, 0f);
                view.LateTick(1f / 30f);
            }
            if (finished) Assert.AreEqual(0f, RoundTilt(), 0.5f);
            else Assert.Less(RoundTilt(), -5f, "결승 전엔 그림이 올라도 시뮬 속도대로 부리가 아래");
        }

        //  날개 박자도 기울기와 같은 속도로 — 내 새는 시뮬 속도(보정으로 그림이 튀어도 박자가 안 바뀐다), 남의 새는 그린 움직임.
        [TestCase(true, 10f, -0.3f, true)]
        [TestCase(true, -8f, 0.3f, false)]
        [TestCase(false, -8f, 0.3f, true)]
        public void 날갯짓_빠르기는_기울기와_같은_속도를_따른다(bool simulated, float simVy, float drawnStep, bool fast)
        {
            RideRound(started: true);
            if (simulated) entity.Add(new GameFramework.World.Simulated());
            entity.Add(new GameFramework.World.Velocity { Linear = new System.Numerics.Vector3(4.5f, simVy, 0f) });
            var wing = BoneOf(Mount, "WingL");
            var rest = BoneOf(AssetDatabase.LoadAssetAtPath<GameObject>(Blue).transform, "WingL").localRotation;
            int flips = 0;
            float prev = 0f;
            for (int i = 0; i < 60; i++)
            {
                visual.transform.position = new Vector3(0f, i * drawnStep, 0f);
                view.LateTick(1f / 30f);
                float a = Mathf.DeltaAngle(0f, (Quaternion.Inverse(rest) * wing.localRotation).eulerAngles.z);
                if (i > 0 && Mathf.Sign(a) != Mathf.Sign(prev)) flips++;
                prev = a;
            }
            // 2초 동안 빠르면(24/초) 15번쯤, 느리면(9/초) 6번쯤 위아래가 바뀐다.
            if (fast) Assert.Greater(flips, 10, "빠르게 퍼덕여야 — 바뀐 횟수 " + flips);
            else Assert.Less(flips, 9, "느리게 퍼덕여야 — 바뀐 횟수 " + flips);
        }

        //  그림 뿌리 크기가 1이 아니어도 — 별·화살표는 "뿌리 + 공 반지름(크기 안 곱함)"을 기준으로 머리 높이를 더한다. 그 기준으로 맞아야 한다.
        [TestCase(true)]
        [TestCase(false)]
        public void 그림_크기가_달라도_머리_꼭대기_높이는_실제_기수_머리와_맞는다(bool round)
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            world.GameplayStartTick = 0;
            visual.transform.localScale = Vector3.one * 1.3f;
            if (round) assets.Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Blue);
            assets.State[Blue] = MountLoad.Ready;   // 가짜 자산(공 모양) = 걸터앉기
            for (int i = 0; i < 4; i++) view.LateTick(1f / 30f);

            float ballTop = visual.transform.position.y + 0.9f;
            float measured = MountSilhouette.HighestY(new[] { Model.gameObject }) - ballTop;
            Assert.AreEqual(measured, FlappyMountHead.TopAboveBallOf(visual.transform), 0.015f, "잰 머리 꼭대기 " + measured.ToString("F3"));
        }

        //  날다가 외형(몸)이 통째로 바뀌어도 바뀐 첫 프레임부터 머리 높이가 새 몸의 그림과 맞는다.
        [Test]
        public void 날다가_몸이_바뀌어도_첫_프레임부터_머리_높이가_그림과_맞는다()
        {
            RideRound(started: true);
            for (int i = 0; i < 20; i++)
            {
                visual.transform.position = new Vector3(0f, i * 0.3f, 0f);
                view.LateTick(1f / 30f);
            }
            var entityView = actorGo.GetComponent<LOPEntityView>();
            var y = visual.transform.position.y;
            visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ChibiPath));
            visual.transform.SetParent(actorGo.transform, false);
            visual.transform.position = new Vector3(0f, y + 0.3f, 0f);
            typeof(LOPEntityView).GetField("_visualGameObject", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(entityView, visual);
            view.LateTick(1f / 30f);

            Assert.IsNotNull(Mount, "바뀐 첫 프레임에 새가 붙어 있어야 비교가 된다");
            float measured = MountSilhouette.HighestY(new[] { Model.gameObject }) - (visual.transform.position.y + 0.9f);
            Assert.AreEqual(measured, FlappyMountHead.TopAboveBallOf(visual.transform), 0.015f, "잰 머리 꼭대기 " + measured.ToString("F3"));
        }

        //  몸마다 머리 뼈에서 정수리까지 거리가 다르다(RodinA는 0.11 m 높다) — 몸이 둔 정수리 자리(HatAnchor)를 따른다.
        [TestCase(true)]
        [TestCase(false)]
        public void 머리_꼭대기_높이는_몸의_정수리_자리를_따른다(bool round)
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            world.GameplayStartTick = 0;
            if (round) assets.Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Blue);
            assets.State[Blue] = MountLoad.Ready;
            for (int i = 0; i < 4; i++) view.LateTick(1f / 30f);
            float before = FlappyMountHead.TopAboveBallOf(visual.transform);

            var hat = RiderAnimator.GetBoneTransform(HumanBodyBones.Head).Find(ChibiHeadSpots.HatAnchorName);
            var lift = new Vector3(0f, 0.11f, 0f);
            float expected = hat.TransformVector(lift).y;   // 정수리를 자기 위쪽으로 0.11 m 올린 만큼의 월드 높이
            hat.localPosition += hat.localRotation * lift;   // 정수리 자리의 위(+Y)로 — 머리 뼈 축(위 = −X)과 다르다
            view.LateTick(1f / 30f);

            Assert.Greater(expected, 0.05f, "정수리가 위로 올라가는 경우여야 비교가 된다");
            Assert.AreEqual(before + expected, FlappyMountHead.TopAboveBallOf(visual.transform), 0.005f);
        }

        //  정수리 자리가 없는 몸(사람형이어도)은 머리 뼈 모양을 모른다 — 자세별 고정값을 쓴다(치비에서 잰 점을 다른 뼈에 대지 않는다).
        [TestCase(true)]
        [TestCase(false)]
        public void 정수리_자리가_없는_몸은_자세별_고정값(bool round)
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            world.GameplayStartTick = 0;
            Object.DestroyImmediate(ChibiRig.AnimatorOf(visual).GetBoneTransform(HumanBodyBones.Head).Find(ChibiHeadSpots.HatAnchorName).gameObject);
            if (round) assets.Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Blue);
            assets.State[Blue] = MountLoad.Ready;
            for (int i = 0; i < 30; i++)
            {
                visual.transform.position = new Vector3(0f, i * 0.3f, 0f);   // 기울어 있어도
                view.LateTick(1f / 30f);
            }
            float expected = round ? FlappyWingMountView.HeadTopAboveBall : FlappyWingMountView.SeatedHeadTopAboveBall;
            Assert.AreEqual(expected, FlappyMountHead.TopAboveBallOf(visual.transform), 1e-4f);
        }

        //  날개 박자도 그리는 시각(한 틱 뒤)의 시뮬 속도로 — 최신 틱은 막 날갯짓했어도 그리는 시각엔 아직 떨어지는 중.
        [Test]
        public void 내_새_날갯짓_빠르기는_그리는_시각의_시뮬_속도를_따른다()
        {
            RideRound(started: true);
            entity.Add(new GameFramework.World.Simulated());
            entity.Add(new GameFramework.World.Velocity { Linear = new System.Numerics.Vector3(4.5f, 10f, 0f) });
            clock.secondsPerTick = 0.1;
            clock.time = 1.05;
            var falling = new System.Numerics.Vector3(4.5f, -8f, 0f);
            world.Motion[9] = new GameFramework.Netcode.EntitySnapshot(9, default, System.Numerics.Quaternion.Identity, falling);
            world.Motion[10] = new GameFramework.Netcode.EntitySnapshot(10, default, System.Numerics.Quaternion.Identity, falling);
            var wing = BoneOf(Mount, "WingL");
            var rest = BoneOf(AssetDatabase.LoadAssetAtPath<GameObject>(Blue).transform, "WingL").localRotation;
            int flips = 0;
            float prev = 0f;
            for (int i = 0; i < 60; i++)
            {
                view.LateTick(1f / 30f);
                float a = Mathf.DeltaAngle(0f, (Quaternion.Inverse(rest) * wing.localRotation).eulerAngles.z);
                if (i > 0 && Mathf.Sign(a) != Mathf.Sign(prev)) flips++;
                prev = a;
            }
            Assert.Less(flips, 9, "느리게 퍼덕여야 — 바뀐 횟수 " + flips);
        }

        //  기절 별·내 새 화살표가 기수 머리 꼭대기에 맞춰 돈다 — 둥근 새(엎드림)와 대체 새(걸터앉음)는 머리 높이가 다르다.
        [TestCase(true)]
        [TestCase(false)]
        public void 머리_꼭대기_높이는_실제_기수_머리와_맞는다(bool round)
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            world.GameplayStartTick = 0;
            if (round)
            {
                assets.Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Blue);
                assets.State[Blue] = MountLoad.Ready;
            }
            else
            {
                assets.State[Blue] = MountLoad.Failed;
                assets.State[FlappyWingMountView.FallbackAddress] = MountLoad.Ready;   // 가짜 자산 = 공 모양(뼈대 없음)
            }
            for (int i = 0; i < 4; i++) view.LateTick(1f / 30f);

            float ballTop = visual.transform.position.y + 0.9f;
            float measured = MountSilhouette.HighestY(new[] { Model.gameObject }) - ballTop;
            Assert.AreEqual(measured, FlappyMountHead.TopAboveBallOf(visual.transform), 0.05f, "잰 머리 꼭대기 " + measured.ToString("F3"));
        }

        //  새가 기울면 기수 머리도 공 중심을 축으로 같이 돈다 — 별·화살표도 그 높이를 따라야 머리에 묻히거나 뜨지 않는다.
        [TestCase(true, 0.3f)]
        [TestCase(true, -0.3f)]
        [TestCase(false, 0.3f)]
        [TestCase(false, -0.3f)]
        [TestCase(true, 0.6f)]    // 기울기 한도(±25°)까지
        [TestCase(true, -0.6f)]
        [TestCase(false, 0.6f)]
        [TestCase(false, -0.6f)]
        public void 기울어도_머리_꼭대기_높이는_실제_기수_머리와_맞는다(bool round, float step)
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            world.GameplayStartTick = 0;
            if (round) assets.Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Blue);
            assets.State[Blue] = MountLoad.Ready;   // 가짜 자산(공 모양) = 걸터앉기
            for (int i = 0; i < 30; i++)
            {
                visual.transform.position = new Vector3(0f, i * step, 0f);
                view.LateTick(1f / 30f);
            }
            float tilt = round ? RoundTilt() : DrawnTilt();
            Assert.Greater(Mathf.Abs(tilt), 10f, "기울지 않아 이 시험이 지키는 상황이 안 생겼다: " + tilt);

            float ballTop = visual.transform.position.y + 0.9f;
            float measured = MountSilhouette.HighestY(new[] { Model.gameObject }) - ballTop;
            // 기울기 0 값(0.11·0.73)과 3~12 cm 차이 — 허용치가 그보다 작아야 "안 돈다"를 잡는다. 실측과 공식은 1 cm 안.
            Assert.AreEqual(measured, FlappyMountHead.TopAboveBallOf(visual.transform), 0.015f,
                            "기울기 " + tilt.ToString("F1") + "° 잰 머리 꼭대기 " + measured.ToString("F3"));
        }

        //  두 캐릭터는 머리 모양이 다르다 — 고른 캐릭터의 머리에 맞아야 별이 머리에 묻히거나 뜨지 않는다.
        [TestCase(true, 0f)]
        [TestCase(true, 0.6f)]
        [TestCase(true, -0.6f)]
        [TestCase(false, 0f)]
        [TestCase(false, 0.6f)]
        [TestCase(false, -0.6f)]
        [TestCase(true, 0f, "Boy", "Girl")]
        [TestCase(true, 0f, "Girl", "Boy")]
        public void 머리_모양이_무엇이든_머리_꼭대기_높이가_실제_머리와_맞는다(bool round, float step, string face = "Girl", string hair = "Girl")
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            ChibiBodyStyles.Apply(visual, new ChibiParts("Girl", face, hair, null));
            world.GameplayStartTick = 0;
            if (round) assets.Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Blue);
            assets.State[Blue] = MountLoad.Ready;
            for (int i = 0; i < 30; i++)
            {
                visual.transform.position = new Vector3(0f, i * step, 0f);
                view.LateTick(1f / 30f);
            }
            float measured = MountSilhouette.HighestY(new[] { Model.gameObject }) - (visual.transform.position.y + 0.9f);
            Assert.AreEqual(measured, FlappyMountHead.TopAboveBallOf(visual.transform), 0.015f, "잰 머리 꼭대기 " + measured.ToString("F3"));
        }

        //  내 새의 그림은 한 틱 뒤 시각에 그려진다 — 기울기도 그 시각의 시뮬 속도로. 최신 틱 속도를 쓰면 날갯짓에 부리가 먼저 든다.
        [Test]
        public void 내_새_기울기는_그리는_시각의_시뮬_속도를_따른다()
        {
            RideRound(started: true);
            entity.Add(new GameFramework.World.Simulated());
            entity.Add(new GameFramework.World.Velocity { Linear = new System.Numerics.Vector3(4.5f, 10f, 0f) });   // 최신 틱: 막 날갯짓
            clock.secondsPerTick = 0.1;
            clock.time = 1.05;   // 그리는 틱 = 10.5 − 1 = 9.5 → 9·10 사이
            var falling = new System.Numerics.Vector3(4.5f, -8f, 0f);
            world.Motion[9] = new GameFramework.Netcode.EntitySnapshot(9, default, System.Numerics.Quaternion.Identity, falling);
            world.Motion[10] = new GameFramework.Netcode.EntitySnapshot(10, default, System.Numerics.Quaternion.Identity, falling);
            for (int i = 0; i < 30; i++) view.LateTick(1f / 30f);
            Assert.Less(RoundTilt(), -5f, "그리는 시각엔 아직 떨어지는 중");
        }

        //  남의 새의 Velocity는 스폰·스냅 값이라 그린 움직임과 맞지 않는다 — 그린 높이로 기운다.
        [Test]
        public void 남의_새는_그린_움직임으로_기운다()
        {
            RideRound(started: true);
            entity.Add(new GameFramework.World.Velocity { Linear = new System.Numerics.Vector3(4.5f, -8f, 0f) });
            for (int i = 0; i < 30; i++)
            {
                visual.transform.position = new Vector3(0f, i * 0.3f, 0f);
                view.LateTick(1f / 30f);
            }
            Assert.Greater(RoundTilt(), 5f);
        }

        //  고른 새·대체 새 둘 다 못 불러오면 새 없이 걸터앉은 자세로 간다 — 별·화살표도 걸터앉은 머리 높이.
        [Test]
        public void 새를_둘_다_못_불러오면_머리_높이는_걸터앉은_값()
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            assets.State[Blue] = MountLoad.Failed;
            assets.State[FlappyWingMountView.FallbackAddress] = MountLoad.Failed;
            for (int i = 0; i < 3; i++) view.LateTick(1f / 30f);
            Assert.IsNull(Mount);
            float measured = MountSilhouette.HighestY(new[] { Model.gameObject }) - (visual.transform.position.y + 0.9f);
            Assert.AreEqual(FlappyWingMountView.SeatedHeadTopAboveBall, measured, 0.05f, "걸터앉은 높이인지(엎드림 0.11과 구별)");
            Assert.AreEqual(measured, FlappyMountHead.TopAboveBallOf(visual.transform), 0.015f);
        }
    
        // ── 표정(spec 2026-12-18 §4.3) ──

        private sealed class FakeLooks : IFlappyBirdLooks
        {
            public string Id = "1";
            public bool Mine = true;
            public bool Stunned;
            public System.Func<Transform> Visual;
            public void Fill(List<FlappyBirdLook> into)
            {
                into.Clear();
                into.Add(new FlappyBirdLook(Id, Mine, Stunned, Visual()));
            }
        }

        private FlappyMountFaceView faceView;
        private FakeLooks looks;

        private static readonly FlappyConfig FaceConfig = new FlappyConfig(forwardSpeed: 4.5f, flapImpulse: 10.125f, gravity: 33.75f, maxFallSpeed: 11.25f,
            bodyRadius: 0.45f, bodyHeight: 0.9f, restitution: 0.35f, stunTime: 1.2f, invulnTime: 0.6f,
            dashMult: 2.2f, dashDuration: 0.48f, dashChargeBase: 0f, dashChargeDive: 1.3f);

        private void RideFace(bool mine = true, bool round = true)
        {
            Build(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            if (round) assets.Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Blue);
            world.GameplayStartTick = 0;
            assets.State[Blue] = MountLoad.Ready;
            looks = new FakeLooks { Mine = mine, Visual = () => visual.transform };
            var registry = (GameFramework.World.EntityRegistry)typeof(FlappyWingMountView)
                .GetField("entityRegistry", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(view);
            faceView = new FlappyMountFaceView(registry, world, clock, looks, FaceConfig, new FlappyMapRulesField(), crashes);
            Frames(2);
        }

        private void Frames(int n, float stepY = 0f)
        {
            for (int i = 0; i < n; i++)
            {
                if (stepY != 0f) visual.transform.position += new Vector3(0f, stepY, 0f);
                view.LateTick(1f / 60f);
                faceView.LateTick(1f / 60f);
            }
        }

        private void AssertOnlyFace(string face)
        {
            int on = 0;
            foreach (var r in Mount.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.StartsWith("Face") == false) continue;
                bool expected = r.name.StartsWith("Face" + face + "_");
                Assert.AreEqual(expected, r.gameObject.activeSelf, r.name);
                if (expected) on++;
            }
            Assert.Greater(on, 0);
        }

        private float JawAngle()
        {
            var jaw = BoneOf(Mount, "BeakLower");
            var rest = BoneOf(AssetDatabase.LoadAssetAtPath<GameObject>(Blue).transform, "BeakLower").localRotation;
            return Quaternion.Angle(rest, jaw.localRotation);
        }

        private ChibiExpression Chibi => visual.GetComponent<ChibiFace>().expression;

        [Test]
        public void 평상시엔_평상시_얼굴()
        {
            RideFace();
            Frames(10);
            AssertOnlyFace("Normal");
            Assert.Less(JawAngle(), 0.5f);
        }

        [Test]
        public void 기절하면_기절_얼굴만_켜지고_부리가_벌어진다()
        {
            RideFace();
            looks.Stunned = true;
            Frames(30);
            AssertOnlyFace("Dizzy");
            Assert.Greater(JawAngle(), 20f, "벌림 24°·비틂 16°");
            Assert.AreEqual(ChibiExpression.Dizzy, Chibi);
        }

        [Test]
        public void 부스트면_부스트_얼굴()
        {
            RideFace();
            entity.Add(new FlappyDash { DashRemaining = 0.4f });
            Frames(30);
            AssertOnlyFace("Boost");
            Assert.AreEqual(FlappyMountFaceRules.BoostJaw, JawAngle(), 1f);
            Assert.AreEqual(ChibiExpression.Surprise, Chibi);
        }

        //  벌린 아래 부리는 끝이 아래로 내려간다 — 축 방향이 뒤집히면 위 부리 쪽으로 접혀 들어간다.
        [Test]
        public void 부리는_아래로_벌어진다()
        {
            RideFace();
            float before = BeakTipY();
            entity.Add(new FlappyDash { DashRemaining = 0.4f });
            Frames(30);
            Assert.Less(BeakTipY(), before - 0.01f, "부리 끝이 내려가야 한다");
        }

        private float BeakTipY()
        {
            SkinnedMeshRenderer mesh = null;
            Transform bone = BoneOf(Mount, "BeakLower");
            foreach (var r in Mount.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.name == "BeakLower") mesh = r;
            int bi = System.Array.IndexOf(mesh.bones, bone);
            var m = bone.localToWorldMatrix * mesh.sharedMesh.bindposes[bi];
            //  부리 끝 = 뼈의 쉴 때 방향(로컬 +Y)으로 가장 먼 점 — 뼈 로컬에서 고르고 월드 높이를 잰다.
            var local = mesh.sharedMesh.bindposes[bi];
            Vector3 tip = Vector3.zero; float best = float.MinValue;
            foreach (var v in mesh.sharedMesh.vertices)
            {
                float along = local.MultiplyPoint3x4(v).y;
                if (along > best) { best = along; tip = v; }
            }
            return m.MultiplyPoint3x4(tip).y;
        }

        //  둥근 새는 몸짓·표정·별로 기절을 보여 준다 — 잿빛이 덮으면 표정이 안 읽힌다. 무적 깜빡임은 그대로.
        [Test]
        public void 둥근_새는_기절해도_제_색이고_무적이면_깜빡인다()
        {
            RideFace();
            var body = BodyRenderer();
            var original = body.sharedMaterial;
            appearance.SetState(StunVisual.Stunned);
            looks.Stunned = true;
            Frames(30);
            Assert.AreSame(original, body.sharedMaterial);
            Assert.AreEqual(StunVisual.Stunned, appearance.State, "남의 새 기절을 읽는 창구라 상태는 그대로 남아야 한다");
            appearance.SetState(StunVisual.Invulnerable);
            Assert.AreNotSame(original, body.sharedMaterial);
        }

        private Renderer BodyRenderer()
        {
            foreach (var r in Mount.GetComponentsInChildren<Renderer>(true)) if (r.name == "Body") return r;
            return null;
        }

        private void CrashFrames(bool stunned, int n)
        {
            crashLooks.Birds.Clear();
            crashLooks.Birds.Add(new FlappyBirdLook("1", true, stunned, visual.transform));
            for (int i = 0; i < n; i++)
            {
                crashes.LateTick(1f / 60f);
                view.LateTick(1f / 60f);
            }
        }

        [Test]
        public void 부딪히면_새와_기수가_함께_요동치고_풀리면_돌아온다()
        {
            RideRound(started: true);
            CrashFrames(false, 2);
            var rest = Mount.localScale;
            var hips = RiderAnimator.GetBoneTransform(HumanBodyBones.Hips).position;

            CrashFrames(true, 12);
            Assert.Less(Mount.localScale.x, rest.x * 0.8f, "벽에 박은 새는 앞뒤로 납작해진다");
            Assert.Greater(Vector3.Distance(hips, RiderAnimator.GetBoneTransform(HumanBodyBones.Hips).position), 0.05f);

            CrashFrames(true, 60);
            CrashFrames(false, 20);
            Assert.Less(Vector3.Distance(rest, Mount.localScale), 1e-3f);
            Assert.Less(Vector3.Distance(hips, RiderAnimator.GetBoneTransform(HumanBodyBones.Hips).position), 0.01f);
        }

        [Test]
        public void 바위에_맞으면_혹이_났다가_사라진다()
        {
            RideRound(started: true);
            CrashFrames(false, 2);
            var rock = new GameObject("Rock");
            try
            {
                rock.AddComponent<FlappyRockfall>();
                rock.AddComponent<SphereCollider>().radius = 0.5f;
                rock.transform.position = visual.transform.position + new Vector3(0f, 1.3f, 0f);
                Physics.SyncTransforms();
                CrashFrames(true, 45);
                var bump = Find(visual.transform, "CrashBump");
                Assert.IsNotNull(bump);
                Assert.IsTrue(bump.gameObject.activeSelf);
                Assert.IsNull(bump.GetComponent<Collider>(), "그림뿐이라 판정이 있으면 안 된다");
                CrashFrames(true, 27);
                CrashFrames(false, 20);
                Assert.IsFalse(bump.gameObject.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(rock);
            }
        }

        private static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        //  남의 새는 그린 움직임으로 — 꾸준히 빨리 떨어지면 당황, 한 프레임에 튄 높이(스냅 교정)는 속도로 치지 않는다.
        [TestCase(-0.13f, 40, "Panic")]
        [TestCase(-3f, 1, "Normal")]
        public void 남의_새는_그린_움직임으로(float stepY, int frames, string face)
        {
            RideFace(mine: false);
            Frames(frames, stepY);
            Frames(1);
            if (face == "Normal") AssertOnlyFace("Normal");
            else AssertOnlyFace(face);
        }

        [Test]
        public void 얼굴_묶음_없는_새는_치비만()
        {
            RideFace(round: false);
            looks.Stunned = true;
            Assert.DoesNotThrow(() => Frames(30));
            Assert.AreEqual(ChibiExpression.Dizzy, Chibi);
        }
    }
}
