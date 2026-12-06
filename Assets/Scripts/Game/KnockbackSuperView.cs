using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 필살기 그림. 든 틱부터 터지는 틱까지 머리 위로 원기둥 망치가 올라가고 바닥에 닿는 범위 고리가 차오른다.
    /// 터지는 틱엔 범위만큼 퍼지는 고리가 번쩍인다. 서버가 "취소"로 끝내면(드는 사이 날려짐) 상태에서 기록이 지워져 바로 사라진다.
    /// </summary>
    public class KnockbackSuperView : IStartable, System.IDisposable
    {
        private const float HammerBaseHeight = 2.0f;
        private const float HammerRise = 1.2f;
        private const float RingHeight = 0.04f;
        private const int RingSegments = 48;

        private readonly GameFramework.Runner.IRunner runner;
        private readonly KnockbackClientState state;
        private readonly KnockbackConfig config;
        private readonly ActorRegistry actors;
        private readonly EntityRenderClock renderClock;
        private readonly IPlayerContext playerContext;
        private readonly KnockbackTheme theme;
        private readonly KnockbackShapes shapes = new KnockbackShapes();

        private GameObject root;
        private Mesh discMesh;
        private Material hammerMaterial;
        private Material ringMaterial;
        private KnockbackLateUpdateDriver driver;
        private readonly Dictionary<string, Vector3> lastPosition = new Dictionary<string, Vector3>();
        private readonly List<GameObject> hammers = new List<GameObject>();
        private readonly List<GameObject> rings = new List<GameObject>();
        private int hammersUsed;
        private int ringsUsed;

        public KnockbackSuperView(GameFramework.Runner.IRunner runner, KnockbackClientState state,
                                  KnockbackConfig config, ActorRegistry actors,
                                  EntityRenderClock renderClock, IPlayerContext playerContext, KnockbackTheme theme)
        {
            this.theme = theme;
            this.renderClock = renderClock;
            this.playerContext = playerContext;
            this.runner = runner;
            this.state = state;
            this.config = config;
            this.actors = actors;
        }

        public void Start()
        {
            root = new GameObject("KnockbackSuper");
            discMesh = BuildDiscMesh();
            hammerMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color(1f, 0.75f, 0.15f) };
            ringMaterial = KnockbackAimIndicatorView.CreateTransparentMaterial();
            driver = KnockbackLateUpdateDriver.Create("KnockbackSuperViewDriver", Place);
        }

        private void Place()
        {
            if (runner?.tickUpdater == null || root == null)
            {
                return;
            }
            double interval = runner.tickUpdater.interval;
            if (interval <= 0d)
            {
                return;
            }
            double ownRenderTick = (runner.tickUpdater.elapsedTime - interval) / interval;
            double secondsPerTick = renderClock.SecondsPerTick;
            //  지우기는 늦은 쪽 시계(남을 그리는 보간 시계)로 한다 — 내 시계로 지우면 남의 터짐이 보이기 전에 사라진다.
            double oldestTick = KnockbackItemDisplay.SuperRenderTick(false, ownRenderTick, renderClock.TimeFor(null), secondsPerTick);
            long slamTicks = (long)(KnockbackItemDisplay.SlamFlashSeconds / interval) + 5;
            state.PruneSupers((long)System.Math.Floor(System.Math.Min(ownRenderTick, oldestTick)), slamTicks);

            hammersUsed = 0;
            ringsUsed = 0;
            foreach (var kv in state.Supers)
            {
                var s = kv.Value;
                bool mine = s.UserId == playerContext.entityId;
                double renderTick = KnockbackItemDisplay.SuperRenderTick(mine, ownRenderTick, renderClock.TimeFor(s.UserId), secondsPerTick);
                float windup = KnockbackItemDisplay.WindupProgress01(renderTick, s.StartTick, s.SlamTick);
                float flash = KnockbackItemDisplay.SlamFlash01(renderTick, s.SlamTick, (float)interval);
                if (renderTick < s.StartTick)
                {
                    continue;
                }

                Vector3 at = PositionOf(s);
                lastPosition[s.UserId] = at;
                if (renderTick < s.SlamTick)
                {
                    var h = NextHammer();
                    Pose(h, at, windup, -1f);
                    var r = NextRing();
                    SetRing(r, at, config.SuperRadius * windup, theme.SuperWindup);
                }
                else if (flash > 0f)
                {
                    if (theme.Kind != KnockbackThemeKind.Plain) Pose(NextHammer(), at, 1f, 1f - flash);
                    var r = NextRing();
                    float expand = 1f - flash;
                    var c = theme.Kind == KnockbackThemeKind.Arcade
                        ? KnockbackTheme.FromHsl(Mathf.Repeat(Time.time * 1.5f, 1f), 1f, 0.75f)
                        : theme.SuperSlam;
                    c.a = theme.SuperSlam.a * flash;
                    SetRing(r, at, config.SuperRadius * Mathf.Lerp(0.6f, 1f, expand), c);
                }
            }
            HideUnused(hammers, hammersUsed);
            HideUnused(rings, ringsUsed);
        }

        /// <summary>
        /// 망치 자세. windup = 드는 정도 0~1, slam = 터진 뒤 지난 정도 0~1(터지기 전이면 음수).
        /// 기본 = 머리 위로 오르는 원기둥, 용암 분화 = 발밑에서 솟는 용암 기둥, 오락실 뿅망치 = 뒤로 젖혔다 앞으로 내리친다.
        /// </summary>
        private void Pose(GameObject h, Vector3 at, float windup, float slam)
        {
            switch (theme.Kind)
            {
                case KnockbackThemeKind.Lava:
                {
                    h.transform.position = at;
                    float height = slam < 0f ? 0.25f + windup * 0.9f : Mathf.Lerp(4.5f, 0.2f, slam);
                    float radius = slam < 0f ? 0.5f + windup * 0.3f : Mathf.Lerp(1.2f, 2.2f, slam);
                    h.transform.localScale = new Vector3(radius, height, radius);
                    // 필살기마다 자기 재질 — 동시에 둘이 뜨면 서로의 투명도를 덮지 않게.
                    var m = h.transform.GetChild(0).GetComponent<MeshRenderer>().sharedMaterial;
                    var c = m.color;
                    c.a = slam < 0f ? 0.75f : 0.9f * (1f - slam);
                    m.color = c;
                    break;
                }
                case KnockbackThemeKind.Arcade:
                {
                    h.transform.position = at + Vector3.up * 0.9f;
                    float angle = slam < 0f ? Mathf.Lerp(-10f, -70f, windup) : Mathf.Lerp(-70f, 85f, Mathf.Clamp01(slam * 5f));
                    h.transform.rotation = Quaternion.Euler(angle, 0f, 0f);
                    break;
                }
                default:
                    h.transform.position = at + Vector3.up * (HammerBaseHeight + HammerRise * windup);
                    break;
            }
        }

        private GameObject BuildThemedHammer()
        {
            var go = new GameObject(theme.Kind == KnockbackThemeKind.Lava ? "Eruption" : "PyoHammer");
            go.transform.SetParent(root.transform, false);
            if (theme.Kind == KnockbackThemeKind.Lava)
            {
                KnockbackShapes.Piece(shapes.Frustum(1f, 0.7f, 16), go.transform, Vector3.zero, Vector3.one,
                                      shapes.FreshClear(new Color(1f, 0.55f, 0.15f, 0.8f)));
                KnockbackShapes.Piece(shapes.Frustum(0.55f, 0.3f, 12), go.transform, Vector3.zero, new Vector3(1f, 1.15f, 1f),
                                      shapes.Unlit(KnockbackTheme.Hex(0xFFF1A8)));
            }
            else
            {
                // 손잡이(아래 끝이 회전축) + 눕힌 분홍 머리 + 양 끝 노란 캡.
                KnockbackShapes.Prim(PrimitiveType.Cylinder, go.transform, new Vector3(0f, 0.9f, 0f), new Vector3(0.16f, 0.9f, 0.16f),
                                     shapes.Lit(Color.white));
                var headRot = Quaternion.Euler(0f, 0f, 90f);
                KnockbackShapes.Prim(PrimitiveType.Cylinder, go.transform, new Vector3(0f, 1.95f, 0f), new Vector3(1f, 0.55f, 1f),
                                     shapes.Lit(KnockbackTheme.Hex(0xFF5FA2)), headRot);
                foreach (float side in new[] { -1f, 1f })
                    KnockbackShapes.Prim(PrimitiveType.Cylinder, go.transform, new Vector3(0.55f * side, 1.95f, 0f), new Vector3(1.04f, 0.07f, 1.04f),
                                         shapes.Lit(KnockbackTheme.Hex(0xFFE45A)), headRot);
            }
            return go;
        }

        // 드는 동안은 쓴 사람 몸을 따라가고, 몸이 없으면 마지막 자리나 사건이 알려 준 자리를 쓴다.
        private Vector3 PositionOf(KnockbackSuperInfo s)
        {
            var visual = actors.Get(s.UserId)?.visualGameObject;
            if (visual != null)
            {
                var p = visual.transform.position;
                return new Vector3(p.x, 0f, p.z);
            }
            if (lastPosition.TryGetValue(s.UserId, out var last)) return last;
            return new Vector3(s.Position.x, 0f, s.Position.y);
        }

        private GameObject NextHammer()
        {
            if (hammersUsed >= hammers.Count && theme.Kind != KnockbackThemeKind.Plain)
            {
                hammers.Add(BuildThemedHammer());
            }
            if (hammersUsed >= hammers.Count)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.Destroy(go.GetComponent<Collider>());
                go.name = "SuperHammer";
                go.transform.SetParent(root.transform, false);
                go.transform.localScale = new Vector3(0.9f, 0.35f, 0.9f);
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = hammerMaterial;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                hammers.Add(go);
            }
            var h = hammers[hammersUsed++];
            h.SetActive(true);
            return h;
        }

        private GameObject NextRing()
        {
            if (ringsUsed >= rings.Count)
            {
                var go = new GameObject("SuperRing");
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = discMesh;
                var r = go.AddComponent<MeshRenderer>();
                // 고리마다 색이 달라야 해서 재질을 하나씩 따로 쓴다.
                r.sharedMaterial = new Material(ringMaterial);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                rings.Add(go);
            }
            var ring = rings[ringsUsed++];
            ring.SetActive(true);
            return ring;
        }

        private static void SetRing(GameObject ring, Vector3 at, float radius, Color color)
        {
            ring.transform.position = new Vector3(at.x, RingHeight, at.z);
            ring.transform.localScale = new Vector3(radius, 1f, radius);
            ring.GetComponent<MeshRenderer>().sharedMaterial.color = color;
        }

        private static void HideUnused(List<GameObject> pool, int used)
        {
            for (int i = used; i < pool.Count; i++) pool[i].SetActive(false);
        }

        // 반지름 1짜리 납작한 원판(+y를 본다). 크기는 스케일로 바꾼다.
        private static Mesh BuildDiscMesh()
        {
            var verts = new Vector3[RingSegments + 1];
            var tris = new int[RingSegments * 3];
            for (int i = 0; i < RingSegments; i++)
            {
                float a = i * Mathf.PI * 2f / RingSegments;
                verts[i + 1] = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                int t = i * 3;
                tris[t] = 0;
                tris[t + 1] = (i + 1) % RingSegments + 1;
                tris[t + 2] = i + 1;
            }
            var mesh = new Mesh { name = "SuperDisc", vertices = verts, triangles = tris };
            mesh.RecalculateBounds();
            return mesh;
        }

        public void Dispose()
        {
            if (driver != null) Object.Destroy(driver.gameObject);
            foreach (var r in rings)
            {
                if (r != null) Object.Destroy(r.GetComponent<MeshRenderer>().sharedMaterial);
            }
            if (root != null) Object.Destroy(root);
            if (discMesh != null) Object.Destroy(discMesh);
            if (hammerMaterial != null) Object.Destroy(hammerMaterial);
            if (ringMaterial != null) Object.Destroy(ringMaterial);
            shapes.Dispose();
        }
    }
}
