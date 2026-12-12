using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 둥근 게이지 위젯. 뒤 고리 위에 12시부터 시계 방향으로 채움을 그린다.
    /// 어떤 화면의 값인지는 모른다 — 채움과 경고색만 받는다.
    /// </summary>
    public sealed class StaminaRingElement : VisualElement
    {
        private static readonly Color Track = new Color(0f, 0f, 0f, 0.4f);
        //  젤다 스태미나 휠의 초록.
        private static readonly Color Normal = new Color(52f / 255f, 230f / 255f, 92f / 255f);
        private static readonly Color Alert = new Color(1f, 70f / 255f, 70f / 255f);

        private float fill = 1f;
        private bool warning;

        public StaminaRingElement()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        public float Fill
        {
            get => fill;
            set
            {
                float v = Mathf.Clamp01(value);
                if (Mathf.Approximately(v, fill)) { return; }
                fill = v;
                MarkDirtyRepaint();
            }
        }

        public bool Warning
        {
            get => warning;
            set
            {
                if (warning == value) { return; }
                warning = value;
                MarkDirtyRepaint();
            }
        }

        /// <summary>뒤 고리 색. 다 떨어져 채울 호가 없을 때는 경고 깜박임을 뒤 고리가 대신 보여 준다.</summary>
        public static Color TrackColorFor(float fill, bool warning)
            => warning && fill <= 0f ? Alert : Track;

        private void Draw(MeshGenerationContext mgc)
        {
            var r = contentRect;
            if (r.width <= 0f || r.height <= 0f) { return; }

            //  젤다 휠처럼 굵게 — 가운데 구멍이 작다.
            float thickness = Mathf.Max(3f, r.width * 0.3f);
            var center = new Vector2(r.width * 0.5f, r.height * 0.5f);
            float radius = Mathf.Min(r.width, r.height) * 0.5f - thickness * 0.5f;
            var p = mgc.painter2D;
            p.lineWidth = thickness;
            p.lineCap = LineCap.Butt;

            p.strokeColor = TrackColorFor(fill, warning);
            p.BeginPath();
            p.Arc(center, radius, 0f, 360f);
            p.Stroke();

            if (fill <= 0f) { return; }
            p.strokeColor = warning ? Alert : Normal;
            p.BeginPath();
            // 12시(−90도)에서 시작해 시계 방향. 화면 y가 아래로 커서 각도가 늘면 시계 방향이다.
            p.Arc(center, radius, -90f, -90f + 360f * fill, ArcDirection.Clockwise);
            p.Stroke();
        }
    }
}
