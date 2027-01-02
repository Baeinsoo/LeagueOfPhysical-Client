using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 절벽 양궁의 그림 — 바다 위 발판 두 장과 말뚝, 그 사이에서 벌어지는 고무 다리와 팔, 풍덩 물보라와 오리 튜브.
    /// 자세는 <see cref="ArcheryPlankCast"/>에서 읽기만 한다. 몸이 그 프레임에 놓인 뒤(리액션 2900)에 따라 붙는다.
    /// <para>치비가 아닌 몸은 팔다리를 만질 수 없어 발판과 몸통만 움직인다.</para>
    /// </summary>
    public sealed class ArcheryPlankView : IStartable, System.IDisposable
    {
        //  시안 치수(발판 뿌리에서 배율을 곱한다). 발바닥이 발판 윗면에 닿게 0.13만큼 내려 앉힌다.
        private const float Drop = 0.13f;
        private const float Beyond = 0.3f;
        private const float RodDepth = 0.32f;
        private const float FallbackCrown = 1.47f;
        private const float TagAbove = 0.15f;

        private readonly ArcheryCourse course;
        private readonly ActorRegistry actorRegistry;
        private readonly ArcheryPlankBoard board;
        private readonly ArcheryPlankCast cast;
        private readonly ArcheryShootOffReactionView reactionView;
        private readonly ArcheryShootOffCameraRig cameraRig;
        private readonly IPlayerContext playerContext;
        private readonly ArcheryCatapultHitFxView fx;
        private readonly ArcheryFeelSettings feel;

        private readonly Dictionary<string, Rig> rigs = new Dictionary<string, Rig>();
        private readonly List<string> roster = new List<string>();
        private readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
        private readonly List<Mesh> meshes = new List<Mesh>();
        private readonly List<Splash> splashes = new List<Splash>();
        private readonly Stack<Splash> idleSplashes = new Stack<Splash>();
        private readonly List<Renderer> bodyRenderers = new List<Renderer>();

        private ArcheryPlankViewDriver driver;
        private Transform root;
        private Mesh post, rod, duck;
        private Color[] duckColors;

        private sealed class Rig
        {
            public Transform Root, Rod, Duck;
            public readonly Transform[] Sides = new Transform[2];   // 왼쪽, 오른쪽 — 말뚝이 붙은 뿌리
            public readonly Transform[] Boards = new Transform[2];
            public GameObject Visual;
            public Vector3 VisualScale;
            public Limb LeftLeg, RightLeg, LeftArm, RightArm;
            public Transform Head;
            public Quaternion NoddedHead;
            public float Crown;
            public bool BodyHidden;
        }

        //  두 마디 팔다리(위, 아래, 끝).
        private sealed class Limb
        {
            public Transform Upper, Lower, End;
            public Vector3 UpperScale, EndScale;
            public float Length;
        }

        //  한 번 튀고 사라지는 물보라.
        private sealed class Splash
        {
            public Transform Root, Foam;
            public Transform[] Drops;
            public Vector3[] Velocity;
            public float BornAt;
        }

        public ArcheryPlankView(ArcheryCourse course, ActorRegistry actorRegistry, ArcheryPlankBoard board, ArcheryPlankCast cast,
                                ArcheryShootOffReactionView reactionView, ArcheryShootOffCameraRig cameraRig,
                                IPlayerContext playerContext, ArcheryCatapultHitFxView fx, ArcheryFeelSettings feel)
        {
            this.fx = fx; this.feel = feel;
            this.course = course; this.actorRegistry = actorRegistry; this.board = board; this.cast = cast;
            this.reactionView = reactionView; this.cameraRig = cameraRig; this.playerContext = playerContext;
        }

        public void Start()
        {
            if (course.IsShootOff == false)
            {
                return;
            }
            root = new GameObject("ArcheryPlanks").transform;
            float sea = -ArcheryCliff.SeaLevel / ArcheryCliff.Scale;
            post = Own(new ArcheryShapeBuilder()
                .Add(ArcheryShape.Drum, PostBrown, new Vector3(0f, -sea * 0.5f - 0.25f, 0f), new Vector3(0.11f, sea, 0.11f)).Bake("Post"));
            rod = Own(new ArcheryShapeBuilder().Add(ArcheryShape.Box, Yellow, Vector3.zero, Vector3.one).Bake("Rod"));
            BuildDuck();
            board.Splashed += OnSplashed;
            board.Decided += OnDecided;
            board.Stepped += OnStepped;
            driver = new GameObject(nameof(ArcheryPlankViewDriver)).AddComponent<ArcheryPlankViewDriver>();
            driver.View = this;
            //  물방울 수십 개를 빠지는 그 프레임에 만들면 폰이 버벅일 수 있다 — 시작할 때 몇 벌 만들어 둔다.
            for (int i = 0; i < 3; i++) { idleSplashes.Push(BuildSplash()); }
        }

        public void Dispose()
        {
            if (driver == null)
            {
                return;
            }
            board.Splashed -= OnSplashed;
            board.Decided -= OnDecided;
            board.Stepped -= OnStepped;
            driver.View = null;
            Object.Destroy(driver.gameObject);
            driver = null;
            if (root != null) { Object.Destroy(root.gameObject); }
            foreach (var m in materials.Values) { Object.Destroy(m); }
            foreach (var m in meshes) { Object.Destroy(m); }
            materials.Clear();
            meshes.Clear();
            rigs.Clear();
            splashes.Clear();
            idleSplashes.Clear();
        }

        /// <summary>그 사람 머리 위 — HUD가 이름표를 붙이는 자리.</summary>
        public bool TryGetTagPoint(string id, out Vector3 point)
        {
            point = default;
            if (id == null || rigs.TryGetValue(id, out var rig) == false || rig.Visual == null)
            {
                return false;
            }
            point = rig.Visual.transform.position + Vector3.up * (rig.Crown + TagAbove);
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
            cast.Refresh(now);
            var facing = Quaternion.LookRotation(Flat(lane.Value.Forward));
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
                    rig.Root.gameObject.SetActive(false);
                    rig.Duck.gameObject.SetActive(false);
                    continue;
                }
                if (rig.Visual != actor.visualGameObject)
                {
                    Wear(rig, actor.visualGameObject);
                }
                if (cast.TryGet(id, out var pose) && reactionView.TryGetSeat(id, out var seat))
                {
                    bool mine = id == playerContext.entityId;
                    if (mine) { HideMyBody(rig, cameraRig.InsideMyHead); }
                    PosePlanks(rig, pose, seat, facing, visible: mine == false || cameraRig.Wide > 0.08f);
                    PoseBody(rig, pose, seat);
                }
            }
            TickSplashes(now);
            Sweat(now);
        }

        private void PosePlanks(Rig rig, in ArcheryPlankPose pose, Vector3 seat, Quaternion facing, bool visible)
        {
            if (rig.Root.gameObject.activeSelf != visible) { rig.Root.gameObject.SetActive(visible); }
            float gap = pose.HalfGap / ArcheryCliff.Scale;
            rig.Root.SetPositionAndRotation(seat + Vector3.down * (Drop * ArcheryCliff.Scale), facing);
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                rig.Sides[i].localPosition = new Vector3(side * (gap + Beyond), 0f, 0f);
                rig.Boards[i].localPosition = new Vector3(-side * Beyond, -pose.Open * 0.3f, 0f);
                rig.Boards[i].localRotation = Quaternion.Euler(0f, 0f, -side * pose.Open * 1.25f * Mathf.Rad2Deg);
            }
            bool joined = pose.Open <= 0f;
            if (rig.Rod.gameObject.activeSelf != joined) { rig.Rod.gameObject.SetActive(joined); }
            rig.Rod.localScale = new Vector3(gap * 2f, 0.09f, 0.09f);

            if (rig.Duck.gameObject.activeSelf != pose.Floating) { rig.Duck.gameObject.SetActive(pose.Floating); }
            if (pose.Floating)
            {
                //  튜브는 허리에 끼운다 — 몸이 가라앉은 깊이를 따라 같이 출렁인다.
                rig.Duck.SetPositionAndRotation(seat + Vector3.up * (pose.Lift + (Drop + 0.97f) * ArcheryCliff.Scale),
                                                facing * Quaternion.Euler(0f, pose.Yaw, pose.Roll));
            }
        }

        private void PoseBody(Rig rig, in ArcheryPlankPose pose, Vector3 seat)
        {
            var body = rig.Visual.transform;
            body.localScale = Vector3.Scale(rig.VisualScale, pose.Stretch);
            if (rig.LeftLeg == null)
            {
                return;
            }
            PoseLeg(rig.LeftLeg, body, -1f, pose, seat);
            PoseLeg(rig.RightLeg, body, 1f, pose, seat);
            if (pose.Arms > 0f)
            {
                PoseArm(rig.LeftArm, body, -1f, pose.ArmLeft);
                PoseArm(rig.RightArm, body, 1f, pose.ArmRight);
            }
            if (pose.Nod != 0f && rig.Head != null)
            {
                //  화면 밖 몸은 애니메이션이 머리를 되돌려 놓지 않는다 — 그대로 또 숙이면 계속 쌓인다.
                if (rig.Head.localRotation != rig.NoddedHead)
                {
                    rig.Head.rotation = Quaternion.AngleAxis(pose.Nod, body.right) * rig.Head.rotation;
                    rig.NoddedHead = rig.Head.localRotation;
                }
            }
        }

        private static void PoseLeg(Limb leg, Transform body, float side, in ArcheryPlankPose pose, Vector3 seat)
        {
            Vector3 hip = leg.Upper.position;
            Vector3 toFoot;
            if (pose.OnPlanks)
            {
                Vector3 right = body.right;
                right.y = 0f;
                toFoot = seat + right.normalized * (side * pose.HalfGap) + Vector3.up * AnkleHeight - hip;
            }
            else
            {
                toFoot = body.rotation * (Quaternion.Euler(side * pose.Run, 0f, 0f) * new Vector3(side * 0.07f, -1f, 0f)).normalized * leg.Length;
            }
            //  고무 다리 — 닿을 때까지 늘어난다. 발은 제 크기를 지킨다.
            float stretch = toFoot.magnitude / leg.Length;
            leg.Upper.localScale = leg.UpperScale * stretch;
            leg.End.localScale = leg.EndScale / stretch;
            Quaternion foot = leg.End.rotation;
            Aim(leg.Upper, leg.Lower, toFoot);
            Aim(leg.Lower, leg.End, toFoot);
            if (pose.OnPlanks) { leg.End.rotation = foot; }
        }

        private static void PoseArm(Limb arm, Transform body, float side, float downDegrees)
        {
            float a = downDegrees * Mathf.Deg2Rad;
            Vector3 toHand = body.rotation * new Vector3(side * Mathf.Cos(a), -Mathf.Sin(a), 0f);
            Aim(arm.Upper, arm.Lower, toHand);
            Aim(arm.Lower, arm.End, toHand);
        }

        //  뼈를 돌려 다음 마디가 그 방향에 오게 한다. 애니메이터가 매 프레임 다시 쓰므로 쌓이지 않는다.
        private static void Aim(Transform bone, Transform next, Vector3 toward)
            => bone.rotation = Quaternion.FromToRotation(next.position - bone.position, toward) * bone.rotation;

        private void Wear(Rig rig, GameObject visual)
        {
            rig.Visual = visual;
            rig.VisualScale = visual.transform.localScale;
            rig.Crown = MeasureCrown(visual);
            var animator = ChibiRig.AnimatorOf(visual);
            bool human = animator != null && animator.isHuman;
            rig.LeftLeg = human ? LimbOf(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot) : null;
            rig.RightLeg = human ? LimbOf(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot) : null;
            rig.LeftArm = human ? LimbOf(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand) : null;
            rig.RightArm = human ? LimbOf(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand) : null;
            rig.Head = human ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (rig.LeftLeg == null || rig.RightLeg == null || rig.LeftArm == null || rig.RightArm == null)
            {
                rig.LeftLeg = null;   // 한 군데라도 뼈가 없으면 통째로 안 만진다
            }
        }

        private static Limb LimbOf(Animator animator, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones end)
        {
            var limb = new Limb
            {
                Upper = animator.GetBoneTransform(upper), Lower = animator.GetBoneTransform(lower), End = animator.GetBoneTransform(end),
            };
            if (limb.Upper == null || limb.Lower == null || limb.End == null)
            {
                return null;
            }
            limb.UpperScale = limb.Upper.localScale;
            limb.EndScale = limb.End.localScale;
            limb.Length = (limb.Lower.position - limb.Upper.position).magnitude + (limb.End.position - limb.Lower.position).magnitude;
            return limb;
        }

        /// <summary>치비가 바닥에 섰을 때 발목 높이(m).</summary>
        private const float AnkleHeight = 0.108f;

        private void HideMyBody(Rig rig, bool hide)
        {
            if (hide == false && rig.BodyHidden == false) { return; }
            rig.BodyHidden = hide;
            //  숨기는 동안은 매 프레임 다시 건다 — 모자와 얼굴은 몸보다 늦게 붙기도 한다.
            rig.Visual.GetComponentsInChildren(true, bodyRenderers);
            foreach (var renderer in bodyRenderers) { renderer.forceRenderingOff = hide; }
        }

        private void OnSplashed(string id)
        {
            if (rigs.TryGetValue(id, out var rig) == false || rig.Visual == null || reactionView.TryGetSeat(id, out var seat) == false)
            {
                return;
            }
            var splash = idleSplashes.Count > 0 ? idleSplashes.Pop() : BuildSplash();
            splash.Root.position = seat + Vector3.up * (ArcheryCliff.SeaLevel + 0.05f);
            splash.BornAt = Time.time;
            splash.Root.gameObject.SetActive(true);
            splashes.Add(splash);
        }

        //  세트 맵: 벌어지는 순간 잃는 사람의 발판에서 나무 조각이 튄다.
        private void OnStepped(int index)
        {
            if (board.IsSet == false || index > 0)
            {
                return;
            }
            foreach (var id in board.Ids)
            {
                if (board.IsStepping(id, 0) && reactionView.TryGetSeat(id, out var seat)) { fx.Burst(feel.plankChips.ToBurst(), seat); }
            }
        }

        /// <summary>몇 칸 안 남았나. 막판 벌칙까지 따지면 모두가 흘려서 누가 위험한지 안 보인다.</summary>
        public static bool Sweats(int left, bool fallen) => fallen == false && left <= 3;

        private const float SweatEvery = 0.22f;
        private float nextSweat;

        //  세트 맵: 결과 화면에서 몇 칸 안 남은 사람은 식은땀을 흘린다.
        private void Sweat(float now)
        {
            if (board.IsSet == false || board.Showing == false || cameraRig.OnStage == false || now < nextSweat)
            {
                return;
            }
            nextSweat = now + SweatEvery;
            foreach (var id in board.Ids)
            {
                if (board.TryGet(id, out var line) && Sweats(line.Count, line.Fallen) && TryGetTagPoint(id, out var head))
                {
                    fx.Burst(feel.sweat.ToBurst(), head + Vector3.right * (Random.value < 0.5f ? -0.25f : 0.25f) + Vector3.down * 0.3f);
                }
            }
        }

        private void OnDecided(string champion)
        {
            if (champion != null && reactionView.TryGetSeat(champion, out var seat))
            {
                fx.Burst(feel.winConfetti.ToBurst(), seat + Vector3.up * (2.6f * ArcheryCliff.Scale));
            }
        }

        private const float SplashSeconds = 1.1f;

        private Splash BuildSplash()
        {
            const int count = 28;
            var splash = new Splash { Root = Child(root, "Splash"), Drops = new Transform[count], Velocity = new Vector3[count] };
            var colors = new[] { ArcheryShapeBuilder.Hex("#FFFFFF"), ArcheryShapeBuilder.Hex("#BFEAFF"), ArcheryShapeBuilder.Hex("#7FD0FA") };
            var ball = new Mesh[colors.Length];
            for (int i = 0; i < colors.Length; i++)
            {
                ball[i] = Own(new ArcheryShapeBuilder().Add(ArcheryShape.Ball, colors[i], Vector3.zero, Vector3.one).Bake("Drop"));
            }
            for (int i = 0; i < count; i++)
            {
                int c = i % colors.Length;
                splash.Drops[i] = ArcheryShapeBuilder.Place("Drop", splash.Root, ball[c], MaterialOf(colors[c])).transform;
                float a = i * 2.399f, outward = 0.4f + 1.5f * Frac(i * 0.618f);
                splash.Velocity[i] = new Vector3(Mathf.Cos(a) * outward, 2.2f + 3f * Frac(i * 0.37f), Mathf.Sin(a) * outward);
            }
            var foam = Own(new ArcheryShapeBuilder().Add(ArcheryShape.Drum, colors[0], Vector3.zero, new Vector3(1f, 0.03f, 1f)).Bake("Foam"));
            splash.Foam = ArcheryShapeBuilder.Place("Foam", splash.Root, foam, MaterialOf(colors[0])).transform;
            splash.Root.gameObject.SetActive(false);
            return splash;
        }

        private void TickSplashes(float now)
        {
            for (int i = splashes.Count - 1; i >= 0; i--)
            {
                var s = splashes[i];
                float t = now - s.BornAt;
                if (t >= SplashSeconds)
                {
                    s.Root.gameObject.SetActive(false);
                    idleSplashes.Push(s);
                    splashes.RemoveAt(i);
                    continue;
                }
                float shrink = Mathf.Clamp01((SplashSeconds - t) / 0.35f);
                for (int k = 0; k < s.Drops.Length; k++)
                {
                    s.Drops[k].localPosition = s.Velocity[k] * t + Vector3.down * (4.9f * t * t);
                    s.Drops[k].localScale = Vector3.one * ((0.05f + 0.07f * Frac(k * 0.73f)) * shrink);
                }
                float size = 0.2f + 1.1f * Mathf.Sqrt(t / SplashSeconds);
                s.Foam.localScale = new Vector3(size, shrink, size);
            }
        }

        private Rig BuildRig(string id)
        {
            var paint = ArcheryPlankColors.Of(roster, id, playerContext.entityId);
            var rig = new Rig { Root = Child(root, "Planks_" + id) };
            rig.Root.localScale = Vector3.one * ArcheryCliff.Scale;
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                rig.Sides[i] = Child(rig.Root, "Side");
                ArcheryShapeBuilder.Place("Post", rig.Sides[i], post, MaterialOf(PostBrown));
                var plank = new ArcheryShapeBuilder()
                    .Lined(ArcheryShape.Box, paint, Vector3.zero, new Vector3(0.6f, 0.22f, 1.15f), 0.06f)
                    .Add(ArcheryShape.Box, Color.white, new Vector3(-side * 0.24f, 0.115f, 0f), new Vector3(0.07f, 0.02f, 1.1f))
                    .Add(ArcheryShape.Box, WoodBrown, new Vector3(0f, -0.2f, 0f), new Vector3(0.4f, 0.2f, 0.5f));
                rig.Boards[i] = Place("Plank", rig.Sides[i], plank);
            }
            rig.Rod = ArcheryShapeBuilder.Place("Rod", rig.Root, rod, MaterialOf(Yellow)).transform;
            rig.Rod.localPosition = Vector3.down * RodDepth;
            var duckMaterials = new Material[duckColors.Length];
            for (int i = 0; i < duckColors.Length; i++) { duckMaterials[i] = MaterialOf(duckColors[i]); }
            rig.Duck = ArcheryShapeBuilder.Place("Duck_" + id, root, duck, duckMaterials).transform;
            rig.Duck.localScale = Vector3.one * ArcheryCliff.Scale;
            rig.Duck.gameObject.SetActive(false);
            return rig;
        }

        //  앞(+Z)을 보는 노란 오리 튜브.
        private void BuildDuck()
        {
            var ring = ArcheryShapeBuilder.Torus(0.72f, 0.27f, 28, 12);
            var builder = new ArcheryShapeBuilder()
                .Add(ring, Yellow, Vector3.zero, Vector3.one)
                .Add(ArcheryShape.Ball, Yellow, new Vector3(0f, 0.5f, 0.82f), Vector3.one * 0.33f)
                .Add(ArcheryShape.Cone, ArcheryShapeBuilder.Hex("#FF8A2B"), new Vector3(0f, 0.46f, 1.2f), new Vector3(0.13f, 0.28f, 0.1f),
                     Quaternion.Euler(90f, 0f, 0f));
            foreach (float side in new[] { -1f, 1f })
            {
                builder.Add(ArcheryShape.Ball, ArcheryShapeBuilder.Ink, new Vector3(side * 0.15f, 0.6f, 1.08f), Vector3.one * 0.06f);
            }
            duck = Own(builder.Bake("Duck"));
            duckColors = new Color[builder.Colors.Count];
            for (int i = 0; i < duckColors.Length; i++) { duckColors[i] = builder.Colors[i]; }
            Object.Destroy(ring);
        }

        private Transform Place(string name, Transform parent, ArcheryShapeBuilder builder)
        {
            var used = new Material[builder.Colors.Count];
            for (int i = 0; i < used.Length; i++) { used[i] = MaterialOf(builder.Colors[i]); }
            return ArcheryShapeBuilder.Place(name, parent, Own(builder.Bake(name)), used).transform;
        }

        private static float MeasureCrown(GameObject visual)
        {
            var animator = ChibiRig.AnimatorOf(visual);
            var head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            return head != null ? ChibiHeadSpots.Crown(animator.transform, head).y - visual.transform.position.y : FallbackCrown;
        }

        private static readonly Color Yellow = ArcheryShapeBuilder.Hex("#FFD23E");
        private static readonly Color PostBrown = ArcheryShapeBuilder.Hex("#7A4E2C");
        private static readonly Color WoodBrown = ArcheryShapeBuilder.Hex("#8A5A34");

        private Material MaterialOf(Color color)
        {
            if (materials.TryGetValue(color, out var material) == false)
            {
                materials[color] = material = LOPToonMaterials.Create(color);
            }
            return material;
        }

        private Mesh Own(Mesh mesh)
        {
            meshes.Add(mesh);
            return mesh;
        }

        private static Transform Child(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        private static float Frac(float x) => x - Mathf.Floor(x);

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-8f ? v.normalized : Vector3.forward;
        }
    }
}
