using System.Collections.Generic;
using GameFramework;
using MessagePipe;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 절벽 양궁의 관중석 — 양옆에 코드 인형 관중을 세우고, 경기에 반응하게 한다.
    /// 화살이 관중석에 실제로 꽂히면 가장 가까운 관객 머리에 화살을 붙인다. 모두 연출이다(판정 무관).
    /// 맵 씬이 뜬 뒤(<see cref="ArcheryCourse.SharedLane"/>이 생긴 뒤) 처음 도는 프레임에 만든다.
    /// </summary>
    public class ArcheryCrowdView : IStartable, System.IDisposable
    {
        private readonly ArcheryCourse course;
        private readonly ArcheryWorld world;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly ISubscriber<WorldEventBatchToC> batchSubscriber;
        private readonly ArcheryArrowLandings landings;
        private readonly IPlayerContext playerContext;
        private readonly ArcheryPlankBoard board;
        private readonly ArcheryShootOffNarrator narrator = new ArcheryShootOffNarrator();

        private ArcheryCrowdDriver driver;
        private System.IDisposable subscription;
        private GameObject root;
        private ArcheryCrowdLayout layout;
        private ArcheryCrowdDirector director;
        private Mesh arrowMesh;
        private readonly List<Fan> fans = new List<Fan>();
        private readonly List<Vector3> heads = new List<Vector3>();
        private readonly List<Collider> colliders = new List<Collider>();
        private readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();

        private bool hasIndex;
        private int lastIndex;

        private sealed class Fan
        {
            public Transform Root;
            public Transform LeftArm;
            public Transform RightArm;
            public Renderer Body;
            public Color Shirt;
            public bool Gray;
        }

        public ArcheryCrowdView(ArcheryCourse course, ArcheryWorld world, GameFramework.Runner.IRunner runner,
                                ISubscriber<WorldEventBatchToC> batchSubscriber, ArcheryArrowLandings landings,
                                IPlayerContext playerContext, ArcheryPlankBoard board, ArcheryShootOffHitView hitView)
        {
            this.hitView = hitView;
            this.course = course;
            this.world = world;
            this.runner = runner;
            this.batchSubscriber = batchSubscriber;
            this.landings = landings;
            this.playerContext = playerContext;
            this.board = board;
        }

        private readonly ArcheryShootOffHitView hitView;
        private ArcheryLine resultLine;
        private bool resultIsFinal;
        private bool rivalPerfect;
        private float reactAt = float.PositiveInfinity;

        public void Start()
        {
            subscription = batchSubscriber.Subscribe(OnWorldEventBatch);
            landings.Landed += OnLanded;
            hitView.Told += OnMyScore;
            board.Stepped += OnStepped;
            board.Fell += OnFell;
            board.Decided += OnDecided;
            driver = new GameObject(nameof(ArcheryCrowdDriver)).AddComponent<ArcheryCrowdDriver>();
            driver.View = this;
        }

        public void Dispose()
        {
            subscription?.Dispose();
            landings.Landed -= OnLanded;
            hitView.Told -= OnMyScore;
            board.Stepped -= OnStepped;
            board.Fell -= OnFell;
            board.Decided -= OnDecided;
            if (driver != null)
            {
                driver.View = null;
                Object.Destroy(driver.gameObject);
                driver = null;
            }
            foreach (var c in colliders)
            {
                landings.RemoveCrowdCollider(c);
            }
            colliders.Clear();
            if (root != null)
            {
                Object.Destroy(root);
                root = null;
            }
            foreach (var mat in materials.Values)
            {
                Object.Destroy(mat);
            }
            materials.Clear();
            if (arrowMesh != null) { Object.Destroy(arrowMesh); arrowMesh = null; }
            fans.Clear();
            heads.Clear();
        }

        public void Apply()
        {
            if (course.IsShootOff == false)
            {
                return;
            }
            if (root == null && TryBuild() == false)
            {
                return;   // 맵 씬이 아직 안 떴다 — 다음 프레임에 다시 본다
            }
            if (runner?.tickUpdater == null || runner.tickUpdater.interval <= 0d)
            {
                return;
            }

            float now = Time.time;
            //  세트는 합계가 화면에 뜬 다음에 — 만점이 나오거나 둘이 겨루면 더 늦게 뜬다.
            if (now >= reactAt && (course.IsSetLanes == false || board.SumsShown || board.Showing == false))
            {
                reactAt = float.PositiveInfinity;
                director?.OnResult(resultLine, resultIsFinal, now);
                if (rivalPerfect) { director?.React(ArcheryCrowdMood.Cheer, 0.6f, 1.2f, now); }
            }
            double interval = runner.tickUpdater.interval;
            long tick = (long)System.Math.Floor((runner.tickUpdater.elapsedTime - interval) / interval);
            long start = world.GameplayStartTick;
            int index = course.IndexAt(tick, start);
            bool inRound = index >= 0 && index < course.StepCount;

            //  마지막 라운드는 결과가 나올 때까지만 조용하다.
            bool hush = inRound && course.MultiplierAt(index) >= 2 && tick < course.RoundCloseTick(index, start);
            director.BaseMood = hush ? ArcheryCrowdMood.Hush : ArcheryCrowdMood.Idle;

            if (hasIndex && index != lastIndex && index >= course.StepCount && lastIndex >= 0 && lastIndex < course.StepCount)
            {
                director.OnMatchEnd(now);
            }
            hasIndex = true;
            lastIndex = index;

            for (int i = 0; i < fans.Count; i++)
            {
                Pose(i, now);
            }
        }

        private void Pose(int i, float now)
        {
            var fan = fans[i];
            var seat = layout.Seats[i];
            var pose = ArcheryCrowdPose.At(director.MoodOf(i, now), now, seat.Phase);
            fan.Root.position = seat.Position + Vector3.up * pose.Lift + (seat.Facing * Vector3.right) * pose.Sway;
            fan.LeftArm.localRotation = Quaternion.AngleAxis(-pose.LeftArmDegrees, Vector3.forward);
            fan.RightArm.localRotation = Quaternion.AngleAxis(pose.RightArmDegrees, Vector3.forward);
            if (pose.Gray != fan.Gray)
            {
                fan.Gray = pose.Gray;
                fan.Body.sharedMaterial = MaterialFor(pose.Gray ? ArcheryCrowdLayout.BooGray : fan.Shirt);
            }
        }

        private bool TryBuild()
        {
            var lane = course.SharedLane;
            if (lane.HasValue == false)
            {
                return false;
            }
            layout = ArcheryCrowdLayout.BuildFestival(lane.Value.ShooterPosition, lane.Value.Forward);
            director = new ArcheryCrowdDirector(layout.Seats.Count, () => Random.value);
            root = new GameObject("ArcheryCrowd");

            foreach (var step in layout.Steps)
            {
                var box = Part(PrimitiveType.Cube, root.transform, step.Size, ArcheryShapeBuilder.Hex(step.Size.y > 2f && step.Size.y < 3f || step.Size.y < 1f ? "#B07A45" : "#C38C54"),
                               keepCollider: true);
                box.SetPositionAndRotation(step.Center, step.Rotation);
                var collider = box.GetComponent<Collider>();
                colliders.Add(collider);
                landings.AddCrowdCollider(collider);
            }
            //  관중 키 높이의 안 보이는 상자 — 단 위로 날아온 화살도 관중석에 꽂힌 것으로 본다.
            foreach (var volume in layout.Volumes)
            {
                var go = new GameObject("CrowdVolume");
                go.transform.SetParent(root.transform, false);
                go.transform.SetPositionAndRotation(volume.Center, volume.Rotation);
                var collider = go.AddComponent<BoxCollider>();
                collider.size = volume.Size;
                colliders.Add(collider);
                landings.AddCrowdCollider(collider);
            }

            for (int i = 0; i < layout.Seats.Count; i++)
            {
                fans.Add(BuildFestivalFan(layout.Seats[i], i));
                heads.Add(layout.Seats[i].Position + Vector3.up * HeadHeight);
            }
            return true;
        }

        private const float HeadHeight = 1.65f;

        //  동글동글한 몸에 모자를 쓴 관객.
        private Fan BuildFestivalFan(ArcheryCrowdSeat seat, int index)
        {
            var fanRoot = new GameObject("Fan").transform;
            fanRoot.SetParent(root.transform, false);
            fanRoot.SetPositionAndRotation(seat.Position, seat.Facing);
            Color shirt = ArcheryCrowdLayout.FestivalShirts[seat.Shirt];
            Color skin = ArcheryCrowdLayout.FestivalSkins[seat.Skin];
            var hats = ArcheryCrowdLayout.FestivalHats;
            var body = Part(PrimitiveType.Sphere, fanRoot, new Vector3(1f, 1.44f, 0.92f), shirt);
            body.localPosition = new Vector3(0f, 0.7f, 0f);
            Part(PrimitiveType.Sphere, fanRoot, Vector3.one * 0.88f, skin).localPosition = new Vector3(0f, HeadHeight, 0f);
            Part(PrimitiveType.Sphere, fanRoot, new Vector3(0.96f, 0.6f, 0.96f), hats[index * 7 % hats.Length]).localPosition = new Vector3(0f, 1.9f, 0f);
            return new Fan { Root = fanRoot, LeftArm = Arm(fanRoot, -0.5f, skin), RightArm = Arm(fanRoot, 0.5f, skin), Body = body.GetComponent<Renderer>(), Shirt = shirt };
        }

        //  팔은 어깨를 축으로 돈다(0도 = 아래). 막대는 축에서 아래로 매달린다.
        private Transform Arm(Transform fanRoot, float x, Color skin)
        {
            var pivot = new GameObject("Arm").transform;
            pivot.SetParent(fanRoot, false);
            pivot.localPosition = new Vector3(x, 1.0f, 0f);
            var stick = Part(PrimitiveType.Cube, pivot, new Vector3(0.09f, 0.5f, 0.09f), skin);
            stick.localPosition = new Vector3(0f, -0.25f, 0f);
            return pivot;
        }

        //  위치는 부르는 쪽이 정한다.
        private Transform Part(PrimitiveType type, Transform parent, Vector3 scale, Color color,
                               bool keepCollider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            if (keepCollider == false)
            {
                //  관중 몸에 화살이 걸리면 땅으로 읽힌다 — 상자만 받는다. Destroy는 프레임 끝이라 먼저 끈다.
                var bodyCollider = go.GetComponent<Collider>();
                bodyCollider.enabled = false;
                Object.Destroy(bodyCollider);
            }
            go.transform.SetParent(parent, false);
            go.transform.localScale = scale;
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = MaterialFor(color);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        //  색깔당 재질 하나를 재사용한다 — SRP 배처가 묶어 그리도록 MaterialPropertyBlock 대신 sharedMaterial을 쓴다.
        private Material MaterialFor(Color color)
        {
            if (materials.TryGetValue(color, out var mat) == false)
            {
                mat = LOPToonMaterials.Create(color);
                materials[color] = mat;
            }
            return mat;
        }

        private void OnWorldEventBatch(WorldEventBatchToC msg)
        {
            foreach (var rec in msg.Events)
            {
                if (rec.EventCase == WorldEventToC.EventOneofCase.ArcheryRoundResult)
                {
                    var result = (ArcheryRoundResultEvent)WorldEventWire.FromWire(rec);
                    //  해설과 같은 분류 — 해설은 "접전"인데 관중은 "대역전"으로 반응하는 어긋남이 없게.
                    //  narrator는 라운드를 건너 연속 기록을 세므로, 관중석이 아직 없어도 항상 불러야 한다.
                    var line = narrator.LineFor(result, playerContext.entityId, out _, out _);
                    //  화살이 다 공개되기 전에 반응하면 결과가 샌다.
                    resultLine = line;
                    rivalPerfect = course.IsSetLanes && HasRivalPerfect(result);
                    resultIsFinal = result.multiplier >= 2;
                    reactAt = Time.time + (course.IsSetLanes ? SetReactAfter : ArcheryResultShow.RevealedAt(result.placements.Count) + 0.4f);
                }
            }
        }

        //  내 만점은 쏜 순간 이미 크게 환호했다.
        private bool HasRivalPerfect(ArcheryRoundResultEvent result)
        {
            foreach (var p in result.placements)
            {
                if (p.Points >= course.PerfectSum && p.ShooterId != playerContext.entityId) { return true; }
            }
            return false;
        }

        //  발판이 벌어질 때마다 숨을 들이켜고, 떨어지면 배꼽을 잡는다.
        private void OnStepped(int index)
        {
            if (board.IsSet && index > 0) { return; }   // 세트는 한 번에 벌어진다
            director?.React(ArcheryCrowdMood.Gasp, board.IsTenPush(index) || board.IsKeySet ? 0.9f : 0.35f, 0.6f, Time.time);
        }

        //  세트는 합계가 한꺼번에 뜬다.
        private const float SetReactAfter = 0.45f;

        //  화면에 내 점수가 뜨는 순간 같이 반응한다.
        private void OnMyScore(int points) => director?.OnBandHit(points, Time.time);

        private void OnFell(string id) => director?.React(ArcheryCrowdMood.Laugh, 0.85f, 1.8f, Time.time);

        private void OnDecided(string champion) => director?.OnMatchEnd(Time.time);

        private void OnLanded(ArcheryArrowLanding landing)
        {
            if (director == null)
            {
                return;
            }
            switch (landing.Kind)
            {
                case ArcheryLandingKind.Ground:
                    director.OnMiss(Time.time);
                    break;
                case ArcheryLandingKind.Crowd:
                    int victim = ArcheryCrowdLayout.NearestFree(heads, director.HasArrow, landing.Point);
                    if (victim >= 0)
                    {
                        director.OnCrowdHit(victim, Time.time);
                        StickArrowOnHead(fans[victim].Root);
                    }
                    break;
                case ArcheryLandingKind.Target:
                    if (landing.SplitArrow)
                    {
                        director.OnRobinHood(Time.time);
                    }
                    break;
            }
        }

        //  머리에 비스듬히 박힌 화살 — 촉은 머리 속, 대는 사수 쪽으로 튀어나온다.
        private void StickArrowOnHead(Transform fanRoot)
        {
            if (arrowMesh == null)
            {
                arrowMesh = ArcheryArrowMesh.Build();
            }
            var go = new GameObject("HeadArrow");
            go.transform.SetParent(fanRoot, false);
            go.transform.localPosition = new Vector3(0.05f, HeadHeight + 0.1f, 0f);
            go.transform.localRotation = Quaternion.LookRotation(new Vector3(0.3f, -0.4f, -1f));
            go.AddComponent<MeshFilter>().sharedMesh = arrowMesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var colors = new[] { new Color(0.92f, 0.78f, 0.52f), new Color(0.3f, 0.3f, 0.34f), new Color(1f, 0.25f, 0.3f) };
            renderer.sharedMaterials = new[] { MaterialFor(colors[0]), MaterialFor(colors[1]), MaterialFor(colors[2]) };
        }
    }
}
