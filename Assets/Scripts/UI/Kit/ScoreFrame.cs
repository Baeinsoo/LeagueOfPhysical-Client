using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 중계 점수판 틀: 비스듬한 남색 판에 왼쪽 위와 오른쪽 아래를 금색으로 두른다. 종목마다 점수판 뒤에 깔아 쓴다.
    /// 색은 USS(--frame-face, --frame-rim, --frame-accent)로 바꾼다.
    /// </summary>
    [UxmlElement]
    public partial class ScoreFrame : VisualElement
    {
        private static readonly CustomStyleProperty<Color> FaceStyle = new("--frame-face"), RimStyle = new("--frame-rim"), AccentStyle = new("--frame-accent");
        private static readonly Color Ink = new Color32(13, 15, 46, 255);
        private const float Slant = 0.14f, MaxSlant = 18f, Corner = 9f, InkWidth = 3f, RimWidth = 2f, Drop = 3f, AccentWidth = 6f;

        private Color face = new Color32(31, 37, 110, 255), rim = new Color32(94, 107, 200, 255), accent = new Color32(255, 197, 49, 255);

        public ScoreFrame()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("score-frame");
            generateVisualContent += Paint;
            RegisterCallback<CustomStyleResolvedEvent>(e =>
            {
                if (e.customStyle.TryGetValue(FaceStyle, out var f)) face = f;
                if (e.customStyle.TryGetValue(RimStyle, out var r)) rim = r;
                if (e.customStyle.TryGetValue(AccentStyle, out var a)) accent = a;
                MarkDirtyRepaint();
            });
        }

        /// <summary>판이 위에서 오른쪽으로 밀린 폭. 높은 판도 많이 눕지 않는다.</summary>
        public static float LeanOf(float height) => Mathf.Min(height * Slant, MaxSlant);

        private void Paint(MeshGenerationContext context)
        {
            float w = contentRect.width, h = contentRect.height;
            if (!(w > 30f && h > 16f)) return;
            var pen = context.painter2D;
            Plate(pen, w, h, 0f, Drop, Ink);
            Plate(pen, w, h, 0f, 0f, Ink);
            Plate(pen, w, h, InkWidth, 0f, rim);
            Plate(pen, w, h, InkWidth + RimWidth, 0f, face);
            //  위쪽 절반을 살짝 밝혀 판이 평평해 보이지 않게 한다.
            Plate(pen, w, h, InkWidth + RimWidth, 0f, Color.Lerp(face, rim, 0.16f), 0.46f);
            Bracket(pen, w, h, false);
            Bracket(pen, w, h, true);
        }

        private static Vector2 At(float w, float h, float inset, bool right, float y)
        {
            float lean = LeanOf(h) * (1f - y / h);
            return new Vector2(right ? w - LeanOf(h) + lean - inset : lean + inset, y);
        }

        private static void Plate(Painter2D pen, float w, float h, float inset, float drop, Color color, float part = 1f)
        {
            float top = inset, bottom = Mathf.Lerp(inset, h - inset, part), round = Mathf.Min(Corner, h * 0.25f) - inset * 0.5f;
            var down = new Vector2(0f, drop);
            Vector2 a = At(w, h, inset, false, top) + down, b = At(w, h, inset, true, top) + down;
            Vector2 c = At(w, h, inset, true, bottom) + down, d = At(w, h, inset, false, bottom) + down;
            float low = part < 1f ? 0f : round;
            pen.fillColor = color;
            pen.BeginPath();
            pen.MoveTo((a + b) * 0.5f);
            pen.ArcTo(b, c, round);
            pen.ArcTo(c, d, low);
            pen.ArcTo(d, a, low);
            pen.ArcTo(a, b, round);
            pen.ClosePath();
            pen.Fill();
        }

        //  모서리를 감싼 금테. 아래쪽 것은 위쪽 것을 반 바퀴 돌린 모양이다.
        private void Bracket(Painter2D pen, float w, float h, bool lower)
        {
            const float Inset = 2.5f;
            float round = Mathf.Min(Corner, h * 0.25f), side = Mathf.Min(h * 0.62f, 62f), along = Mathf.Min(w * 0.22f, 44f);
            Vector2 from = At(w, h, Inset, false, side), corner = At(w, h, Inset, false, Inset), to = corner + Vector2.right * along;
            if (lower)
            {
                var far = new Vector2(w, h);
                from = far - from; corner = far - corner; to = far - to;
            }
            pen.lineCap = LineCap.Butt;
            pen.lineJoin = LineJoin.Round;
            foreach (var (color, width) in new[] { (Ink, AccentWidth + 3f), (accent, AccentWidth) })
            {
                pen.strokeColor = color;
                pen.lineWidth = width;
                pen.BeginPath();
                pen.MoveTo(from);
                pen.ArcTo(corner, to, round);
                pen.LineTo(to);
                pen.Stroke();
            }
        }
    }
}
