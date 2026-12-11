using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 방패를 든 몸에 반투명 보호막 구체를 두른다(방패 프리팹의 보호막 재질). 막으면 그 자리 보호막이 0.25초 동안
    /// 부풀며 사라지고 조각 여섯이 튄다. 언제 다시 보일지는 <see cref="KnockbackShieldBubbleRule"/>이 정한다.
    /// </summary>
    public class KnockbackShieldBubbleView : IStartable, System.IDisposable
    {
        private const float DiameterPerBodyRadius = 2.3f;
        private const float CenterHeight = 0.9f;
        private const float PopSeconds = 0.25f;
        private const float PopGrow = 1.6f;
        private const float ShardSeconds = 0.55f;
        private const float ShardSpeed = 4.5f;
        private const float ShardGravity = 14f;
        private const float ShardSize = 0.22f;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Color FallbackColor = new Color(0.45f, 0.8f, 1f, 0.35f);

        private sealed class Pop
        {
            public GameObject go;
            public float started;
        }

        private sealed class Shard
        {
            public GameObject go;
            public float started;
            public Vector3 velocity;
        }

        private readonly ActorRegistry actors;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly KnockbackClientState state;
        private readonly KnockbackConfig config;
        private readonly KnockbackItemModelLibrary library;
        private readonly KnockbackFxSource fxSource;

        private readonly Dictionary<string, GameObject> bubbles = new Dictionary<string, GameObject>();
        private readonly List<Pop> pops = new List<Pop>();
        private readonly List<string> gone = new List<string>();
        private readonly List<Shard> shards = new List<Shard>();
        private readonly KnockbackShieldBubbleRule rule = new KnockbackShieldBubbleRule();
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private Mesh sphere;
        private Mesh cube;
        private Material bubbleMaterial;
        private Material fallback;
        private KnockbackLateUpdateDriver driver;

        public KnockbackShieldBubbleView(ActorRegistry actors, GameFramework.World.EntityRegistry entityRegistry, KnockbackClientState state,
                                         KnockbackConfig config, KnockbackItemModelLibrary library, KnockbackFxSource fxSource)
        {
            this.actors = actors;
            this.entityRegistry = entityRegistry;
            this.state = state;
            this.config = config;
            this.library = library;
            this.fxSource = fxSource;
        }

        /// <summary>보호막을 두르는가: 방패를 들었고 아직 탈락하지 않았다.</summary>
        public static bool ShowsBubble(KnockbackSkill skill, bool eliminated) => skill == KnockbackSkill.Shield && !eliminated;

        public void Start()
        {
            var probe = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere = probe.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(probe);
            var cubeProbe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube = cubeProbe.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(cubeProbe);
            fxSource.Fx += OnFx;
            fxSource.ServerShieldBlocked += OnServerBlocked;
            driver = KnockbackLateUpdateDriver.Create("KnockbackShieldBubbleDriver", Place);
        }

        private void OnServerBlocked(string blockerId) => rule.OnBlocked(blockerId, confirmed: true, Time.unscaledTime);

        private void OnFx(KnockbackFx fx)
        {
            if (fx.Kind == KnockbackFxKind.ItemPicked && fx.ItemKind == (int)KnockbackItemKind.Shield && fx.ActorId != null)
            {
                rule.OnShieldPicked(fx.ActorId);
                return;
            }
            if (fx.Kind != KnockbackFxKind.ShieldBlocked || fx.TargetId == null) return;
            //  서버 사건이 먼저 왔으면 이미 확인됨 — 규칙이 확인을 되돌리지 않는다.
            rule.OnBlocked(fx.TargetId, confirmed: false, Time.unscaledTime);
            var actor = actors.Get(fx.TargetId);
            if (actor == null || actor.visualGameObject == null) return;
            var center = actor.visualGameObject.transform.position + Vector3.up * CenterHeight;
            var go = CreateSphere("ShieldPop_" + fx.TargetId);
            go.transform.position = center;
            pops.Add(new Pop { go = go, started = Time.unscaledTime });
            foreach (var dir in KnockbackShieldBubbleRule.ShardDirections(fx.Direction))
            {
                var piece = CreatePiece(cube, "ShieldShard");
                piece.transform.position = center + dir * Diameter() * 0.5f;
                piece.transform.rotation = Random.rotation;
                piece.transform.localScale = Vector3.one * ShardSize;
                shards.Add(new Shard { go = piece, started = Time.unscaledTime, velocity = dir * ShardSpeed });
            }
        }

        private void Place()
        {
            foreach (var actor in actors.All)
            {
                string id = actor.entityId;
                var model = actor.visualGameObject;
                var skill = entityRegistry.Get(id)?.Get<KnockbackGun>()?.Skill ?? KnockbackSkill.None;
                bool show = model != null && rule.Shows(id, skill, state.IsEliminated(id), Time.unscaledTime);
                if (!bubbles.TryGetValue(id, out var go))
                {
                    if (!show) continue;
                    go = CreateSphere("ShieldBubble_" + id);
                    bubbles[id] = go;
                }
                if (go.activeSelf != show) go.SetActive(show);
                if (show) go.transform.position = model.transform.position + Vector3.up * CenterHeight;
            }

            //  방패 프리팹이 늦게 읽혀 대신 재질로 만들었으면, 읽힌 뒤 한 번 진짜 재질로 바꾼다.
            var material = Material();
            if (material != bubbleMaterial)
            {
                bubbleMaterial = material;
                foreach (var b in bubbles.Values) b.GetComponent<MeshRenderer>().sharedMaterial = material;
            }

            gone.Clear();
            foreach (var pair in bubbles)
            {
                if (!actors.Contains(pair.Key)) gone.Add(pair.Key);
            }
            foreach (var id in gone)
            {
                Object.Destroy(bubbles[id]);
                bubbles.Remove(id);
            }

            MoveShards();
            for (int i = pops.Count - 1; i >= 0; i--)
            {
                float t = (Time.unscaledTime - pops[i].started) / PopSeconds;
                if (t >= 1f)
                {
                    Object.Destroy(pops[i].go);
                    pops.RemoveAt(i);
                    continue;
                }
                var r = pops[i].go.GetComponent<MeshRenderer>();
                pops[i].go.transform.localScale = Vector3.one * Diameter() * Mathf.Lerp(1f, PopGrow, t);
                var color = BaseColor(r.sharedMaterial);
                color.a *= 1f - t;
                r.GetPropertyBlock(block);
                block.SetColor(BaseColorId, color);
                r.SetPropertyBlock(block);
            }
        }

        private void MoveShards()
        {
            float dt = Time.unscaledDeltaTime;
            for (int i = shards.Count - 1; i >= 0; i--)
            {
                var s = shards[i];
                float t = (Time.unscaledTime - s.started) / ShardSeconds;
                if (t >= 1f)
                {
                    Object.Destroy(s.go);
                    shards.RemoveAt(i);
                    continue;
                }
                s.velocity += Vector3.down * ShardGravity * dt;
                s.go.transform.position += s.velocity * dt;
                s.go.transform.Rotate(540f * dt, 360f * dt, 0f);
                s.go.transform.localScale = Vector3.one * ShardSize * (1f - t);
            }
        }

        private float Diameter() => config.HitRadius * DiameterPerBodyRadius;

        private GameObject CreateSphere(string name)
        {
            var go = CreatePiece(sphere, name);
            go.transform.localScale = Vector3.one * Diameter();
            return go;
        }

        private GameObject CreatePiece(Mesh mesh, string name)
        {
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sharedMaterial = Material();
            return go;
        }

        private Material Material()
        {
            var m = library.ShieldBubbleMaterial;
            if (m != null) return m;
            if (fallback == null)
            {
                fallback = KnockbackAimIndicatorView.CreateTransparentMaterial();
                if (fallback != null) fallback.color = FallbackColor;
            }
            return fallback;
        }

        private static Color BaseColor(Material m)
            => m != null && m.HasProperty(BaseColorId) ? m.GetColor(BaseColorId) : FallbackColor;

        public void Dispose()
        {
            fxSource.Fx -= OnFx;
            fxSource.ServerShieldBlocked -= OnServerBlocked;
            if (driver != null) Object.Destroy(driver.gameObject);
            foreach (var go in bubbles.Values) if (go != null) Object.Destroy(go);
            foreach (var p in pops) if (p.go != null) Object.Destroy(p.go);
            foreach (var s in shards) if (s.go != null) Object.Destroy(s.go);
            bubbles.Clear();
            pops.Clear();
            shards.Clear();
            if (fallback != null) Object.Destroy(fallback);
        }
    }
}
