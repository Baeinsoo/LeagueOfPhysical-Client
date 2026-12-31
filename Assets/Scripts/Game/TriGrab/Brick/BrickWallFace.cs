using UnityEngine;
using UnityEngine.UIElements;

namespace LOP
{
    /// <summary>
    /// 장독에 적는 글자(월드 공간 UI 패널 — 카드 이름표와 같은 방식이라 한글이 그대로 나온다).
    /// 손바닥 수련도 같이 쓴다. 그림을 주면 글자 왼쪽에 붙는다.
    /// </summary>
    public sealed class BrickWallFace
    {
        private const string PanelSettingsResource = "UI/WorldSpaceNameplatePanelSettings";
        private const string UxmlResource = "UI/BrickWallFace";
        /// <summary>패널 크기(px). 1 m = 100 px라 1.2 x 0.45 m.</summary>
        public static readonly Vector2 PanelPixels = new Vector2(120f, 45f);

        private static PanelSettings panelSettings;
        private static VisualTreeAsset uxml;

        private readonly GameObject go;
        private readonly VisualElement face;
        private readonly VisualElement pic;
        private readonly Label word;
        private bool shown = true;

        private BrickWallFace(GameObject go, VisualElement root)
        {
            this.go = go;
            face = root.Q<VisualElement>("face");
            pic = root.Q<VisualElement>("pic");
            word = root.Q<Label>("word");
        }

        public Transform Transform => go.transform;

        /// <summary>리소스가 없으면 null(글자만 안 보인다 — 게임은 계속된다).</summary>
        public static BrickWallFace Create(string name, Transform parent)
        {
            if (panelSettings == null)
            {
                panelSettings = Resources.Load<PanelSettings>(PanelSettingsResource);
                uxml = Resources.Load<VisualTreeAsset>(UxmlResource);
            }
            if (panelSettings == null || uxml == null) return null;
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var document = go.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            document.visualTreeAsset = uxml;
            document.worldSpaceSize = PanelPixels;
            go.SetActive(true);
            var root = document.rootVisualElement;
            if (root?.Q<VisualElement>("face") == null)
            {
                if (UnityEngine.Application.isPlaying) Object.Destroy(go);
                else Object.DestroyImmediate(go);
                return null;
            }
            return new BrickWallFace(go, root);
        }

        /// <summary><paramref name="picture"/>가 null이면 글자만.</summary>
        public void Show(string text, Color textColor, Color background, Color border, Texture2D picture, bool junk)
        {
            SetShown(true);
            word.text = text;
            word.style.color = textColor;
            face.style.backgroundColor = background;
            face.style.borderTopColor = border;
            face.style.borderBottomColor = border;
            face.style.borderLeftColor = border;
            face.style.borderRightColor = border;
            face.EnableInClassList("junk", junk);
            pic.style.backgroundImage = picture != null ? new StyleBackground(picture) : new StyleBackground(StyleKeyword.None);
        }

        //  GameObject를 껐다 켜면 UIDocument가 트리를 새로 지어 잡아 둔 요소가 끊긴다 — 켠 채 숨긴다.
        public void Hide() => SetShown(false);

        private void SetShown(bool on)
        {
            if (shown == on || face == null) return;
            shown = on;
            face.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>글자 그림을 미리 만든다(처음 쓰는 글자는 그 순간 만드느라 끊긴다). 글꼴이 아직 안 정해졌으면 false.</summary>
        public bool Prepare(string letters)
        {
            var font = word.resolvedStyle.unityFontDefinition.fontAsset;
            if (font == null) return false;
            font.TryAddCharacters(letters);
            return true;
        }

        public void Destroy()
        {
            if (go == null) return;
            if (UnityEngine.Application.isPlaying) Object.Destroy(go);
            else Object.DestroyImmediate(go);
        }
    }
}
