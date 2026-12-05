using UnityEngine;
using UnityEngine.UIElements;

namespace LOP
{
    /// <summary>카드 그림 일곱(0~3 동물, 4~6 잡동사니)의 파일 이름과 불러오기. 그림 번호 순서가 파일 순서다.</summary>
    public static class TriGrabCritters
    {
        public static readonly string[] Files = { "Cat", "Dog", "Pig", "Frog", "Banana", "Sock", "Toilet" };

        /// <summary>번호가 범위 밖이면 null.</summary>
        public static string ResourcePath(int pic)
            => pic >= 0 && pic < Files.Length ? "TriGrab/Critters/" + Files[pic] : null;

        public static Texture2D LoadTexture(int pic)
        {
            var path = ResourcePath(pic);
            return path == null ? null : Resources.Load<Texture2D>(path);
        }

        public static GameObject LoadModel(int pic)
        {
            var path = ResourcePath(pic);
            return path == null ? null : Resources.Load<GameObject>(path);
        }
    }

    /// <summary>
    /// 동전 카드 한 장의 면(월드 공간 UI 패널 — 이름표와 같은 방식이라 한글이 그대로 나온다).
    /// 지름 1.2 m 동그라미 안에 위쪽엔 그림, 아래엔 글자(색 이름 또는 동물 이름)를 글씨 색으로, 바탕은 진한 색. 결과 페이즈엔 정답 카드 테두리를 초록으로.
    /// </summary>
    public sealed class TriGrabCardFace
    {
        private const string PanelSettingsResource = "UI/WorldSpaceNameplatePanelSettings";
        private const string UxmlResource = "UI/TriGrabCard";
        /// <summary>그림 없는 이름표 모양(옆으로 긴 알약) — TriGrabCard.uss.</summary>
        public const string TagClass = "tag";
        /// <summary>이름표 테두리 굵기(px). USS의 .card.tag와 같다.</summary>
        public const float TagBorder = 3f;
        /// <summary>패널 크기(px). 패널 설정이 1 m = 100 px라 지름 1.2 m.</summary>
        public static readonly Vector2 PanelPixels = new Vector2(120f, 120f);
        /// <summary>배율 1일 때 지름(m).</summary>
        public const float PanelMeters = 1.2f;

        private static PanelSettings panelSettings;
        private static VisualTreeAsset uxml;

        private readonly GameObject go;
        private readonly VisualElement card;
        private readonly Label word;
        private readonly VisualElement pic;
        private readonly VisualElement flash;
        private readonly VisualElement tail;
        private int shownWord = -1, shownInk = -1, shownFill = -1, shownPic = -1, shownWordType = -1;
        private bool shown = true;
        private bool showPicShown = true;

        private TriGrabCardFace(GameObject go, VisualElement root)
        {
            this.go = go;
            card = root.Q<VisualElement>("card");
            word = root.Q<Label>("word");
            pic = root.Q<VisualElement>("pic");
            flash = root.Q<VisualElement>("flash");
            tail = root.Q<VisualElement>("tail");
        }

        public GameObject GameObject => go;

        /// <summary>얼굴 글자. 색 이름 글자면 색 이름, 동물 이름 글자면 동물 이름(그림 이름과 같은 말).</summary>
        public static string WordText(LOP.TriGrab.TriGrabWordType type, int word)
        {
            if (type != LOP.TriGrab.TriGrabWordType.Animal) return TriGrabPalette.ColorName(word);
            var names = LOP.TriGrab.TriGrabCards.PicNames;
            return names[((word % LOP.TriGrab.TriGrabCards.Animals) + LOP.TriGrab.TriGrabCards.Animals) % LOP.TriGrab.TriGrabCards.Animals];
        }

