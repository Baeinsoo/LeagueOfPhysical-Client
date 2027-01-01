using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 부딪힌 순간 새 왼쪽 위에 뜨는 "퍽!" 같은 한마디. 내 새는 크게 + 둘레에 빛줄기, 남의 새는 작게 글자만.
    /// <see cref="FlappyFlapComboFx"/>와 같은 화면 공간 판을 하나 더 만든다. 판정과 무관하다.
    /// </summary>
    public sealed class FlappyCrashWordFx : IStartable, IDisposable
    {
        private readonly IFlappyBirdLooks looks;
        private readonly FlappyCrashReactions reactions;
        private readonly FlappyConfig config;
        private GameObject go;

        public FlappyCrashWordFx(IFlappyBirdLooks looks, FlappyCrashReactions reactions, FlappyConfig config)
        {
            this.looks = looks;
            this.reactions = reactions;
            this.config = config;
        }

        public void Start()
        {
            var panelSettings = Resources.Load<PanelSettings>("UI/FlapComboPanelSettings");
            var uxml = Resources.Load<VisualTreeAsset>("UI/FlapCombo");
            if (panelSettings == null || uxml == null)
            {
                Debug.LogError("[FlappyCrashWordFx] 리소스 로드 실패: UI/FlapComboPanelSettings / UI/FlapCombo");
                return;
            }
            //  꺼 둔 채 값을 채우고 켠다 — 켜질 때 판을 만든다.
            go = new GameObject("FlappyCrashWordView");
            go.SetActive(false);
            var document = go.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            document.visualTreeAsset = uxml;
            var view = go.AddComponent<FlappyCrashWordView>();
            go.SetActive(true);
            document.rootVisualElement.pickingMode = PickingMode.Ignore;
            view.Bind(document.rootVisualElement.Q("combo-root"), looks, reactions, config.BodyRadius);
        }

        public void Dispose()
        {
            if (go != null)
            {
                if (UnityEngine.Application.isPlaying) { UnityEngine.Object.Destroy(go); }
                else { UnityEngine.Object.DestroyImmediate(go); }
            }
            go = null;
        }
    }

    /// <summary>실행순서 3100 — 보간기·카메라(3000)가 그 장의 자리를 정한 뒤 새 위치를 읽는다.</summary>
    [DefaultExecutionOrder(3100)]
    public sealed class FlappyCrashWordView : MonoBehaviour
    {
        internal const float Life = 0.55f;
        private const float FadeSeconds = 0.15f;
        private const float FontMeters = 0.62f, OthersScale = 0.6f;
        private const int Rays = 8;
        private static readonly Vector2 WordOffset = new Vector2(-0.95f, 1.25f);   // 새 중심에서(m)
        private static readonly Color WordColor = new Color32(0xff, 0xe1, 0x4d, 0xff);
        private static readonly Color OutlineColor = new Color32(0x4a, 0x12, 0x30, 0xff);
        private static readonly Color RayColor = new Color32(0xff, 0xf3, 0xc4, 0xff);

        private readonly List<FlappyBirdLook> buffer = new List<FlappyBirdLook>();
        private readonly List<Label> labels = new List<Label>();
        private VisualElement root, rays;
        private IFlappyBirdLooks looks;
        private FlappyCrashReactions reactions;
        private float bodyRadius;
        private Camera view;
        private Vector2 rayCenter;
        private float rayUnit, rayAge = -1f;

        public void Bind(VisualElement root, IFlappyBirdLooks looks, FlappyCrashReactions reactions, float bodyRadius)
        {
            this.root = root;
            this.looks = looks;
            this.reactions = reactions;
            this.bodyRadius = bodyRadius;
            rays = new VisualElement { pickingMode = PickingMode.Ignore };
            rays.AddToClassList("combo-layer");
            rays.generateVisualContent += DrawRays;
            root.Add(rays);
        }

        internal static string WordOf(FlappyCrashKind kind)
        {
            switch (kind)
            {
                case FlappyCrashKind.Drill: return "드르륵!";
                case FlappyCrashKind.Rock: return "쿵!";
                case FlappyCrashKind.Cart: return "빵!";
                case FlappyCrashKind.Lift: return "출렁!";
                default: return "퍽!";
            }
        }

        private void LateUpdate()
        {
            if (root == null || root.panel == null)
            {
                return;
            }
            if (view == null)
            {
                view = Camera.main;
            }
            int used = 0;
            bool hadRays = rayAge >= 0f;
            rayAge = -1f;
            if (view != null)
            {
                looks.Fill(buffer);
                foreach (var bird in buffer)
                {
                    if (reactions.TryGet(bird.Id, out var kind, out float elapsed) && elapsed < Life)
                    {
                        Show(LabelAt(used++), bird, kind, elapsed);
                    }
                }
            }
            for (int i = used; i < labels.Count; i++)
            {
                labels[i].style.display = DisplayStyle.None;
            }
            if (hadRays || rayAge >= 0f)
            {
                rays.MarkDirtyRepaint();
            }
        }

        private void Show(Label label, in FlappyBirdLook bird, FlappyCrashKind kind, float elapsed)
        {
            Vector3 center = bird.Visual.position + Vector3.up * bodyRadius;
            Vector2 at = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, center, view);
            float meter = Vector2.Distance(at, RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, center + view.transform.up, view));
            float font = FontMeters * meter * (bird.Mine ? 1f : OthersScale);
            float fade = Mathf.Clamp01((Life - elapsed) / FadeSeconds);
            float pop = 1f + 0.5f * Mathf.Exp(-elapsed * 16f);

            label.style.display = DisplayStyle.Flex;
            label.text = WordOf(kind);
            label.style.fontSize = font;
            label.style.unityTextOutlineWidth = font * 0.13f;
            //  화면 밖으로 잘리지 않게 왼쪽·위 여백을 지킨다.
            label.style.left = Mathf.Max(at.x + WordOffset.x * meter, font * 1.8f);
            label.style.top = Mathf.Max(at.y - WordOffset.y * meter, font * 1.1f);
            label.style.scale = new Scale(new Vector2(pop, pop));
            label.style.opacity = fade;
            if (bird.Mine)
            {
                rayCenter = at;
                rayUnit = meter;
                rayAge = elapsed;
            }
        }

        private Label LabelAt(int index)
        {
            while (labels.Count <= index)
            {
                var label = new Label { pickingMode = PickingMode.Ignore };
                label.AddToClassList("combo-text");
                label.style.translate = new Translate(Length.Percent(-50f), Length.Percent(-50f));
                label.style.transformOrigin = new TransformOrigin(Length.Percent(50f), Length.Percent(50f));
                label.style.rotate = new Rotate(-8f);
                label.style.color = WordColor;
                label.style.unityTextOutlineColor = OutlineColor;
                root.Add(label);
                labels.Add(label);
            }
            return labels[index];
        }

        private void DrawRays(MeshGenerationContext context)
        {
            if (rayAge < 0f)
            {
                return;
            }
            float k = rayAge / Life;
            var painter = context.painter2D;
            var color = RayColor;
            color.a = Mathf.Clamp01((Life - rayAge) / FadeSeconds);
            painter.strokeColor = color;
            painter.lineWidth = 0.07f * rayUnit * (1f - k);
            float from = (0.7f + 1.1f * k) * rayUnit, to = from + 0.35f * rayUnit;
            for (int i = 0; i < Rays; i++)
            {
                float angle = i * Mathf.PI * 2f / Rays + 0.3f;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                painter.BeginPath();
                painter.MoveTo(rayCenter + direction * from);
                painter.LineTo(rayCenter + direction * to);
                painter.Stroke();
            }
        }
    }
}
