using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 화면의 안전 영역(아이폰 둥근 모서리·다이내믹 아일랜드·홈 막대를 피한 곳)을 패널 여백으로 바꾼다.
    /// </summary>
    public static class SafeArea
    {
        /// <summary>
        /// 이 클래스를 단 틀만 들인다. 화면 뿌리는 그대로 둔다 — 뿌리를 들이면 화면 좌표로 3D 위에 얹는 UI가 어긋나고
        /// 가장자리 띠에서 터치를 못 받는다. 모서리·가장자리에 붙는 글과 버튼만 이 틀 안에 넣는다.
        /// </summary>
        public const string ClassName = "safe-area";

        /// <summary>
        /// 시험용 가짜 안전 영역(화면 비율 0~1, 왼쪽 아래 원점). 에디터엔 노치가 없어 늘 화면 전체라, 매크로가 아이폰 여백을
        /// 흉내 내 화면을 찍을 때 쓴다. null이면 실제 <see cref="Screen.safeArea"/>.
        /// </summary>
        public static Rect? Simulated { get; set; }

        /// <summary>지금 쓸 안전 영역(화면 픽셀, 왼쪽 아래 원점).</summary>
        public static Rect CurrentPixels()
        {
            if (Simulated is Rect r)
            {
                return new Rect(r.x * Screen.width, r.y * Screen.height, r.width * Screen.width, r.height * Screen.height);
            }
            return Screen.safeArea;
        }

        /// <summary>
        /// 패널 단위 여백 (왼쪽, 위, 오른쪽, 아래). <paramref name="safePixels"/>는 <see cref="Screen.safeArea"/>처럼
        /// 화면 픽셀에 원점이 왼쪽 아래다. 화면 크기를 모르면 들이지 않는다.
        /// </summary>
        public static Vector4 Insets(Rect safePixels, Vector2Int screenPixels, Vector2 panelSize)
        {
            if (screenPixels.x <= 0 || screenPixels.y <= 0)
            {
                return Vector4.zero;
            }
            float sx = panelSize.x / screenPixels.x, sy = panelSize.y / screenPixels.y;
            return new Vector4(
                Mathf.Max(0f, safePixels.xMin) * sx,
                Mathf.Max(0f, screenPixels.y - safePixels.yMax) * sy,
                Mathf.Max(0f, screenPixels.x - safePixels.xMax) * sx,
                Mathf.Max(0f, safePixels.yMin) * sy);
        }

        /// <summary><paramref name="viewRoot"/> 안의 <see cref="ClassName"/> 틀을 모두 들인다. 들인 틀 수를 돌려준다.</summary>
        public static int ApplyTo(VisualElement viewRoot, Vector4 insets)
        {
            int count = 0;
            viewRoot.Query(className: ClassName).ForEach(e =>
            {
                Apply(e, insets);
                count++;
            });
            return count;
        }

        /// <summary>틀을 화면 전체에 깔고 여백만큼 안으로 들인다. 틀마다 USS로 전체화면을 따로 적지 않아도 된다.</summary>
        public static void Apply(VisualElement root, Vector4 insets)
        {
            root.style.position = Position.Absolute;
            root.style.left = insets.x;
            root.style.top = insets.y;
            root.style.right = insets.z;
            root.style.bottom = insets.w;
        }
    }
}
