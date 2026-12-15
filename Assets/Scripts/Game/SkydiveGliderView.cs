using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 몸마다 패러세일 글라이더 — 캐노피(아트 프리팹) + 코드로 만든 손잡이 막대와 줄.
    /// 패러세일이면 톡 튀어나오듯 펼치고, 그만두면 빠르게 접는다. 옆으로 움직이면 그쪽으로 살짝 기운다.
    /// 글라이더 루트의 로컬 값만 쓰므로 몸 보간기와 순서를 다투지 않는다. 몸 기울기는 <see cref="PostureTiltView"/>가
    /// Model 자식에만 얹으므로, 뿌리 자식인 글라이더는 그 각(<see cref="PostureTiltView.CurrentPitch"/>)을 같은 축으로 따로 따라간다.
    /// </summary>
    public sealed class SkydiveGliderView : ILateTickable, System.IDisposable
    {
        public const string RootName = "Glider";
        private const float BankDegreesPerSecond = 60f;
        private const float HandleDiameter = 0.07f;
        private const float LineWidth = 0.012f;
        private static readonly Color HandleColor = new Color(1f, 0.55f, 0.1f);
        private static readonly Color LineColor = new Color(0.88f, 0.88f, 0.9f);

        private sealed class Glider
        {
            public GameObject Visual;
            public Transform Root;
            public bool Shown;
            public float ToggledAt;
            public float FromScale;
            public float Bank;
            public float LastNow;
        }

        private readonly ActorRegistry actorRegistry;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly SkydiveGliderModel model;
        private readonly Dictionary<string, Glider> gliders = new Dictionary<string, Glider>();
        private readonly List<string> gone = new List<string>();
        private Material sharedMaterial;

        public SkydiveGliderView(ActorRegistry actorRegistry, GameFramework.World.EntityRegistry entityRegistry, SkydiveGliderModel model)
        {
            this.actorRegistry = actorRegistry;
            this.entityRegistry = entityRegistry;
            this.model = model;
        }

        public void LateTick() => Tick(Time.time);

        internal bool TryGetGlider(string entityId, out Transform glider)
        {
            glider = gliders.TryGetValue(entityId, out var g) && g.Root != null ? g.Root : null;
            return glider != null;
        }

        internal void Tick(float now)
        {
            gone.Clear();
            foreach (var pair in gliders)
            {
                if (entityRegistry.Contains(pair.Key) == false)
                {
                    gone.Add(pair.Key);
                }
            }
            foreach (var id in gone)
            {
                DestroyGlider(gliders[id]);
                gliders.Remove(id);
            }

            foreach (var entity in entityRegistry.All)
            {
                var motion = entity.Get<MotionState>();
                if (motion == null || actorRegistry.TryGet(entity.Id, out var actor) == false || actor == null)
                {
                    continue;
                }
                var visual = actor.visualGameObject;
                if (visual == null || ChibiDresser.IsChibi(visual) == false)
                {
                    continue;
                }

                if (gliders.TryGetValue(entity.Id, out var g) == false || g.Visual != visual || g.Root == null)
                {
                    if (g != null) DestroyGlider(g);
                    if (model.Prefab == null)
                    {
                        gliders.Remove(entity.Id);
                        continue;   // 캐노피가 아직 안 왔다 — 다음 틱에 다시 본다
                    }
                    g = Build(visual, now);
                    gliders[entity.Id] = g;
                }

                var posture = entity.Get<Posture>();
                float pitch = actor.TryGetComponent<PostureTiltView>(out var tilt) ? tilt.CurrentPitch : 0f;
                Animate(g, SkydiveGliderRules.ShowGlider(motion.Value, posture?.Gliding ?? false) && entity.Has<SkydiveDowned>() == false, entity, pitch, now);
            }
        }

        private static void Animate(Glider g, bool show, GameFramework.World.Entity entity, float pitch, float now)
        {
            if (show != g.Shown)
            {
                g.FromScale = g.Root.localScale.x;
                g.ToggledAt = now;
                g.Shown = show;
            }
            float since = now - g.ToggledAt;
            float scale = show ? SkydiveGliderRules.OpenScale(since) : SkydiveGliderRules.CloseScale(since, g.FromScale);
            if (show == false && scale < 0.001f)
            {
                scale = 0f;   // 틱 시각의 소수 오차로 0.12초 끝에 아주 작은 값이 남는다 — 다 접힌 것으로 본다
            }
            g.Root.localScale = Vector3.one * scale;
            g.Root.gameObject.SetActive(show || scale > 0f);

            Vector3 velocity = entity.Has<GameFramework.World.Velocity>()
                ? GameFramework.World.EntityMotionExtensions.GetVelocity(entity)
                : Vector3.zero;
            float sideSpeed = g.Visual.transform.InverseTransformDirection(velocity).x;
            float dt = Mathf.Max(0f, now - g.LastNow);
            g.Bank = Mathf.MoveTowards(g.Bank, SkydiveGliderRules.BankDegrees(sideSpeed), BankDegreesPerSecond * dt);
            g.LastNow = now;
            //  오른쪽(+x)으로 가면 오른쪽 날개가 내려가게 — z축으로 음의 각. 그 위에 몸 기울기를 같은 축으로.
            g.Root.SetLocalPositionAndRotation(
                SkydivePoseTilt.TiltPoint(pitch, SkydiveGliderLook.GliderGrip),
                Quaternion.Euler(pitch, 0f, 0f) * Quaternion.Euler(0f, 0f, -g.Bank));
        }

        private Glider Build(GameObject visual, float now)
        {
            if (sharedMaterial == null)
            {
                //  Sprites/Default는 정점 색을 쓰므로 줄은 선 색으로, 손잡이는 아래 프로퍼티 블록 색으로 칠한다 — 재질 하나로 둘 다.
                sharedMaterial = new Material(Shader.Find("Sprites/Default")) { name = "GliderRig" };
            }

            var root = new GameObject(RootName).transform;
            root.SetParent(visual.transform, false);
            root.localPosition = SkydiveGliderLook.GliderGrip;
            Object.Instantiate(model.Prefab, root, false);

            var handle = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            handle.name = "Handle";
            DestroyAny(handle.GetComponent<Collider>());
            handle.transform.SetParent(root, false);
            handle.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);   // 캡슐은 세로가 기본 — 눕혀 좌우로
            float length = 2f * SkydiveGliderLook.BarHalfLength;
            handle.transform.localScale = new Vector3(HandleDiameter, length * 0.5f, HandleDiameter);
            var handleRenderer = handle.GetComponent<MeshRenderer>();
            handleRenderer.sharedMaterial = sharedMaterial;
            var block = new MaterialPropertyBlock();
            block.SetColor("_Color", HandleColor);
            handleRenderer.SetPropertyBlock(block);

            var linesGo = new GameObject("Lines");
            linesGo.transform.SetParent(root, false);
            var lines = linesGo.AddComponent<LineRenderer>();
            lines.useWorldSpace = false;
            lines.sharedMaterial = sharedMaterial;
            lines.widthMultiplier = LineWidth;
            lines.startColor = lines.endColor = LineColor;
            lines.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var points = LinePoints();
            lines.positionCount = points.Length;
            lines.SetPositions(points);

            root.localScale = Vector3.zero;
            root.gameObject.SetActive(false);
            return new Glider { Visual = visual, Root = root, ToggledAt = now, LastNow = now };
        }

        //  선 하나로 줄 8가닥: 막대 끝 → 캐노피 아래 가장자리 → 막대 끝 … 을 오가는 부채꼴.
        //  캐노피 쪽 점은 모두 |x| ≥ 0.58 — 줄이 머리카락(±0.48m) 바깥을 지난다.
        private static Vector3[] LinePoints()
        {
            float bar = SkydiveGliderLook.BarHalfLength;
            float top = SkydiveGliderLook.CanopyHeightAboveGrip;
            float edge = SkydiveGliderLook.CanopySpan * 0.5f;
            var points = new Vector3[16];
            for (int i = 0; i < 4; i++)
            {
                //  왼쪽은 바깥→안쪽, 오른쪽은 안쪽→바깥. 두 쪽 사이 이음선이 캐노피 아랫면을 따라가 눈에 덜 띈다.
                float leftX = -(edge - 0.04f * i);
                float rightX = edge - 0.04f * (3 - i);
                float leftZ = -0.24f + 0.16f * i;
                float rightZ = -0.24f + 0.16f * (3 - i);
                points[2 * i] = new Vector3(-bar, 0f, 0f);
                points[2 * i + 1] = new Vector3(leftX, top, leftZ);
                points[8 + 2 * i] = new Vector3(rightX, top, rightZ);
                points[8 + 2 * i + 1] = new Vector3(bar, 0f, 0f);
            }
            return points;
        }

        private static void DestroyGlider(Glider g)
        {
            if (g.Root != null) DestroyAny(g.Root.gameObject);
        }

        private static void DestroyAny(Object o)
        {
            if (UnityEngine.Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        public void Dispose()
        {
            foreach (var g in gliders.Values) DestroyGlider(g);
            gliders.Clear();
            if (sharedMaterial != null) DestroyAny(sharedMaterial);
            sharedMaterial = null;
        }
    }
}
