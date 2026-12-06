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
        private static readonly Color WindupColor = new Color(1f, 0.8f, 0.2f, 0.45f);
        private static readonly Color SlamColor = new Color(1f, 0.95f, 0.6f, 0.8f);

        private readonly GameFramework.Runner.IRunner runner;
        private readonly KnockbackClientState state;
        private readonly KnockbackConfig config;
        private readonly ActorRegistry actors;
        private readonly EntityRenderClock renderClock;
        private readonly IPlayerContext playerContext;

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
                                  EntityRenderClock renderClock, IPlayerContext playerContext)
        {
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
                    h.transform.position = at + Vector3.up * (HammerBaseHeight + HammerRise * windup);
                    var r = NextRing();
                    SetRing(r, at, config.SuperRadius * windup, WindupColor);
                }
                else if (flash > 0f)
                {
                    var r = NextRing();
                    float expand = 1f - flash;
                    var c = SlamColor;
                    c.a *= flash;
                    SetRing(r, at, config.SuperRadius * Mathf.Lerp(0.6f, 1f, expand), c);
                }
            }
            HideUnused(hammers, hammersUsed);
            HideUnused(rings, ringsUsed);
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
        }
    }
}
