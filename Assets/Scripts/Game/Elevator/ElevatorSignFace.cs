using UnityEngine;
using UnityEngine.UIElements;

namespace LOP
{
    /// <summary>
    /// 월드 공간 글 패널(이름표와 같은 방식이라 한글이 그대로 나온다). 칸 표시판과 떠오르는 글("삐—", "+N")이 함께 쓴다.
    /// 패널 설정이 1 m = 100 px라 480×130 px = 4.8×1.3 m(배율 1).
    /// </summary>
    public sealed class ElevatorSignFace
    {
        private const string PanelSettingsResource = "UI/WorldSpaceNameplatePanelSettings";
        private const string UxmlResource = "UI/ElevatorSign";
        public static readonly Vector2 PanelPixels = new Vector2(480f, 130f);
        public const float PanelMeters = 4.8f;

        public static readonly Color NormalColor = new Color(0.486f, 0.988f, 0.604f);
        public static readonly Color WarnColor = new Color(1f, 0.831f, 0.231f);
        public static readonly Color OverColor = new Color(1f, 0.42f, 0.42f);
        public static readonly Color SubColor = new Color(0.86f, 0.88f, 0.91f);

        private static PanelSettings panelSettings;
        private static VisualTreeAsset uxml;

        private readonly GameObject go;
        private readonly VisualElement sign;
        private readonly Label main;
        private readonly Label sub;
        private string shownMain, shownSub;
        private Color shownMainColor = new Color(-1f, 0f, 0f);
        private bool shown = true;
        private bool border;
        private bool isPop;

        private ElevatorSignFace(GameObject go, VisualElement root)
        {
            this.go = go;
            sign = root.Q<VisualElement>("sign");
            main = root.Q<Label>("main");
            sub = root.Q<Label>("sub");
        }

        public GameObject GameObject => go;

        public static Color ToneColor(ElevatorSignTone tone)
            => tone == ElevatorSignTone.Over ? OverColor : tone == ElevatorSignTone.Warn ? WarnColor : NormalColor;

        /// <summary>리소스가 없으면 null(표시판만 안 보인다 — 게임은 계속된다). 떠오르는 글이면 바탕·테두리·아래 줄이 없다.</summary>
        public static ElevatorSignFace Create(string name, Transform parent, bool pop = false)
        {
            if (panelSettings == null)
            {
                panelSettings = Resources.Load<PanelSettings>(PanelSettingsResource);
                uxml = Resources.Load<VisualTreeAsset>(UxmlResource);
            }
            if (panelSettings == null || uxml == null) return null;
            // 패널 값을 정한 뒤 OnEnable이 패널을 만들도록 꺼 둔 채 구성하고 켠다.
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var document = go.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            document.visualTreeAsset = uxml;
            document.worldSpaceSize = PanelPixels;
            go.SetActive(true);
            var root = document.rootVisualElement;
            if (root?.Q<VisualElement>("sign") == null) return null;
            var face = new ElevatorSignFace(go, root) { isPop = pop };
            if (pop)
            {
                face.sign.AddToClassList("pop");
                face.sub.style.display = DisplayStyle.None;
            }
            return face;
        }

        /// <summary>표시판. <paramref name="subText"/>가 null이면 아래 줄을 숨긴다. <paramref name="redBorder"/>는 정원 초과 테두리.</summary>
        public void ShowSign(Vector3 at, Quaternion facing, float scale, string mainText, ElevatorSignTone tone, string subText, bool redBorder)
        {
            if (go == null) return;
            SetShown(true);
            go.transform.SetPositionAndRotation(at, facing);
            go.transform.localScale = Vector3.one * scale;
            SetMain(mainText, ToneColor(tone));
            if (subText != shownSub)
            {
                shownSub = subText;
                sub.text = subText ?? "";
                sub.style.display = subText == null ? DisplayStyle.None : DisplayStyle.Flex;
            }
            if (redBorder != border)
            {
                border = redBorder;
                var c = redBorder ? OverColor : new Color(1f, 1f, 1f, 0.35f);
                sign.style.borderTopColor = c;
                sign.style.borderBottomColor = c;
                sign.style.borderLeftColor = c;
                sign.style.borderRightColor = c;
            }
        }

        /// <summary>떠오르는 글 한 줄. <paramref name="alpha"/>로 서서히 사라진다.</summary>
        public void ShowPop(Vector3 at, Quaternion facing, float scale, string text, Color color, float alpha)
        {
            if (go == null) return;
            SetShown(true);
            go.transform.SetPositionAndRotation(at, facing);
            go.transform.localScale = Vector3.one * scale;
            SetMain(text, color);
            main.style.opacity = Mathf.Clamp01(alpha);
        }

        private void SetMain(string text, Color color)
        {
            if (text != shownMain)
            {
                shownMain = text;
                main.text = text;
            }
            if (color != shownMainColor)
            {
                shownMainColor = color;
                main.style.color = color;
            }
        }

        // GameObject를 껐다 켜면 UIDocument가 트리를 새로 지어 잡아 둔 요소가 끊긴다 — 켠 채 숨긴다.
        public void Hide() => SetShown(false);

        private void SetShown(bool on)
        {
            if (shown == on || sign == null) return;
            shown = on;
            sign.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public void Destroy()
        {
            if (go == null) return;
            if (UnityEngine.Application.isPlaying) Object.Destroy(go);
            else Object.DestroyImmediate(go);
        }
    }
}
