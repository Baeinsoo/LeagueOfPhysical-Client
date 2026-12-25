using System;
using UnityEngine;
using UnityEngine.UIElements;
using VContainer.Unity;

namespace LOP
{
    public enum KnockbackPopStyle
    {
        /// <summary>맞음 글자(시안 .pp 30px).</summary>
        Hit,
        /// <summary>작은 글자(시안 .pp.s 16px).</summary>
        Small,
        /// <summary>위험 칸 글자, 테마색(시안 .pp.hot 18px).</summary>
        Hot,
        /// <summary>화면 가운데 큰 글자(시안 #big 96px, 0.5초 튀어나옴).</summary>
        Big,
    }

    /// <summary>
    /// 몸 위에 잠깐 튀어 오르는 글자(퍽!·앗뜨!)와 화면 가운데 큰 글자. 16칸을 돌려 쓰고 넘치면 가장 오래된 칸을 다시 쓴다.
    /// 몸·카메라가 다 움직인 뒤에 놓는다(<see cref="KnockbackDamageLabel"/>과 같은 이유 — 늦으면 떨린다).
    /// </summary>
    public sealed class KnockbackPopWords : IStartable, IDisposable
    {
        public const int Capacity = 16;
        private const string PanelSettingsResource = "UI/WorldSpaceNameplatePanelSettings";
        private const string UxmlResource = "UI/BrickWallPop";
        /// <summary>uss 50px 글자가 배율 1에서 0.5 m.</summary>
        private const float BaseFontMeters = 0.5f;
        /// <summary>시안 화면 높이(585 px)를 우리 기준 높이(1080 px)로.</summary>
        private const float ProtoToScreen = 1080f / 585f;
        /// <summary>화면 글자를 놓는 카메라 앞 거리(m).</summary>
        private const float ScreenDepth = 6f;
        /// <summary>화면 위에서 23%. 시안의 27%는 바로 아래 중계 자막을 덮었다.</summary>
        internal static readonly Vector2 BigViewport = new Vector2(0.5f, 0.77f);

        internal sealed class Slot
        {
            public bool Active;
            public string Text;
            public KnockbackPopStyle Style;
            public Vector3 World;
            public bool OnScreen;
            public float Born, Duration;
            public GameObject Go;
            public VisualElement Box;
            public Label Label;
        }

        private readonly KnockbackTheme theme;
        private readonly Slot[] slots = new Slot[Capacity];
        private int next;
        private static PanelSettings panelSettings;
        private static VisualTreeAsset uxml;
        private KnockbackLateUpdateDriver driver;
        private Camera cam;
        private GameObject root;
        internal Func<float> now = () => Time.unscaledTime;

        public KnockbackPopWords(KnockbackTheme theme)
        {
            this.theme = theme;
            for (int i = 0; i < Capacity; i++) slots[i] = new Slot();
        }

        internal Slot SlotAt(int i) => slots[i];

        public void Start() => driver = KnockbackLateUpdateDriver.Create("KnockbackPopWordsDriver", Place);

        public void Show(Vector3 world, string text, KnockbackPopStyle style, float seconds = 0.8f)
            => Take(text, style, seconds).World = world;

        public void ShowScreen(string text, float seconds) => Take(text, KnockbackPopStyle.Big, seconds).OnScreen = true;

        private Slot Take(string text, KnockbackPopStyle style, float seconds)
        {
            var s = slots[next];
            next = (next + 1) % Capacity;
            s.Active = true;
            s.Text = text;
            s.Style = style;
            s.OnScreen = false;
            s.Born = now();
            s.Duration = seconds;
            if (s.Label != null) s.Label.text = text;
            return s;
        }

        /// <summary>시안 글자 크기(px) → 우리 화면 px.</summary>
        public static float FontPx(KnockbackPopStyle style)
            => ProtoToScreen * (style == KnockbackPopStyle.Small ? 16f : style == KnockbackPopStyle.Hot ? 18f : style == KnockbackPopStyle.Big ? 96f : 30f);

        public static Color ColorOf(KnockbackPopStyle style, KnockbackThemeKind kind)
        {
            bool arcade = kind == KnockbackThemeKind.Arcade;
            if (style == KnockbackPopStyle.Hot) return arcade ? KnockbackTheme.Hex(0x6FF3FF) : KnockbackTheme.Hex(0xFFB347);
            return arcade ? Color.white : KnockbackTheme.Hex(0xFFF3D6);
        }

