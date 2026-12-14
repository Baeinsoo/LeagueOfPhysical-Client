using UnityEngine;

namespace LOP.UI
{
    /// <summary>
    /// 이동 조이스틱의 표준 모양(넉백에서 브롤스타즈를 잰 값). 모드마다 스틱을 따로 두더라도 쉬는 자리·흐림·가운데 원은 여기 하나를 따른다.
    /// </summary>
    public static class MoveStickLook
    {
        /// <summary>손을 안 댈 때 스틱 바탕의 불투명도. 늘 보이되 화면을 가리지 않게.</summary>
        public const float RestingOpacity = 0.5f;

        /// <summary>가운데 원의 반지름(px) — 스틱 반지름의 35%.</summary>
        public static float CenterDotRadius(float stickRadiusPx) => 0.35f * stickRadiusPx;

        /// <summary>
        /// 손을 뗐을 때 스틱 중심이 쉬는 자리(패널 좌표, 위가 0). 브롤스타즈(아이폰 17 Pro, 12-13 잰 값):
        /// 왼쪽에서 화면 너비 14%, 위에서 화면 높이 77%.
        /// </summary>
        public static Vector2 RestCenter(Vector2 panelSize) => new Vector2(panelSize.x * 0.14f, panelSize.y * 0.77f);

        /// <summary>
        /// 가운데 원은 손잡이가 비켜나 가장자리가 드러날 때만 보인다(브롤스타즈). 손잡이가 반투명이라
        /// 숨기지 않으면 가만히 있을 때도 손잡이 너머로 어둡게 비친다.
        /// </summary>
        public static bool CenterDotVisible(float handleOffsetPx, float handleRadiusPx, float dotRadiusPx)
            => handleOffsetPx + dotRadiusPx > handleRadiusPx;
    }
}
