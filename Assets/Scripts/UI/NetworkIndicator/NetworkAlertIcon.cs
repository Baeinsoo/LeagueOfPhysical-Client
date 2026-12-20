using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 연결 경고 그림 — 와이파이 부채꼴 셋 위에 느낌표. 진한 테두리를 두른 만화풍(브롤스타즈의 빨간 와이파이와 같은 문법).
    /// 그림 파일 없이 자기 크기에 맞춰 선으로 그린다. 값은 정사각형 한 변에 대한 비율.
    /// </summary>
    public class NetworkAlertIcon : VisualElement
    {
        private static readonly Color Fill = new Color32(255, 80, 90, 255);
        private static readonly Color Outline = new Color32(45, 28, 64, 255);
        private static readonly Color Shine = new Color(1f, 1f, 1f, 0.55f);

        private static readonly float[] ArcRadii = { 0.64f, 0.43f, 0.22f };
        private const float ArcWidth = 0.08f;
        private const float OutlineWidth = 0.024f;
        private const float ArcFrom = 228f;
        private const float ArcTo = 312f;
        private const float CenterY = 0.86f;
        private const float StemWidth = 0.15f;
        private const float StemTop = 0.07f;
        private const float StemBottom = 0.60f;
        private const float DotY = 0.80f;
        private const float DotRadius = 0.085f;

        public NetworkAlertIcon()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext ctx)
        {
            float s = Mathf.Min(contentRect.width, contentRect.height);
            if (s <= 0)
            {
                return;
            }
            var p = ctx.painter2D;
            var origin = new Vector2((contentRect.width - s) / 2, (contentRect.height - s) / 2);
            Vector2 at(float x, float y) => origin + new Vector2(x * s, y * s);
            float o = OutlineWidth * s;

            //  테두리를 먼저 깔고 칠을 얹는다. 느낌표는 부채꼴 위에 오므로 테두리를 한 번 더 둘러 부채꼴과 떼어 놓는다.
            DrawArcs(p, at(0.5f, CenterY), s, Outline, ArcWidth * s + 2 * o, o);
            DrawBang(p, at, s, Outline, o);
            DrawArcs(p, at(0.5f, CenterY), s, Fill, ArcWidth * s, 0);
            DrawBang(p, at, s, Outline, o);
            DrawBang(p, at, s, Fill, 0);

            p.lineCap = LineCap.Round;
            p.strokeColor = Shine;
            p.lineWidth = 0.03f * s;
            p.BeginPath();
            p.MoveTo(at(0.485f, StemTop + 0.06f));
            p.LineTo(at(0.485f, StemTop + 0.20f));
            p.Stroke();
        }

        //  테두리는 양 끝도 감싸도록 각도를 테두리 두께만큼 더 늘린다.
        private static void DrawArcs(Painter2D p, Vector2 center, float s, Color color, float width, float endPad)
        {
            p.lineCap = LineCap.Butt;
            p.strokeColor = color;
            p.lineWidth = width;
            foreach (float r in ArcRadii)
            {
                float pad = endPad / (r * s) * Mathf.Rad2Deg;
                p.BeginPath();
                p.Arc(center, r * s, Angle.Degrees(ArcFrom - pad), Angle.Degrees(ArcTo + pad));
                p.Stroke();
            }
        }

        private static void DrawBang(Painter2D p, System.Func<float, float, Vector2> at, float s, Color color, float extra)
        {
            p.lineCap = LineCap.Round;
            p.strokeColor = color;
            p.lineWidth = StemWidth * s + 2 * extra;
            p.BeginPath();
            p.MoveTo(at(0.5f, StemTop + StemWidth / 2));
            p.LineTo(at(0.5f, StemBottom - StemWidth / 2));
            p.Stroke();

            p.fillColor = color;
            p.BeginPath();
            p.Arc(at(0.5f, DotY), DotRadius * s + extra, Angle.Degrees(0), Angle.Degrees(360));
            p.Fill();
        }
    }
}