        public static Color OutlineOf(KnockbackThemeKind kind)
            => kind == KnockbackThemeKind.Arcade ? KnockbackTheme.Hex(0x2A1250) : KnockbackTheme.Hex(0x2B1606);

        /// <summary>
        /// 나이 비율 k(0~1)의 (배율, 위로 뜬 정도 0~1, 불투명도). 시안 ppin: 0.4배 → 18%에 1.2배 → 1배, 위로 떠오르며 사라짐.
        /// 큰 글자(bigin)는 0.5초 튀어나와 그대로 있다 끝에 흐려진다.
        /// </summary>
        public static (float scale, float rise, float alpha) Curve(KnockbackPopStyle style, float k)
        {
            k = Mathf.Clamp01(k);
            if (style == KnockbackPopStyle.Big)
            {
                float scale = k < 0.12f ? Mathf.Lerp(0.3f, 1.15f, k / 0.12f) : k < 0.2f ? Mathf.Lerp(1.15f, 1f, (k - 0.12f) / 0.08f) : 1f;
                return (scale, 0f, k > 0.85f ? 1f - (k - 0.85f) / 0.15f : 1f);
            }
            float s = k < 0.18f ? Mathf.Lerp(0.4f, 1.2f, k / 0.18f) : Mathf.Lerp(1.2f, 1f, (k - 0.18f) / 0.82f);
            return (s, k, 1f - k);
        }

        private void Place()
        {
            if (cam == null) cam = Camera.main;
            if (cam == null) return;
            float t = now();
            foreach (var s in slots)
            {
                if (!s.Active) continue;
                float k = (t - s.Born) / s.Duration;
                if (k >= 1f)
                {
                    s.Active = false;
                    if (s.Box != null) s.Box.style.display = DisplayStyle.None;
                    continue;
                }
                if (s.Box == null && !Build(s)) return;
                var (scale, rise, alpha) = Curve(s.Style, k);
                Vector3 at;
                float depth;
                if (s.OnScreen)
                {
                    depth = ScreenDepth;
                    at = cam.ViewportToWorldPoint(new Vector3(BigViewport.x, BigViewport.y, depth));
                }
                else
                {
                    var vp = cam.WorldToViewportPoint(s.World);
                    if (vp.z <= 0f)
                    {
                        s.Box.style.display = DisplayStyle.None;
                        continue;
                    }
                    depth = vp.z;
                    //  시안: 글자 높이만큼 위로 1.4배 떠오른다(translate −50% → −140%).
                    float risePx = FontPx(s.Style) * 0.9f * rise;
                    at = cam.ViewportToWorldPoint(new Vector3(vp.x, vp.y + risePx / 1080f, depth));
                }
                float metersPerPx = 2f * depth * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / 1080f;
                s.Go.transform.SetPositionAndRotation(at, cam.transform.rotation);
                s.Go.transform.localScale = Vector3.one * (FontPx(s.Style) * metersPerPx / BaseFontMeters * scale);
                s.Label.style.color = ColorOf(s.Style, theme.Kind);
                s.Box.style.display = DisplayStyle.Flex;
                s.Box.style.opacity = Mathf.Clamp01(alpha);
            }
        }

        private bool Build(Slot s)
        {
            if (panelSettings == null)
            {
                panelSettings = Resources.Load<PanelSettings>(PanelSettingsResource);
                uxml = Resources.Load<VisualTreeAsset>(UxmlResource);
            }
            if (panelSettings == null || uxml == null) return false;
            if (root == null) root = new GameObject("KnockbackPopWords");
            //  패널 값을 정한 뒤 OnEnable이 패널을 만들도록 꺼 둔 채 구성하고 켠다.
            var go = new GameObject("PopWord");
            go.SetActive(false);
            go.transform.SetParent(root.transform, false);
            var document = go.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            document.visualTreeAsset = uxml;
            document.worldSpaceSize = new Vector2(600f, 160f);
            go.SetActive(true);
            var box = document.rootVisualElement?.Q<VisualElement>("pop");
            var label = box?.Q<Label>("pop-text");
            if (box == null || label == null)
            {
                UnityEngine.Object.Destroy(go);
                return false;
            }
            box.style.width = 600f;
            box.style.height = 160f;
            label.style.unityTextOutlineColor = OutlineOf(theme.Kind);
            label.text = s.Text;
            s.Go = go;
            s.Box = box;
            s.Label = label;
            return true;
        }

        public void Dispose()
        {
            if (driver != null) UnityEngine.Object.Destroy(driver.gameObject);
            if (root != null) UnityEngine.Object.Destroy(root);
        }
    }
}
