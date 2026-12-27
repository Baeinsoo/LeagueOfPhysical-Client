using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 내 몸 발밑에 초록 고리를 깐다(머리 위 내 이름과 같은 색 — 브롤스타즈처럼 나는 초록) — 여럿이 뒤엉켜 머리 위 이름이 겹쳐도 나를 이 고리로 찾는다.
    /// 팀전 팀 원판(지름 1.4)보다 살짝 크게, 그 위에 깐다. 탈락했거나 떨어지는 중이면 숨긴다.
    /// 둘레에 어두운 테두리를 두른다 — 무지개 바닥의 초록 띠가 지나가도 고리가 묻히지 않게.
    /// </summary>
    public class KnockbackSelfRingView : IStartable, System.IDisposable
    {
        public const float InnerRadius = 0.66f;
        public const float OuterRadius = 0.84f;
        private const float Height = 0.03f;
        private const int Segments = 48;
        public static readonly Color RingColor = KnockbackHeadDisplay.SelfColor;
        public const float EdgeInnerRadius = 0.62f;
        public const float EdgeOuterRadius = 0.88f;
        public static readonly Color EdgeColor = KnockbackTheme.Hex(0x14301A);
        private const float EdgeHeight = 0.025f;

        private readonly ActorRegistry actors;
        private readonly KnockbackClientState state;
        private readonly IGameDataStore gameDataStore;
        private readonly MatchLineupState lineup;

        private GameObject ring;
        private Mesh mesh;
        private Material material;
        private Mesh edgeMesh;
        private Material edgeMaterial;
        private KnockbackLateUpdateDriver driver;

        public KnockbackSelfRingView(ActorRegistry actors, KnockbackClientState state, IGameDataStore gameDataStore, MatchLineupState lineup)
        {
            this.lineup = lineup;
            this.actors = actors;
            this.state = state;
            this.gameDataStore = gameDataStore;
        }

        /// <summary>바닥에 눕힌 납작한 고리(위를 보는 면). 안쪽·바깥쪽 꼭짓점이 번갈아 놓인다.</summary>
        public static Mesh Annulus(float inner, float outer, int segments)
        {
            var vertices = new Vector3[segments * 2];
            var triangles = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                var dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                vertices[i * 2] = dir * inner;
                vertices[i * 2 + 1] = dir * outer;
                int a = i * 2, b = i * 2 + 1, c = (i * 2 + 2) % vertices.Length, d = (i * 2 + 3) % vertices.Length;
                // 위에서 봤을 때 시계 방향 = 위를 보는 면.
                triangles[i * 6] = a; triangles[i * 6 + 1] = c; triangles[i * 6 + 2] = b;
                triangles[i * 6 + 3] = b; triangles[i * 6 + 4] = c; triangles[i * 6 + 5] = d;
            }
            var mesh = new Mesh { name = "KnockbackSelfRing", vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public void Start()
        {
            mesh = Annulus(InnerRadius, OuterRadius, Segments);
            material = UnlitMaterial(RingColor);
            ring = new GameObject("KnockbackSelfRing");
            AddRenderer(ring, mesh, material);
            // 테두리는 고리 바로 아래에 깔아 고리 안팎으로 어두운 띠만 보이게 한다.
            edgeMesh = Annulus(EdgeInnerRadius, EdgeOuterRadius, Segments);
            edgeMaterial = UnlitMaterial(EdgeColor);
            var edge = new GameObject("KnockbackSelfRingEdge");
            edge.transform.SetParent(ring.transform, false);
            edge.transform.localPosition = new Vector3(0f, EdgeHeight - Height, 0f);
            AddRenderer(edge, edgeMesh, edgeMaterial);
            ring.SetActive(false);
            driver = KnockbackLateUpdateDriver.Create("KnockbackSelfRingDriver", Place);
        }

        private static Material UnlitMaterial(Color color)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = color };
            m.SetFloat("_Cull", 0f);   // 감는 방향과 상관없이 위에서 보이게(양면)
            return m;
        }

        private static void AddRenderer(GameObject go, Mesh sharedMesh, Material sharedMaterial)
        {
            go.AddComponent<MeshFilter>().sharedMesh = sharedMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = sharedMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private void Place()
        {
            string me = gameDataStore?.userEntityId;
            var actor = string.IsNullOrEmpty(me) ? null : actors.Get(me);
            var model = actor?.visualGameObject;
            bool visible = model != null && !lineup.Active && !state.IsEliminated(me) && KnockbackTeamRingView.ShowsRing(model.transform.position.y);
            if (ring.activeSelf != visible) ring.SetActive(visible);
            if (!visible) return;
            var p = model.transform.position;
            ring.transform.position = new Vector3(p.x, Height, p.z);
        }

        public void Dispose()
        {
            if (driver != null) Object.Destroy(driver.gameObject);
            if (ring != null) Object.Destroy(ring);
            if (mesh != null) Object.Destroy(mesh);
            if (material != null) Object.Destroy(material);
            if (edgeMesh != null) Object.Destroy(edgeMesh);
            if (edgeMaterial != null) Object.Destroy(edgeMaterial);
        }
    }
}
