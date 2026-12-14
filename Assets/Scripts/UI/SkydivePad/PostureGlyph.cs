using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>조작판에 그리는 세 자세.</summary>
    public enum SkydivePose
    {
        Glide,
        Spread,
        Dive,
    }

    public static class PostureGlyphRules
    {
        //  패러세일이 펴지는 문턱. 다이브 쪽도 같은 거리에서 그림을 바꾼다.
        public const float Threshold = 0.45f;

        /// <summary>슬라이더 값(−1 왼쪽 ~ +1 오른쪽)으로 손잡이에 보일 자세.</summary>
        public static SkydivePose PoseOf(float slider)
            => slider <= -Threshold ? SkydivePose.Glide
             : slider >= Threshold ? SkydivePose.Dive
             : SkydivePose.Spread;

        /// <summary>
        /// 켜 보일 자세. 패러세일은 시뮬이 실제로 폈을 때만(탈진·발판 위·기절 중엔 왼쪽으로 밀어도 안 펴진다),
        /// 다이브는 민 쪽으로, 나머지는 낙하.
        /// </summary>
        public static SkydivePose ActivePose(float slider, bool gliding)
            => gliding ? SkydivePose.Glide
             : PoseOf(slider) == SkydivePose.Dive ? SkydivePose.Dive
             : SkydivePose.Spread;
    }

    /// <summary>
    /// 자세 그림(패러세일·낙하·다이브) — 치비 비율(큰 머리, 짧고 끝이 둥근 팔다리)의 흰 실루엣.
    /// 48×48 칸에 그린 것을 요소 크기에 맞춰 늘린다 — 그림 파일 없이 어느 크기에서도 또렷하다.
    /// 위젯이라 조작판 상태는 모른다. <see cref="Pose"/>·<see cref="Color"/>·<see cref="ShadowColor"/>만 받는다.
    /// </summary>
    public sealed class PostureGlyphElement : VisualElement
    {
        private SkydivePose _pose;
        private Color _color = Color.white;
        private Color _shadow = Color.clear;

        public PostureGlyphElement()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        public SkydivePose Pose
        {
            get => _pose;
            set { if (_pose != value) { _pose = value; MarkDirtyRepaint(); } }
        }

        public Color Color
        {
            get => _color;
            set { if (_color != value) { _color = value; MarkDirtyRepaint(); } }
        }

        /// <summary>그림 아래로 살짝 비켜 깔리는 그림자 색. 밝은 하늘·모래 위에서 흰 그림의 테두리를 살린다. 투명이면 안 그린다.</summary>
        public Color ShadowColor
        {
            get => _shadow;
            set { if (_shadow != value) { _shadow = value; MarkDirtyRepaint(); } }
        }

        private void Draw(MeshGenerationContext ctx)
        {
            var g = Glyph48.Begin(ctx, contentRect);
            if (g.Scale <= 0f)
            {
                return;
            }
            if (_shadow.a > 0f)
            {
                DrawPose(g.Shifted(0f, 1.6f), _shadow);
            }
            DrawPose(g, _color);
        }

        private void DrawPose(Glyph48 g, Color color)
        {
            g.Use(color);
            switch (_pose)
            {
                case SkydivePose.Glide:
                    //  캐노피(아래로 휜 띠) — 위쪽 곡선과 아래쪽 곡선 사이를 채운다.
                    g.P.BeginPath();
                    g.P.MoveTo(g.At(3f, 15f));
                    g.P.QuadraticCurveTo(g.At(24f, -2f), g.At(45f, 15f));
                    g.P.LineTo(g.At(42f, 19f));
                    g.P.QuadraticCurveTo(g.At(24f, 9f), g.At(6f, 19f));
                    g.P.ClosePath();
                    g.P.Fill();
                    g.Line(7f, 18f, 17f, 28f, 1.6f);
                    g.Line(41f, 18f, 31f, 28f, 1.6f);
                    g.Circle(24f, 27f, 5.5f);
                    g.Capsule(20f, 33f, 8f, 8f);
                    g.Line(20f, 35f, 16f, 32f, 3.5f);
                    g.Line(28f, 35f, 32f, 32f, 3.5f);
                    g.Line(21f, 40f, 19f, 44f, 3.5f);
                    g.Line(27f, 40f, 29f, 44f, 3.5f);
                    break;

                case SkydivePose.Spread:
                    g.Circle(24f, 12f, 8f);
                    g.Capsule(19f, 22f, 10f, 12f);
                    g.Line(20f, 25f, 10f, 19f, 6f);
                    g.Line(28f, 25f, 38f, 19f, 6f);
                    g.Line(21f, 32f, 14f, 40f, 6f);
                    g.Line(27f, 32f, 34f, 40f, 6f);
                    break;

                case SkydivePose.Dive:
                    //  머리가 아래, 다리는 위로, 양옆에 속도선.
                    g.Circle(24f, 37f, 8f);
                    g.Capsule(19f, 18f, 10f, 11f);
                    g.Line(21f, 19f, 20f, 9f, 5.5f);
                    g.Line(27f, 19f, 28f, 9f, 5.5f);
                    g.Line(20f, 25f, 15f, 19f, 5.5f);
                    g.Line(28f, 25f, 33f, 19f, 5.5f);
                    g.Line(10f, 6f, 10f, 13f, 2f);
                    g.Line(38f, 6f, 38f, 13f, 2f);
                    break;
            }
        }
    }

    /// <summary>패러세일이 잠겼을 때(탈진) 아이콘 옆에 붙는 자물쇠 배지 — 짙은 원 안에 흰 자물쇠.</summary>
    public sealed class LockBadgeElement : VisualElement
    {
        private static readonly Color Back = new Color32(0x49, 0x53, 0x5b, 0xff);

        public LockBadgeElement()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext ctx)
        {
            var g = Glyph48.Begin(ctx, contentRect);
            if (g.Scale <= 0f)
            {
                return;
            }
            g.Use(Back);
            g.Circle(24f, 24f, 24f);
            //  자물쇠: 몸통(둥근 네모 테두리)과 고리(위쪽 반원).
            g.Use(Color.white);
            g.P.lineWidth = 4.5f * g.Scale;
            g.P.BeginPath();
            g.P.MoveTo(g.At(14f, 22f));
            g.P.LineTo(g.At(34f, 22f));
            g.P.LineTo(g.At(34f, 36f));
            g.P.LineTo(g.At(14f, 36f));
            g.P.ClosePath();
            g.P.Stroke();
            g.P.BeginPath();
            g.P.Arc(g.At(24f, 16f), 6f * g.Scale, Angle.Degrees(180f), Angle.Degrees(360f));
            g.P.LineTo(g.At(30f, 22f));
            g.P.MoveTo(g.At(18f, 16f));
            g.P.LineTo(g.At(18f, 22f));
            g.P.Stroke();
        }
    }

    /// <summary>48×48 칸 좌표로 그리는 작은 도우미 — 칸을 요소 가운데에 맞춰 늘린다.</summary>
    internal readonly struct Glyph48
    {
        public readonly Painter2D P;
        public readonly Vector2 Origin;
        public readonly float Scale;

        private Glyph48(Painter2D p, Vector2 origin, float scale)
        {
            P = p;
            Origin = origin;
            Scale = scale;
        }

        public static Glyph48 Begin(MeshGenerationContext ctx, Rect rect)
        {
            float size = Mathf.Min(rect.width, rect.height);
            if (!(size > 0f))
            {
                return new Glyph48(ctx.painter2D, Vector2.zero, 0f);
            }
            var origin = new Vector2(rect.x + (rect.width - size) * 0.5f, rect.y + (rect.height - size) * 0.5f);
            var p = ctx.painter2D;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            return new Glyph48(p, origin, size / 48f);
        }

        public Glyph48 Shifted(float dx, float dy) => new Glyph48(P, Origin + new Vector2(dx, dy) * Scale, Scale);

        public Vector2 At(float x, float y) => Origin + new Vector2(x, y) * Scale;

        public void Use(Color color)
        {
            P.fillColor = color;
            P.strokeColor = color;
        }

        public void Circle(float x, float y, float r)
        {
            P.BeginPath();
            P.Arc(At(x, y), r * Scale, Angle.Degrees(0f), Angle.Degrees(360f));
            P.Fill();
        }

        /// <summary>끝이 반원인 몸통(가로 폭이 둥근 끝의 지름).</summary>
        public void Capsule(float x, float y, float w, float h)
        {
            float r = w * 0.5f;
            if (h <= w)
            {
                Circle(x + r, y + h * 0.5f, r);
                return;
            }
            P.lineWidth = w * Scale;
            P.BeginPath();
            P.MoveTo(At(x + r, y + r));
            P.LineTo(At(x + r, y + h - r));
            P.Stroke();
        }

        public void Line(float x0, float y0, float x1, float y1, float width)
        {
            P.lineWidth = width * Scale;
            P.BeginPath();
            P.MoveTo(At(x0, y0));
            P.LineTo(At(x1, y1));
            P.Stroke();
        }
    }
}
