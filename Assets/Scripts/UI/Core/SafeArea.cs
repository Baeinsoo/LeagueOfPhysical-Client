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

        /// <summary>전체화면으로 깐 화면 뿌리를 여백만큼 안으로 들인다.</summary>
        public static void Apply(VisualElement root, Vector4 insets)
        {
            root.style.left = insets.x;
            root.style.top = insets.y;
            root.style.right = insets.z;
            root.style.bottom = insets.w;
        }
    }
}