        /// <summary>리소스가 없으면 null(카드 면만 안 보인다 — 게임은 계속된다).</summary>
        public static TriGrabCardFace Create(string name, Transform parent)
        {
            if (panelSettings == null)
            {
                panelSettings = Resources.Load<PanelSettings>(PanelSettingsResource);
                uxml = Resources.Load<VisualTreeAsset>(UxmlResource);
            }
            if (panelSettings == null || uxml == null) return null;
            //  패널 값을 정한 뒤 OnEnable이 패널을 만들도록 꺼 둔 채 구성하고 켠다.
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var document = go.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            document.visualTreeAsset = uxml;
            document.worldSpaceSize = PanelPixels;
            go.SetActive(true);
            var root = document.rootVisualElement;
            return root?.Q<VisualElement>("card") == null ? null : new TriGrabCardFace(go, root);
        }

        /// <summary>
        /// 면을 그 자리에 그린다. <paramref name="okGlow"/>면 초록 테두리(결과 페이즈의 정답), <paramref name="dim"/>이면 흐리게
        /// (결과 페이즈의 틀린 카드), <paramref name="pop01"/>은 새 카드 번쩍임(1 → 0).
        /// <paramref name="showPic"/>을 끄면 그림 없이 글자만 — 3D 동물 위 이름표는 동물 모형이 그림을 대신한다.
        /// </summary>
        public void Show(LOP.TriGrab.TriGrabCard c, Vector3 at, Quaternion facing, float diameter, bool okGlow, bool dim, float pop01,
                         bool showPic = true)
        {
            if (go == null) return;
            SetShown(true);
            if (pic != null && showPicShown != showPic)
            {
                showPicShown = showPic;
                pic.style.display = showPic ? DisplayStyle.Flex : DisplayStyle.None;
                card.EnableInClassList(TagClass, !showPic);
            }
            go.transform.SetPositionAndRotation(at, facing);
            go.transform.localScale = Vector3.one * (diameter / PanelMeters);

            if (c.Word != shownWord || c.Ink != shownInk || (int)c.WordType != shownWordType)
            {
                shownWord = c.Word;
                shownInk = c.Ink;
                shownWordType = (int)c.WordType;
                word.text = WordText(c.WordType, c.Word);
                word.style.color = TriGrabPalette.Ink(c.Ink);
            }
            if (c.Pic != shownPic && pic != null)
            {
                shownPic = c.Pic;
                var tex = TriGrabCritters.LoadTexture(c.Pic);
                pic.style.backgroundImage = tex != null ? new StyleBackground(tex) : new StyleBackground(StyleKeyword.None);
            }
            if (c.Fill != shownFill)
            {
                shownFill = c.Fill;
                card.style.backgroundColor = TriGrabPalette.Fill(c.Fill);
                if (tail != null) tail.style.backgroundColor = TriGrabPalette.Fill(c.Fill);
            }

            //  이름표는 판 위에서 또렷이 떠 보이게 불투명한 흰 테두리.
            var border = okGlow ? TriGrabPalette.Correct : new Color(1f, 1f, 1f, showPicShown ? 0.5f : 1f);
            //  이름표는 테두리를 얇게 — 안쪽 폭을 글씨에 준다.
            float width = showPicShown ? (okGlow ? 12f : 5f) : (okGlow ? 5f : TagBorder);
            if (tail != null)
            {
                tail.style.borderRightColor = border;
                tail.style.borderBottomColor = border;
            }
            card.style.borderTopColor = border;
            card.style.borderBottomColor = border;
            card.style.borderLeftColor = border;
            card.style.borderRightColor = border;
            card.style.borderTopWidth = width;
            card.style.borderBottomWidth = width;
            card.style.borderLeftWidth = width;
            card.style.borderRightWidth = width;
            card.style.opacity = dim ? 0.25f : 1f;

            flash.style.opacity = Mathf.Clamp01(pop01) * 0.7f;
        }

        //  GameObject를 껐다 켜면 UIDocument가 트리를 새로 지어 잡아 둔 요소가 끊긴다 — 켠 채 숨긴다.
        public void Hide() => SetShown(false);

        private void SetShown(bool on)
        {
            if (shown == on || card == null) return;
            shown = on;
            card.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public void Destroy()
        {
            if (go == null) return;
            if (UnityEngine.Application.isPlaying) Object.Destroy(go);
            else Object.DestroyImmediate(go);
        }
    }
}
