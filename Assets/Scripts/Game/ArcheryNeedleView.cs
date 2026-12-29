using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 물풍선 양궁의 그림 — 머리 위 물풍선과 바늘 틀, 터질 때의 물벼락, 절벽에 남는 슬리퍼, 바다의 튜브와 상어 지느러미.
    /// 상태는 <see cref="ArcheryNeedleBoard"/>에서 읽기만 한다. 몸이 그 프레임에 놓인 뒤(리액션 2900)에 따라 붙는다.
    /// </summary>
    public sealed class ArcheryNeedleView : IStartable, System.IDisposable
    {
        //  정수리에서 잰 높이(m).
        private const float BalloonRadius = 0.38f;
        private const float BalloonCenter = 0.54f;
        private const float BalloonTop = BalloonCenter + BalloonRadius;
        private const float StepMeters = 0.07f;
        private const float NeedleLength = 0.34f;
        private const float PoleSide = -0.56f;
        private const float FallbackCrown = 1.9f;

        private readonly ArcheryCourse course;
        private readonly ActorRegistry actorRegistry;
        private readonly ArcheryNeedleBoard board;
        private readonly ArcheryShootOffResultTracker tracker;
        private readonly ArcheryShootOffCameraRig cameraRig;
        private readonly IPlayerContext playerContext;

        private readonly Dictionary<string, Rig> rigs = new Dictionary<string, Rig>();
        private readonly List<Burst> bursts = new List<Burst>();
        private readonly Stack<Burst> idleBursts = new Stack<Burst>();
        private readonly List<Material> materials = new List<Material>();
        private readonly List<Mesh> meshes = new List<Mesh>();
        private readonly List<string> roster = new List<string>();

        private ArcheryNeedleViewDriver driver;
        private Transform root, fin;
        private Material water, waterLight, foam, metal, wood, red, black, slipper;
        private Mesh cone, ring;
        private int builtSteps = -1;
        private Mesh notches, dangerNotches;
        private Vector3 finCenter;

        private sealed class Rig
        {
            public GameObject Root;
            public Transform Balloon, Skin, EyeL, EyeR, PupilL, PupilR, Mouth, Slider, Pole;
            public MeshFilter Notches, DangerNotches;
            public Transform Buoy, SlipperL, SlipperR;
            public GameObject Visual;
            public bool BodyHidden;
            public float Crown;
            public float Phase;
            public Vector3 Seat;
        }

        //  한 번 튀고 사라지는 물방울 무리.
        private sealed class Burst
        {
            public Transform Root;
            public Transform[] Drops;
            public Vector3[] Velocity;
            public Transform Blob, Foam;
            public float BornAt, Life;
            public int Count;
        }

        public ArcheryNeedleView(ArcheryCourse course, ActorRegistry actorRegistry, ArcheryNeedleBoard board,
                                 ArcheryShootOffResultTracker tracker, ArcheryShootOffCameraRig cameraRig,
                                 IPlayerContext playerContext)
        {
            this.course = course; this.actorRegistry = actorRegistry; this.board = board; this.tracker = tracker;
            this.cameraRig = cameraRig; this.playerContext = playerContext;
        }

        public void Start()
        {
            if (course.IsShootOff == false)
            {
                return;
            }
            root = new GameObject("ArcheryNeedles").transform;
            water = Make(new Color(0.24f, 0.62f, 0.98f));
            waterLight = Make(new Color(0.62f, 0.86f, 1f));
            foam = Make(new Color(0.96f, 0.99f, 1f));
            metal = Make(new Color(0.86f, 0.89f, 0.95f));
            wood = Make(new Color(0.76f, 0.52f, 0.3f));
            red = Make(new Color(1f, 0.25f, 0.27f));
            black = Make(new Color(0.09f, 0.08f, 0.12f));
            slipper = Make(new Color(1f, 0.72f, 0.18f));
            cone = Own(ConeMesh(14));
            ring = Own(RingMesh(20, 8, 0.42f, 0.14f));
            BuildFin();
            board.Popped += OnPopped;
            board.Splashed += OnSplashed;
            driver = new GameObject(nameof(ArcheryNeedleViewDriver)).AddComponent<ArcheryNeedleViewDriver>();
            driver.View = this;
            //  공 수십 개를 터지는 그 프레임에 만들면 폰이 버벅일 수 있다 — 시작할 때 몇 벌 만들어 둔다.
            for (int i = 0; i < ReadyBursts; i++) { idleBursts.Push(BuildBurst()); }
        }

        public void Dispose()
        {
            if (driver == null)
            {
                return;
            }
            board.Popped -= OnPopped;
            board.Splashed -= OnSplashed;
            driver.View = null;
            Object.Destroy(driver.gameObject);
            driver = null;
            if (root != null) { Object.Destroy(root.gameObject); }
            foreach (var m in materials) { Object.Destroy(m); }
            foreach (var m in meshes) { Object.Destroy(m); }
            materials.Clear();
            meshes.Clear();
            rigs.Clear();
            bursts.Clear();
            idleBursts.Clear();
        }

        /// <summary>그 사람 바늘의 머리 위 — HUD가 남은 칸 숫자를 붙이는 자리. 물에 빠졌으면 떠 있는 몸 위.</summary>
        public bool TryGetTagPoint(string id, out Vector3 point)
        {
            point = default;
            if (id == null || rigs.TryGetValue(id, out var rig) == false || rig.Visual == null || board.TryGet(id, out var line) == false)
            {
                return false;
            }
            point = line.Popped
                ? rig.Visual.transform.position + Vector3.up * (rig.Crown + 0.35f)
                : rig.Root.transform.position + Vector3.up * (BalloonTop + line.Steps * StepMeters + NeedleLength + 0.28f);
            return true;
        }

        public void Apply()
        {
            var lane = course.SharedLane;
            if (lane.HasValue == false)
            {
                return;
            }
            float now = Time.time;
            board.Refresh(now);
            Vector3 forward = Flat(lane.Value.Forward);
            var facing = Quaternion.LookRotation(forward);
            RebuildNotches();

            if (roster.Count != board.Ids.Count)
            {
                roster.Clear();
                roster.AddRange(board.Ids);
            }
            foreach (var id in roster)
            {
                bool has = actorRegistry.TryGet(id, out var actor) && actor != null && actor.visualGameObject != null;
                if (rigs.TryGetValue(id, out var rig) == false)
                {
                    if (has == false) { continue; }
                    rigs[id] = rig = BuildRig(id);
                }
                if (has == false)
                {
                    rig.Visual = null;
                    rig.Root.SetActive(false);
                    rig.Buoy.gameObject.SetActive(false);
                    continue;
                }
                if (rig.Visual != actor.visualGameObject)
                {
                    rig.Visual = actor.visualGameObject;
                    rig.Crown = MeasureCrown(rig.Visual);
                }
                if (board.TryGet(id, out var line))
                {
                    Pose(id, rig, line, facing, forward, now);
                }
            }
            TickBursts(now);
            SwimFin(lane.Value.ShooterPosition, forward, now);
        }

        private void Pose(string id, Rig rig, in ArcheryNeedleLine line, Quaternion facing, Vector3 forward, float now)
        {
            var body = rig.Visual.transform.position;
            bool mine = id == playerContext.entityId;
            if (mine) { HideMyBody(rig, cameraRig.InsideMyHead); }
            //  풍선은 결과를 볼 때만 — 쏘는 동안엔 과녁에 집중한다. 카메라가 사람들 뒤로 빠져나온 뒤에 뿅 부풀어 오른다.
            float grown = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.85f, cameraRig.Wide));
            bool show = line.Popped == false && grown > 0.01f;
            if (rig.Root.activeSelf != show) { rig.Root.SetActive(show); }

            if (line.Popped == false)
            {
                rig.Seat = body;
                rig.SlipperL.gameObject.SetActive(false);
                rig.SlipperR.gameObject.SetActive(false);
                rig.Buoy.gameObject.SetActive(false);
                if (show == false)
                {
                    //  안 보일 때도 자리는 맞춰 둔다 — 결과가 늦게 와 안 보인 채 터져도 물보라가 제자리에서 난다.
                    rig.Root.transform.SetPositionAndRotation(body + Vector3.up * rig.Crown, facing);
                    return;
                }

                float t = board.ShowTime;
                float scare = OthersBull(id, now);
                float danger = line.Danger ? 1f : 0f;
                float shiver = line.Touching ? 1f : Mathf.Max(danger * 0.35f, scare);
                float sway = 1.6f * Mathf.Sin(now * 1.7f + rig.Phase) + 5f * scare * Mathf.Sin(now * 38f);
                rig.Root.transform.localScale = Vector3.one * grown;
                rig.Root.transform.SetPositionAndRotation(body + Vector3.up * rig.Crown, facing * Quaternion.Euler(0f, 0f, sway));

                float drop = line.Safe ? ArcheryNeedleShow.FakeOut(t) : 0f;
                float tip = BalloonTop + Mathf.Max(0.35f, line.Steps - drop) * StepMeters;
                if (line.Steps <= 0f) { tip = BalloonTop - 0.07f; }   // 닿으면 살을 살짝 누른다
                rig.Slider.localPosition = new Vector3(0f, tip, 0f);

                //  평소엔 말랑말랑, 겁먹으면 바르르, 바늘에 눌리면 옆으로 퍼진다.
                float jelly = 0.025f * Mathf.Sin(now * 3.1f + rig.Phase) + 0.05f * shiver * Mathf.Sin(now * 52f + rig.Phase);
                float flinch = board.Showing ? ArcheryNeedleShow.FlinchAt(line.Loss, t) : 0f;
                float squash = line.Touching ? 0.16f : 0.1f * flinch;
                rig.Balloon.localScale = new Vector3(1f + squash + jelly, 1f - squash - jelly, 1f + squash + jelly);

                //  풍선 얼굴 — 바늘을 올려다보고, 가까울수록 눈이 커지고 입이 벌어진다.
                float fear = line.Touching ? 1f : Mathf.Clamp01(1f - line.Steps / Mathf.Max(1f, board.StartSteps));
                float eye = Mathf.Lerp(0.085f, 0.15f, fear);
                rig.EyeL.localScale = rig.EyeR.localScale = new Vector3(eye, eye * 1.15f, 0.05f);
                float up = line.InShow || line.Danger ? 0.032f : 0f;
                rig.PupilL.localPosition = new Vector3(-0.12f, 0.06f + up, -0.385f);
                rig.PupilR.localPosition = new Vector3(0.12f, 0.06f + up, -0.385f);
                float mouth = line.Touching ? 0.13f : Mathf.Lerp(0.035f, 0.1f, fear * fear);
                rig.Mouth.localScale = new Vector3(line.Danger || line.Touching ? mouth : 0.1f, mouth, 0.04f);
                return;
            }

            //  슬리퍼 두 짝은 제자리에서 폴짝 뛰었다가 내려앉는다.
            float hop = Mathf.Clamp01(line.PopAge / 0.8f);
            PoseSlipper(rig.SlipperL, rig.Seat - facing * Vector3.right * 0.16f, facing, hop, -1f);
            PoseSlipper(rig.SlipperR, rig.Seat + facing * Vector3.right * 0.16f, facing, hop, 1f);

            bool afloat = line.PopAge > ArcheryNeedleShow.SurfaceAt - 0.15f;
            rig.Buoy.gameObject.SetActive(afloat);
            if (afloat)
            {
                rig.Buoy.position = rig.Visual.transform.position + Vector3.up * 0.92f;
                rig.Buoy.rotation = Quaternion.Euler(4f * Mathf.Sin(now * 1.7f + rig.Phase), now * 14f, 4f * Mathf.Cos(now * 1.4f));
            }
        }

        private readonly List<Renderer> bodyRenderers = new List<Renderer>();

        private void HideMyBody(Rig rig, bool hide)
        {
            if (hide == false && rig.BodyHidden == false) { return; }
            rig.BodyHidden = hide;
            //  숨기는 동안은 매 프레임 다시 건다 — 모자와 얼굴은 몸보다 늦게 붙기도 한다.
            rig.Visual.GetComponentsInChildren(true, bodyRenderers);
            foreach (var renderer in bodyRenderers) { renderer.forceRenderingOff = hide; }
        }

        private static void PoseSlipper(Transform slipper, Vector3 at, Quaternion facing, float hop, float side)
        {
            slipper.gameObject.SetActive(true);
            slipper.position = at + Vector3.up * (0.05f + 0.75f * Mathf.Sin(hop * Mathf.PI));
            slipper.rotation = facing * Quaternion.Euler(-540f * hop, side * (12f + 40f * hop), 0f);
        }

        //  남이 10점을 쏘면 나머지 모두의 바늘 틀이 덜컹한다(0~1).
        private float OthersBull(string id, float now)
        {
            float strongest = 0f;
            foreach (var other in roster)
            {
                if (other == id) { continue; }
                float since = now - tracker.BullAtOf(other);
                if (since >= 0f && since < 0.7f) { strongest = Mathf.Max(strongest, 1f - since / 0.7f); }
            }
            return strongest;
        }

        private void OnPopped(string id)
        {
            if (rigs.TryGetValue(id, out var rig) == false || rig.Visual == null) { return; }
            var facing = rig.Root.transform.rotation;
            var burst = NewBurst(rig.Root.transform.position + Vector3.up * BalloonCenter, 24, 1.15f);
            for (int i = 0; i < burst.Count; i++)
            {
                float a = i * 2.399f;
                float outward = 1.4f + 1.7f * Frac(i * 0.618f);
                burst.Velocity[i] = facing * new Vector3(Mathf.Cos(a) * outward, 0.6f + 3f * Frac(i * 0.37f), Mathf.Sin(a) * outward);
            }
            burst.Blob.gameObject.SetActive(true);
        }

        private void OnSplashed(string id)
        {
            if (rigs.TryGetValue(id, out var rig) == false || rig.Visual == null) { return; }
            var at = rig.Visual.transform.position;
            at.y = rig.Seat.y + ArcheryCliff.SeaLevel;
            var burst = NewBurst(at, 26, 1.2f);
            for (int i = 0; i < burst.Count; i++)
            {
                float a = i * 2.399f;
                float outward = 0.5f + 1.3f * Frac(i * 0.618f);
                burst.Velocity[i] = new Vector3(Mathf.Cos(a) * outward, 3.2f + 3.4f * Frac(i * 0.37f), Mathf.Sin(a) * outward);
            }
            burst.Foam.gameObject.SetActive(true);
        }

        private const int ReadyBursts = 4;
        private const int MaxDrops = 26;

        private Burst NewBurst(Vector3 at, int count, float life)
        {
            var burst = idleBursts.Count > 0 ? idleBursts.Pop() : BuildBurst();
            burst.Root.position = at;
            burst.Count = count;
            burst.BornAt = Time.time;
            burst.Life = life;
            burst.Blob.gameObject.SetActive(false);
            burst.Foam.gameObject.SetActive(false);
            for (int i = 0; i < MaxDrops; i++)
            {
                burst.Drops[i].gameObject.SetActive(i < count);
                burst.Drops[i].localPosition = Vector3.zero;
            }
            burst.Root.gameObject.SetActive(true);
            bursts.Add(burst);
            return burst;
        }

        private Burst BuildBurst()
        {
            var burst = new Burst { Root = Child(root, "WaterBurst"), Drops = new Transform[MaxDrops], Velocity = new Vector3[MaxDrops] };
            for (int i = 0; i < MaxDrops; i++)
            {
                burst.Drops[i] = Ball(burst.Root, i % 3 == 0 ? foam : i % 3 == 1 ? waterLight : water, Vector3.zero,
                                      Vector3.one * (0.09f + 0.12f * Frac(i * 0.73f)));
            }
            burst.Blob = Ball(burst.Root, water, Vector3.zero, Vector3.one * 0.8f);
            burst.Foam = Shape(PrimitiveType.Cylinder, burst.Root, foam, new Vector3(0f, 0.02f, 0f), new Vector3(0.3f, 0.01f, 0.3f));
            burst.Root.gameObject.SetActive(false);
            return burst;
        }

        private void TickBursts(float now)
        {
            for (int i = bursts.Count - 1; i >= 0; i--)
            {
                var b = bursts[i];
                float t = now - b.BornAt;
                if (t >= b.Life)
                {
                    b.Root.gameObject.SetActive(false);
                    idleBursts.Push(b);
                    bursts.RemoveAt(i);
                    continue;
                }
                float shrink = Mathf.Clamp01((b.Life - t) / 0.35f);
                for (int k = 0; k < b.Count; k++)
                {
                    b.Drops[k].localPosition = b.Velocity[k] * t + Vector3.down * (4.9f * t * t);
                    b.Drops[k].localScale = Vector3.one * ((0.09f + 0.12f * Frac(k * 0.73f)) * shrink);
                }
                if (b.Blob.gameObject.activeSelf) { PoseBlob(b.Blob, t); }
                if (b.Foam.gameObject.activeSelf)
                {
                    float size = 0.4f + 3.2f * Mathf.Sqrt(t / b.Life);
                    b.Foam.localScale = new Vector3(size, 0.01f * shrink, size);
                }
            }
        }

        //  물 덩어리가 머리에서 쏟아져 내려와, 등 뒤로 밀려나는 몸을 따라가다 흩어진다.
        private static void PoseBlob(Transform blob, float t)
        {
            float fall = Mathf.Clamp01(t / ArcheryNeedleShow.SwayAt);
            float size = 1f - Mathf.Clamp01((t - ArcheryNeedleShow.SwayAt) / 0.3f);
            blob.localPosition = Vector3.down * (1.5f * fall * fall);
            blob.localScale = new Vector3(0.75f + 0.55f * fall, 0.75f + 0.5f * Mathf.Sin(fall * Mathf.PI) - 0.35f * fall, 0.75f + 0.55f * fall) * size;
        }

        //  상어 지느러미 — 평소엔 절벽 아래를 어슬렁, 누가 빠지면 그 사람 둘레를 돈다.
        private void SwimFin(Vector3 center, Vector3 forward, float now)
        {
            Vector3 goal = center - forward * 5.2f;
            foreach (var pair in rigs)
            {
                if (pair.Value.Visual != null && board.TryGet(pair.Key, out var line) && line.Popped && line.PopAge > ArcheryNeedleShow.SurfaceAt)
                {
                    goal = pair.Value.Seat - forward * ArcheryCliff.FloatBack;
                    break;
                }
            }
            if (finCenter == default) { finCenter = goal; }
            finCenter = Vector3.MoveTowards(finCenter, goal, 1.6f * Time.deltaTime);
            float a = now * 0.8f;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 at = finCenter + right * (Mathf.Cos(a) * 1.7f) + forward * (Mathf.Sin(a) * 0.9f - 0.4f);
            at.y = center.y + ArcheryCliff.SeaLevel - 0.04f;
            Vector3 heading = right * -(Mathf.Sin(a) * 1.7f) + forward * (Mathf.Cos(a) * 0.9f);
            fin.SetPositionAndRotation(at, Quaternion.LookRotation(heading));
        }

        private void BuildFin()
        {
            fin = new GameObject("SharkFin").transform;
            fin.SetParent(root, false);
            var gray = Make(new Color(0.36f, 0.42f, 0.52f));
            var blade = new GameObject("Blade").transform;
            blade.SetParent(fin, false);
            blade.localRotation = Quaternion.Euler(-24f, 0f, 0f);
            blade.localScale = new Vector3(0.1f, 0.62f, 0.4f);
            AddMesh(blade.gameObject, cone, gray);
        }

        private Rig BuildRig(string id)
        {
            var color = ArcheryShootOffResultLayout.ColorOf(roster, id);
            var paint = Make(color);
            var rig = new Rig { Root = new GameObject("Needle_" + id), Phase = 1.7f * roster.IndexOf(id) };
            var t = rig.Root.transform;
            t.SetParent(root, false);

            Shape(PrimitiveType.Cylinder, t, wood, new Vector3(0f, 0.1f, 0f), new Vector3(0.5f, 0.02f, 0.5f));
            Shape(PrimitiveType.Cube, t, wood, new Vector3(PoleSide * 0.5f, 0.09f, 0f), new Vector3(-PoleSide, 0.05f, 0.07f));
            rig.Pole = Shape(PrimitiveType.Cube, t, wood, Vector3.zero, Vector3.one);
            rig.Notches = AddMesh(Child(t, "Notches").gameObject, null, metal);
            rig.DangerNotches = AddMesh(Child(t, "DangerNotches").gameObject, null, red);
            PoseLadder(rig);

            rig.Balloon = Child(t, "Balloon");
            rig.Balloon.localPosition = new Vector3(0f, BalloonCenter, 0f);
            rig.Skin = Ball(rig.Balloon, water, Vector3.zero, Vector3.one * (BalloonRadius * 2f));
            Ball(rig.Balloon, waterLight, new Vector3(-0.17f, 0.2f, -0.235f), new Vector3(0.13f, 0.09f, 0.06f));
            rig.EyeL = Ball(rig.Balloon, foam, new Vector3(-0.12f, 0.06f, -0.355f), Vector3.one * 0.1f);
            rig.EyeR = Ball(rig.Balloon, foam, new Vector3(0.12f, 0.06f, -0.355f), Vector3.one * 0.1f);
            rig.PupilL = Ball(rig.Balloon, black, new Vector3(-0.12f, 0.06f, -0.385f), new Vector3(0.05f, 0.05f, 0.03f));
            rig.PupilR = Ball(rig.Balloon, black, new Vector3(0.12f, 0.06f, -0.385f), new Vector3(0.05f, 0.05f, 0.03f));
            rig.Mouth = Ball(rig.Balloon, black, new Vector3(0f, -0.1f, -0.37f), Vector3.one * 0.05f);

            rig.Slider = Child(t, "Slider");
            var needle = Child(rig.Slider, "Needle");
            needle.localPosition = new Vector3(0f, NeedleLength, 0f);
            needle.localRotation = Quaternion.Euler(180f, 0f, 0f);
            needle.localScale = new Vector3(0.1f, NeedleLength, 0.1f);
            AddMesh(needle.gameObject, cone, metal);
            Ball(rig.Slider, paint, new Vector3(0f, NeedleLength + 0.05f, 0f), Vector3.one * 0.2f);
            Shape(PrimitiveType.Cube, rig.Slider, paint, new Vector3(PoleSide * 0.5f, NeedleLength + 0.05f, 0f), new Vector3(-PoleSide, 0.06f, 0.06f));

            rig.Buoy = Child(root, "Buoy_" + id);
            AddMesh(rig.Buoy.gameObject, ring, paint);
            rig.Buoy.gameObject.SetActive(false);
            rig.SlipperL = BuildSlipper(id + "L", paint);
            rig.SlipperR = BuildSlipper(id + "R", paint);
            return rig;
        }

        private Transform BuildSlipper(string name, Material strap)
        {
            var t = Child(root, "Slipper_" + name);
            Shape(PrimitiveType.Cylinder, t, slipper, Vector3.zero, new Vector3(0.2f, 0.025f, 0.38f));
            Shape(PrimitiveType.Capsule, t, strap, new Vector3(0f, 0.045f, 0.05f), new Vector3(0.07f, 0.1f, 0.09f)).localRotation
                = Quaternion.Euler(0f, 0f, 90f);
            t.gameObject.SetActive(false);
            return t;
        }

        //  눈금은 칸 수가 정해진 뒤에 한 번 만든다(명단 수가 첫 스냅샷과 함께 온다).
        private void RebuildNotches()
        {
            int steps = board.StartSteps;
            if (steps == builtSteps) { return; }
            builtSteps = steps;
            notches = Own(NotchMesh(ArcheryNeedleShow.DangerSteps + 1, steps));
            dangerNotches = Own(NotchMesh(1, ArcheryNeedleShow.DangerSteps));
            foreach (var rig in rigs.Values) { PoseLadder(rig); }
        }

        private void PoseLadder(Rig rig)
        {
            float top = BalloonTop + builtSteps * StepMeters + NeedleLength + 0.16f;
            rig.Pole.localPosition = new Vector3(PoleSide, (0.06f + top) * 0.5f, 0f);
            rig.Pole.localScale = new Vector3(0.06f, top - 0.06f, 0.06f);
            rig.Notches.sharedMesh = notches;
            rig.DangerNotches.sharedMesh = dangerNotches;
        }

        private static Mesh NotchMesh(int from, int to)
        {
            var cube = Builtin(PrimitiveType.Cube);
            var parts = new List<CombineInstance>();
            for (int i = from; i <= to; i++)
            {
                //  팔이 달린 높이에 맞춘 눈금 — 바늘 틀이 지금 몇 칸째인지 옆에서 읽힌다.
                float y = BalloonTop + i * StepMeters + NeedleLength + 0.05f;
                parts.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(PoleSide, y, -0.035f), Quaternion.identity, new Vector3(0.15f, 0.018f, 0.03f)) });
            }
            var mesh = new Mesh { name = "Notches" };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            return mesh;
        }

        private static float MeasureCrown(GameObject visual)
        {
            var animator = ChibiRig.AnimatorOf(visual);
            var head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            return head != null ? ChibiHeadSpots.Crown(animator.transform, head).y - visual.transform.position.y : FallbackCrown;
        }

        internal static Mesh ConeMesh(int sides)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides, b = (i + 1) * Mathf.PI * 2f / sides;
                var p = new Vector3(Mathf.Cos(a) * 0.5f, 0f, Mathf.Sin(a) * 0.5f);
                var q = new Vector3(Mathf.Cos(b) * 0.5f, 0f, Mathf.Sin(b) * 0.5f);
                int n = vertices.Count;
                vertices.Add(p); vertices.Add(Vector3.up); vertices.Add(q);
                vertices.Add(p); vertices.Add(q); vertices.Add(Vector3.zero);
                for (int k = 0; k < 6; k++) { triangles.Add(n + k); }
            }
            return Finish("Cone", vertices, triangles);
        }

        internal static Mesh RingMesh(int around, int section, float radius, float thickness)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i < around; i++)
            {
                float a = i * Mathf.PI * 2f / around;
                var outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                for (int k = 0; k < section; k++)
                {
                    float b = k * Mathf.PI * 2f / section;
                    vertices.Add(outward * (radius + Mathf.Cos(b) * thickness) + Vector3.up * (Mathf.Sin(b) * thickness));
                    int n0 = i * section + k, n1 = i * section + (k + 1) % section;
                    int m0 = (i + 1) % around * section + k, m1 = (i + 1) % around * section + (k + 1) % section;
                    triangles.AddRange(new[] { n0, n1, m0, m0, n1, m1 });
                }
            }
            return Finish("Ring", vertices, triangles);
        }

        private static Mesh Finish(string name, List<Vector3> vertices, List<int> triangles)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh Builtin(PrimitiveType type)
        {
            var go = GameObject.CreatePrimitive(type);
            var mesh = go.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(go);
            return mesh;
        }

        private static Transform Child(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        private static MeshFilter AddMesh(GameObject go, Mesh mesh, Material material)
        {
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return filter;
        }

        private static Transform Ball(Transform parent, Material material, Vector3 at, Vector3 size)
            => Shape(PrimitiveType.Sphere, parent, material, at, size);

        private static Transform Shape(PrimitiveType type, Transform parent, Material material, Vector3 at, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());   // 화살이 걸리면 안 된다
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localScale = size;
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        private Material Make(Color color)
        {
            var m = LOPToonMaterials.Create(color);
            materials.Add(m);
            return m;
        }

        private Mesh Own(Mesh mesh)
        {
            meshes.Add(mesh);
            return mesh;
        }

        private static float Frac(float x) => x - Mathf.Floor(x);

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-8f ? v.normalized : Vector3.forward;
        }
    }
}
