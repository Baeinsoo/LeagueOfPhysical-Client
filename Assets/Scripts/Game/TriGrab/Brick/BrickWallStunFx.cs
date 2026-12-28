using System;
using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 기절한 선수 머리 위를 도는 별 셋(곧 또 틀린 긴 기절이면 일곱)과, 내 선수에겐 노란 새 둘. 기절이 시작되면 커지며 나타나고 기절 끝 틱에 사라진다.
    /// 별·새는 머리 둘레를 돌아 장독 글자까지 올라가지 않는다. 머리에 눕힌 고리가 줄어들며 언제 풀리는지 알려 준다.
    /// 남의 선수는 별만 작게 — 내 화면을 덮지 않게.
    /// </summary>
    public sealed class BrickWallStunFx : IDisposable
    {
        public const int StarCount = 3, LongStarCount = 7, BirdCount = 2;
        /// <summary>별이 도는 높이(몸 발밑에서, m).</summary>
        public const float StarHeight = 1.48f;
        /// <summary>타원 반지름 — 옆(탑 틀 x), 앞뒤(탑 틀 z). 새는 조금 더 바깥·위.</summary>
        public const float StarSide = 0.52f, StarDepth = 0.42f, BirdSide = 0.62f, BirdDepth = 0.50f, BirdLift = 0.08f;
        /// <summary>기절이 풀리기까지 남은 만큼만 남는 머리 위 고리.</summary>
        private const int RingSteps = 40;
        private const float RingRadius = 0.46f, RingWidth = 0.07f, RingLift = 0.12f;
        /// <summary>남의 선수 별 크기 배율.</summary>
        public const float OtherScale = 0.75f;

        private static readonly Color StarColor = BrickWallLook.Hex("#ffe066");
        private static readonly Color WingColor = BrickWallLook.Hex("#ffd23f");
        private static readonly Color BeakColor = BrickWallLook.Hex("#ff9f1c");
        private static readonly Color EyeColor = BrickWallLook.Hex("#14101c");

        private sealed class Halo
        {
            public GameObject Root;
            public Transform[] Stars;
            public Transform[] Birds;
            public Transform[] Wings;
            public GameObject Ring;
            public Mesh RingMesh;
            public int RingLeft = -1;
            public bool On;
            public float Start;
        }

        private readonly GameObject root;
        private readonly Dictionary<string, Halo> halos = new Dictionary<string, Halo>();
        private readonly Material starMat, birdMat, wingMat, beakMat, eyeMat;
        private readonly Mesh starMesh;

        public BrickWallStunFx(Transform parent)
        {
            root = CardRushDraw.Node("BrickWallStunFx", parent);
            starMat = BrickWallLook.Unlit("BrickWall_StunStar", StarColor);
            birdMat = CardRushDraw.Opaque("BrickWall_Bird", StarColor);
            wingMat = CardRushDraw.Opaque("BrickWall_BirdWing", WingColor);
            beakMat = CardRushDraw.Opaque("BrickWall_BirdBeak", BeakColor);
            eyeMat = BrickWallLook.Unlit("BrickWall_BirdEye", EyeColor);
            starMesh = StarMesh(0.075f, 0.033f, 0.025f);
        }

        /// <summary>기절 중인가 — 그리는 틱이 기절 끝 틱보다 앞이면. 틱을 모르면 false.</summary>
        public static bool IsStunned(long stunUntilTick, double renderTick)
            => !double.IsNaN(renderTick) && stunUntilTick > (long)Math.Floor(renderTick);

        /// <summary>별이 도는 가운데(월드).</summary>
        public static Vector3 Center(Vector3 body) => body + Vector3.up * StarHeight;

        /// <summary>그 선수의 별(또는 새)이 지금 보이나.</summary>
        public bool IsShown(string id) => halos.TryGetValue(id, out var h) && h.On;

        /// <summary>보이는 별·새의 렌더러(시험이 화면 자리를 잰다).</summary>
        public void Visible(string id, List<Renderer> into)
        {
            into.Clear();
            if (!halos.TryGetValue(id, out var h) || !h.On) return;
            foreach (var r in h.Root.GetComponentsInChildren<Renderer>(false)) into.Add(r);
        }

        public int BirdsOf(string id)
        {
            if (!halos.TryGetValue(id, out var h) || !h.On || h.Birds == null) return 0;
            int n = 0;
            foreach (var b in h.Birds) if (b.gameObject.activeInHierarchy) n++;
            return n;
        }

        /// <summary>
        /// 한 선수의 한 프레임. <paramref name="longStun"/>이면 별이 더 많고, <paramref name="left"/>(1 → 0)만큼 고리가 남는다. <paramref name="body"/>는 몸 발밑(월드), <paramref name="frame"/>은 그 선수 탑 틀(+z가 바깥).
        /// </summary>
        public void Set(string id, bool mine, bool stunned, bool longStun, float left, Vector3 body, Quaternion frame, float now)
        {
            if (!halos.TryGetValue(id, out var h))
            {
                h = Build(id, mine);
                halos[id] = h;
            }
            if (stunned && !h.On) h.Start = now;
            h.On = stunned;
            //  망치에 머리를 맞은 다음에 핑 돈다.
            float k = now - h.Start - BrickJarTiming.Bonk;
            bool dizzy = stunned && k >= 0f;
            if (h.Root.activeSelf != dizzy) h.Root.SetActive(dizzy);
            if (!dizzy) return;

            float grow = k < 0.1f ? 0.4f + k / 0.1f * 0.6f : 1f;
            float size = (mine ? 1f : OtherScale) * grow;
            var center = Center(body);
            var side = frame * Vector3.right;
            var depth = frame * Vector3.forward;
            h.Root.transform.position = center;

            int stars = longStun ? LongStarCount : StarCount;
            for (int i = 0; i < h.Stars.Length; i++)
            {
                if (h.Stars[i].gameObject.activeSelf != i < stars) h.Stars[i].gameObject.SetActive(i < stars);
                float a = now * (longStun ? 8f : 6f) + i * 2f * Mathf.PI / stars;
                var at = center + side * (Mathf.Cos(a) * StarSide * size) + depth * (Mathf.Sin(a) * StarDepth * size) + Vector3.up * (Mathf.Sin(a) * 0.03f);
                h.Stars[i].SetPositionAndRotation(at, frame * Quaternion.Euler(0f, 0f, (now * 4f + i) * Mathf.Rad2Deg));
                h.Stars[i].localScale = Vector3.one * size;
            }
            h.Ring.transform.SetPositionAndRotation(center + Vector3.up * RingLift, frame * Quaternion.Euler(-90f, 0f, 0f));
            h.Ring.transform.localScale = Vector3.one * (mine ? 1f : OtherScale);
            FillRing(h, left);
            if (h.Birds == null) return;
            for (int i = 0; i < h.Birds.Length; i++)
            {
                float a = -now * 5f + i * Mathf.PI;
                var at = center + Vector3.up * BirdLift + side * (Mathf.Cos(a) * BirdSide * grow) + depth * (Mathf.Sin(a) * BirdDepth * grow);
                //  도는 쪽(a가 줄어드는 쪽)을 본다.
                var heading = side * Mathf.Sin(a) * BirdSide - depth * Mathf.Cos(a) * BirdDepth;
                h.Birds[i].SetPositionAndRotation(at, Quaternion.LookRotation(heading.sqrMagnitude > 1e-6f ? heading : side, Vector3.up));
                h.Birds[i].localScale = Vector3.one * grow;
                h.Wings[i].localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(now * 20f + i) * 40f);
            }
        }

        /// <summary>모두 숨긴다(판 상태가 없어졌을 때).</summary>
        public void HideAll()
        {
            foreach (var h in halos.Values)
            {
                if (!h.On) continue;
                h.On = false;
                h.Root.SetActive(false);
            }
        }

        public void Forget(string id)
        {
            if (!halos.TryGetValue(id, out var h)) return;
            BrickWallLook.Kill(h.Root);
            BrickWallLook.Kill(h.RingMesh);
            halos.Remove(id);
        }

        private Halo Build(string id, bool mine)
        {
            var go = CardRushDraw.Node("Stun_" + id, root.transform);
            var h = new Halo { Root = go, Stars = new Transform[LongStarCount] };
            for (int i = 0; i < LongStarCount; i++)
            {
                h.Stars[i] = BrickWallLook.MeshObject("Star", go.transform, starMesh, starMat, Vector3.zero, Quaternion.identity, Vector3.one).transform;
            }
            h.RingMesh = RingMesh();
            h.Ring = BrickWallLook.MeshObject("StunRing", go.transform, h.RingMesh, starMat, Vector3.zero, Quaternion.identity, Vector3.one);
            if (mine)
            {
                h.Birds = new Transform[BirdCount];
                h.Wings = new Transform[BirdCount];
                for (int i = 0; i < BirdCount; i++) h.Birds[i] = BuildBird(go.transform, out h.Wings[i]);
            }
            go.SetActive(false);
            return h;
        }

        //  시계 방향으로 줄어드는 고리. 삼각형 수만 바꾼다.
        private static Mesh RingMesh()
        {
            var points = new Vector3[(RingSteps + 1) * 2];
            for (int i = 0; i <= RingSteps; i++)
            {
                float a = i * 2f * Mathf.PI / RingSteps;
                var d = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f);
                points[i * 2] = d * RingRadius;
                points[i * 2 + 1] = d * (RingRadius - RingWidth);
            }
            var triangles = new int[RingSteps * 12];
            for (int i = 0, t = 0; i < RingSteps; i++)
            {
                int p = i * 2;
                foreach (int k in new[] { 0, 1, 2, 2, 1, 3, 0, 2, 1, 2, 3, 1 }) triangles[t++] = p + k;
            }
            var normals = new Vector3[points.Length];
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.forward;
            var mesh = new Mesh { name = "BrickWall_StunRing", hideFlags = HideFlags.DontSave, vertices = points, normals = normals, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void FillRing(Halo h, float left)
        {
            int steps = Mathf.CeilToInt(Mathf.Clamp01(left) * RingSteps);
            if (steps == h.RingLeft) return;
            h.RingLeft = steps;
            h.RingMesh.SetSubMesh(0, new UnityEngine.Rendering.SubMeshDescriptor(0, steps * 12), UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);
        }

        /// <summary>고리가 남은 비율(시험용).</summary>
        public float RingLeft(string id) => halos.TryGetValue(id, out var h) && h.On ? h.RingLeft / (float)RingSteps : 0f;

        //  앞(+z)을 보는 작은 노란 새: 몸·머리·부리·눈·날개.
        private Transform BuildBird(Transform parent, out Transform wing)
        {
            var bird = CardRushDraw.Node("Bird", parent).transform;
            Sphere("BirdBody", bird, new Vector3(0f, 0f, 0f), new Vector3(0.11f, 0.085f, 0.13f), birdMat);
            Sphere("BirdHead", bird, new Vector3(0f, 0.045f, 0.065f), Vector3.one * 0.065f, birdMat);
            CardRushDraw.Box("BirdBeak", bird, new Vector3(0f, 0.04f, 0.105f), new Vector3(0.025f, 0.018f, 0.035f), beakMat);
            foreach (float x in new[] { -0.022f, 0.022f })
            {
                CardRushDraw.Box("BirdEye", bird, new Vector3(x, 0.055f, 0.093f), Vector3.one * 0.012f, eyeMat);
            }
            wing = CardRushDraw.Node("BirdWingPivot", bird).transform;
            wing.localPosition = new Vector3(0f, 0.03f, -0.01f);
            Sphere("BirdWing", wing, new Vector3(0.03f, 0.01f, 0f), new Vector3(0.09f, 0.018f, 0.06f), wingMat);
            return bird;
        }

        private static void Sphere(string name, Transform parent, Vector3 at, Vector3 size, Material material)
        {
            var go = CardRushDraw.Primitive(PrimitiveType.Sphere, name, parent, material);
            go.transform.localPosition = at;
            go.transform.localScale = size;
        }

        /// <summary>두께 있는 다섯 꼭지 별(+z·-z 양쪽에서 보인다).</summary>
        private static Mesh StarMesh(float outer, float inner, float thickness)
        {
            var b = new BrickWallLook.Builder();
            var rim = new Vector3[10];
            for (int i = 0; i < 10; i++)
            {
                float a = i * Mathf.PI / 5f + Mathf.PI * 0.5f;
                float r = i % 2 == 0 ? outer : inner;
                rim[i] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f);
            }
            float hz = thickness * 0.5f;
            foreach (float z in new[] { hz, -hz })
            {
                var n = new Vector3(0f, 0f, Mathf.Sign(z));
                int c = b.Vertex(new Vector3(0f, 0f, z), n, new Vector2(0.5f, 0.5f));
                for (int i = 0; i < 10; i++)
                {
                    var p0 = rim[i] + Vector3.forward * z;
                    var p1 = rim[(i + 1) % 10] + Vector3.forward * z;
                    b.Tri(c, b.Vertex(p0, n, Vector2.zero), b.Vertex(p1, n, Vector2.one), n);
                }
            }
            for (int i = 0; i < 10; i++)
            {
                var p0 = rim[i];
                var p1 = rim[(i + 1) % 10];
                var n = Vector3.Cross(p1 - p0, Vector3.forward).normalized;
                if (Vector3.Dot(n, (p0 + p1) * 0.5f) < 0f) n = -n;
                int a0 = b.Vertex(p0 + Vector3.forward * hz, n, Vector2.zero);
                int a1 = b.Vertex(p1 + Vector3.forward * hz, n, Vector2.right);
                int a2 = b.Vertex(p1 - Vector3.forward * hz, n, Vector2.one);
                int a3 = b.Vertex(p0 - Vector3.forward * hz, n, Vector2.up);
                b.Quad(a0, a1, a2, a3, n);
            }
            return b.Build("BrickWall_Star");
        }

        public void Dispose()
        {
            if (root != null) BrickWallLook.Kill(root);
            foreach (var h in halos.Values) BrickWallLook.Kill(h.RingMesh);
            halos.Clear();
            foreach (UnityEngine.Object o in new UnityEngine.Object[] { starMat, birdMat, wingMat, beakMat, eyeMat, starMesh })
            {
                if (o != null) BrickWallLook.Kill(o);
            }
        }
    }
}
