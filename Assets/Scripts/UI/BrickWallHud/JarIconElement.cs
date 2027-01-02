using LOP.TriGrab.Brick;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>점수판의 장독 그림. 남은 장독 수 옆에 둔다.</summary>
    [UxmlElement]
    public partial class JarIconElement : VisualElement
    {
        private static readonly Color Ink = BrickWallLook.Hex("#2a150f"), Body = BrickWallLook.Hex("#a85a2c"), Shade = BrickWallLook.Hex("#7c3d20");
        private static readonly Color Band = BrickWallLook.Hex("#e0a468"), Shine = new Color(1f, 0.93f, 0.82f, 0.85f);

        public JarIconElement()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Paint;
        }

        private void Paint(MeshGenerationContext context)
        {
            float w = contentRect.width, h = contentRect.height;
            if (!(w > 4f && h > 4f)) return;
            var pen = context.painter2D;
            Vector2 P(float x, float y) => new Vector2(w * x, h * y);
            void Belly(Color color, float grow)
            {
                pen.fillColor = color;
                pen.BeginPath();
                pen.MoveTo(P(0.24f - grow, 0.22f));
                pen.BezierCurveTo(P(-0.04f - grow, 0.36f), P(0.06f - grow, 0.72f), P(0.28f - grow, 0.94f + grow));
                pen.LineTo(P(0.72f + grow, 0.94f + grow));
                pen.BezierCurveTo(P(0.94f + grow, 0.72f), P(1.04f + grow, 0.36f), P(0.76f + grow, 0.22f));
                pen.ClosePath();
                pen.Fill();
            }
            void Line(Color color, float width, Vector2 a, Vector2 mid, Vector2 b)
            {
                pen.strokeColor = color;
                pen.lineWidth = width * h;
                pen.lineCap = LineCap.Round;
                pen.BeginPath();
                pen.MoveTo(a);
                pen.QuadraticCurveTo(mid, b);
                pen.Stroke();
            }
            Belly(Ink, 0.05f);
            Belly(Body, 0f);
            Line(Shade, 0.10f, P(0.84f, 0.46f), P(0.84f, 0.68f), P(0.69f, 0.86f));
            Line(Band, 0.055f, P(0.16f, 0.38f), P(0.50f, 0.48f), P(0.84f, 0.38f));
            Line(Ink, 0.24f, P(0.26f, 0.14f), P(0.50f, 0.18f), P(0.74f, 0.14f));
            Line(Body, 0.15f, P(0.26f, 0.14f), P(0.50f, 0.18f), P(0.74f, 0.14f));
            Line(Shine, 0.06f, P(0.22f, 0.50f), P(0.20f, 0.58f), P(0.25f, 0.68f));
        }
    }
}
