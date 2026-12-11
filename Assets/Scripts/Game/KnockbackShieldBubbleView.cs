using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 방패를 든 몸에 반투명 보호막 구체를 두른다(방패 프리팹의 보호막 재질). 막으면 그 자리 보호막이 0.25초 동안
    /// 부풀며 사라진다 — 조각 튀는 것은 연출 규칙(<see cref="KnockbackJuiceRules"/>)의 반짝이가 맡는다.
    /// </summary>
    public class KnockbackShieldBubbleView : IStartable, System.IDisposable
    {
        private const float DiameterPerBodyRadius = 2.3f;
        private const float CenterHeight = 0.9f;
        private const float PopSeconds = 0.25f;
        private const float PopGrow = 1.6f;
        //  막은 뒤 서버 값이 방패를 지울 때까지(왕복 시간쯤) 보호막을 다시 켜지 않는다.
        private const float HideAfterBlockSeconds = 0.6f;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Color FallbackColor = new Color(0.45f, 0.8f, 1f, 0.35f);

        private sealed class Pop
        {
            public GameObject go;
            public float started;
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
        private readonly Dictionary<string, float> hiddenUntil = new Dictionary<string, float>();
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private Mesh sphere;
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
            fxSource.Fx += OnFx;
            driver = KnockbackLateUpdateDriver.Create("KnockbackShieldBubbleDriver", Place);
        }

        private void OnFx(KnockbackFx fx)
        {
            if (fx.Kind != KnockbackFxKind.ShieldBlocked || fx.TargetId == null) return;
            var actor = actors.Get(fx.TargetId);
            if (actor == null || actor.visualGameObject == null) return;
            var go = CreateSphere("ShieldPop_" + fx.TargetId);
            go.transform.position = actor.visualGameObject.transform.position + Vector3.up * CenterHeight;
            pops.Add(new Pop { go = go, started = Time.unscaledTime });
            hiddenUntil[fx.TargetId] = Time.unscaledTime + HideAfterBlockSeconds;
        }

        private void Place()
        {
            foreach (var actor in actors.All)
            {
                string id = actor.entityId;
                var model = actor.visualGameObject;
                var skill = entityRegistry.Get(id)?.Get<KnockbackGun>()?.Skill ?? KnockbackSkill.None;
                bool show = model != null && ShowsBubble(skill, state.IsEliminated(id))
                            && (!hiddenUntil.TryGetValue(id, out var until) || Time.unscaledTime >= until);
                if (!bubbles.TryGetValue(id, out var go))
                {
                    if (!show) continue;
                    go = CreateSphere("ShieldBubble_" + id);
                    bubbles[id] = go;
                }
                if (go.activeSelf != show) go.SetActive(show);
                if (show) go.transform.position = model.transform.position + Vector3.up * CenterHeight;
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

        private float Diameter() => config.HitRadius * DiameterPerBodyRadius;

        private GameObject CreateSphere(string name)
        {
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = sphere;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sharedMaterial = Material();
            go.transform.localScale = Vector3.one * Diameter();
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
            if (driver != null) Object.Destroy(driver.gameObject);
            foreach (var go in bubbles.Values) if (go != null) Object.Destroy(go);
            foreach (var p in pops) if (p.go != null) Object.Destroy(p.go);
            bubbles.Clear();
            pops.Clear();
            if (fallback != null) Object.Destroy(fallback);
        }
    }
}
