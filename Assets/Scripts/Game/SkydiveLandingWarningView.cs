using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 내 몸이 떨어지는 동안 몸 둘레에 고리를 띄워 "이대로 닿으면 어떻게 되나"를 보여 준다 —
    /// 빨강 = 반죽(발판 부활), 노랑 = 엉덩방아, 없음 = 그냥 착지. 위에서 보는 카메라에도 보이게 바닥과 나란한 고리다.
    /// 감속하면 빨강 → 노랑 → 사라짐으로 바뀌어, 문턱에 아슬아슬했는지가 눈에 보인다.
    /// </summary>
    public sealed class SkydiveLandingWarningView : ILateTickable, System.IDisposable
    {
        public const string RingName = "LandingWarning";
        public static readonly Color LethalColor = new Color(1f, 0.22f, 0.16f);
        public static readonly Color StumbleColor = new Color(1f, 0.84f, 0.2f);

        private const int Dashes = 12;
        private const float Radius = 1.15f;

        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly ActorRegistry actorRegistry;
        private readonly IGameDataStore gameDataStore;
        private readonly SkydiveConfig config;

        private GameObject ring;
        private Material lethalMat, stumbleMat;
        private readonly Renderer[] dashes = new Renderer[Dashes];

        public SkydiveLandingWarningView(GameFramework.World.EntityRegistry entityRegistry, ActorRegistry actorRegistry,
                                         IGameDataStore gameDataStore, SkydiveConfig config)
        {
            this.entityRegistry = entityRegistry;
            this.actorRegistry = actorRegistry;
            this.gameDataStore = gameDataStore;
            this.config = config;
        }

        public void LateTick()
        {
            var warning = CurrentWarning(out var visual);
            if (warning == SkydiveLandingWarning.None)
            {
                if (ring != null) ring.SetActive(false);
                return;
            }

            Ensure(visual);
            ring.SetActive(true);
            var material = warning == SkydiveLandingWarning.Lethal ? lethalMat : stumbleMat;
            foreach (var dash in dashes) dash.sharedMaterial = material;

            //  빨강은 빠르게, 노랑은 느리게 숨 쉰다.
            float t = Time.time;
            float pulse = 1f + 0.12f * Mathf.Sin(t * (warning == SkydiveLandingWarning.Lethal ? 14f : 7f));
            ring.transform.localPosition = Vector3.up * (config.BodyHeight * 0.5f);
            ring.transform.rotation = Quaternion.Euler(0f, t * 90f, 0f);
            ring.transform.localScale = Vector3.one * pulse;
        }

        private SkydiveLandingWarning CurrentWarning(out Transform visual)
        {
            visual = null;
            string mine = gameDataStore?.userEntityId;
            if (string.IsNullOrEmpty(mine))
            {
                return SkydiveLandingWarning.None;
            }
            var entity = entityRegistry.Get(mine);
            if (entity == null || entity.Has<SkydiveDowned>()
                || actorRegistry.TryGet(mine, out var actor) == false || actor == null || actor.visualGameObject == null)
            {
                return SkydiveLandingWarning.None;
            }
            visual = actor.visualGameObject.transform;
            float downward = -(entity.Get<GameFramework.World.Velocity>()?.Linear.Y ?? 0f);
            bool grounded = entity.Get<GameFramework.World.GroundState>()?.IsGrounded ?? false;
            return SkydiveStumbleLook.Warning(downward, grounded, config);
        }

        //  고리는 몸 뿌리의 자식이라 보간된 몸을 그대로 따라간다. 몸이 새로 생기면(부활) 옮겨 단다.
        private void Ensure(Transform visual)
        {
            if (ring == null)
            {
                lethalMat = Unlit("LandingWarning_Lethal", LethalColor);
                stumbleMat = Unlit("LandingWarning_Stumble", StumbleColor);
                ring = new GameObject(RingName);
                for (int i = 0; i < Dashes; i++)
                {
                    var dash = CardRushDraw.Primitive(PrimitiveType.Cube, "Dash", ring.transform, lethalMat);
                    float angle = i * 360f / Dashes;
                    dash.transform.localRotation = Quaternion.Euler(0f, angle, 0f);
                    dash.transform.localPosition = Quaternion.Euler(0f, angle, 0f) * new Vector3(Radius, 0f, 0f);
                    dash.transform.localScale = new Vector3(0.09f, 0.04f, 0.38f);
                    dashes[i] = dash.GetComponent<Renderer>();
                }
            }
            if (ring.transform.parent != visual)
            {
                ring.transform.SetParent(visual, false);
            }
        }

        //  빛처럼 명암 없이 — 그늘진 쪽에서도 색이 같아야 경계로 읽힌다.
        private static Material Unlit(string name, Color color) =>
            new Material(Shader.Find("Sprites/Default")) { name = name, hideFlags = HideFlags.DontSave, color = color };

        public void Dispose()
        {
            if (ring != null) Destroy(ring);
            if (lethalMat != null) Destroy(lethalMat);
            if (stumbleMat != null) Destroy(stumbleMat);
            ring = null;
        }

        private static void Destroy(Object o)
        {
            if (UnityEngine.Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
