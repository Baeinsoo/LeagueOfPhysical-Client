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
        //  패러세일이 펴지는 문턱(SkydivePadViewModel)과 같은 값. 다이브 쪽도 같은 거리에서 그림을 바꾼다.
        public const float Threshold = 0.45f;

        /// <summary>슬라이더 값(−1 왼쪽 ~ +1 오른쪽)으로 손잡이에 보일 자세.</summary>
        public static SkydivePose PoseOf(float slider)
            => slider <= -Threshold ? SkydivePose.Glide
             : slider >= Threshold ? SkydivePose.Dive
             : SkydivePose.Spread;
    }

    /// <summary>
    /// 자세 그림(패러세일·대자·다이브). 40×40 칸에 그린 실루엣을 요소 크기에 맞춰 늘린다 — 그림 파일 없이 어느 크기에서도 또렷하다.
    /// 위젯이라 조작판 상태는 모른다. <see cref="Pose"/>와 <see cref="Color"/>만 받는다.
    /// </summary>
    public sealed class PostureGlyphElement : VisualElement
    {
        private SkydivePose _pose;
        private Color _color = Color.white;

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

        private void Draw(MeshGenerationContext ctx)
        {
            var rect = contentRect;
            float size = Mathf.Min(rect.width, rect.height);
            if (size <= 0f)
            {
                return;
            }
            float k = size / 40f;
            var origin = new Vector2(rect.x + (rect.width - size) * 0.5f, rect.y + (rect.height - size) * 0.5f);
            Vector2 P(float x, float y) => origin + new Vector2(x, y) * k;

            var p = ctx.painter2D;
            p.fillColor = _color;
            p.strokeColor = _color;
            p.lineCap = LineCap.Round;

            void Poly(params float[] xy)
            {
                p.BeginPath();
                p.MoveTo(P(xy[0], xy[1]));
                for (int i = 2; i < xy.Length; i += 2)
                {
                    p.LineTo(P(xy[i], xy[i + 1]));
                }
                p.ClosePath();
                p.Fill();
            }
            void Circle(float x, float y, float r)
            {
                p.BeginPath();
                p.Arc(P(x, y), r * k, Angle.Degrees(0f), Angle.Degrees(360f));
                p.Fill();
            }
            void Line(float x0, float y0, float x1, float y1, float width)
            {
                p.lineWidth = width * k;
                p.BeginPath();
                p.MoveTo(P(x0, y0));
                p.LineTo(P(x1, y1));
                p.Stroke();
            }

            switch (_pose)
            {
                case SkydivePose.Glide:
                    //  날개(아래로 휜 띠) — 위쪽 곡선과 아래쪽 곡선 사이를 채운다.
                    p.BeginPath();
                    p.MoveTo(P(2f, 13f));
                    p.QuadraticCurveTo(P(20f, -1f), P(38f, 13f));
                    p.LineTo(P(35f, 16f));
                    p.QuadraticCurveTo(P(20f, 5f), P(5f, 16f));
                    p.ClosePath();
                    p.Fill();
                    Line(6f, 16f, 17f, 24f, 1.6f);
                    Line(34f, 16f, 23f, 24f, 1.6f);
                    Circle(20f, 23f, 3.6f);
                    Poly(16.5f, 27.5f, 23.5f, 27.5f, 22.7f, 33.5f, 20.9f, 33.5f, 20f, 38.5f, 19f, 38.5f, 18.1f, 33.5f, 16.3f, 33.5f);
                    Line(16.5f, 28f, 13f, 24f, 2.2f);
                    Line(23.5f, 28f, 27f, 24f, 2.2f);
                    break;

                case SkydivePose.Spread:
                    Circle(20f, 9f, 4.5f);
                    Poly(16f, 15f, 24f, 15f, 24f, 25f, 16f, 25f);
                    Poly(16f, 16f, 5f, 9f, 4f, 12f, 15f, 19f);
                    Poly(24f, 16f, 35f, 9f, 36f, 12f, 25f, 19f);
                    Poly(16f, 24f, 9f, 35f, 12f, 36f, 19f, 26f);
                    Poly(24f, 24f, 31f, 35f, 28f, 36f, 21f, 26f);
                    break;

                case SkydivePose.Dive:
                    //  머리가 아래, 팔은 몸 옆으로 붙이고, 위로 속도선.
                    Circle(20f, 33f, 4.6f);
                    p.BeginPath();
                    p.MoveTo(P(16f, 27.5f));
                    p.QuadraticCurveTo(P(20f, 29.5f), P(24f, 27.5f));
                    p.LineTo(P(23f, 14f));
                    p.LineTo(P(17f, 14f));
                    p.ClosePath();
                    p.Fill();
                    Poly(17f, 14f, 15.5f, 3f, 18.5f, 3f, 20f, 12f, 21.5f, 3f, 24.5f, 3f, 23f, 14f);
                    Poly(16.5f, 26f, 9f, 15f, 11f, 13.5f, 17.5f, 21f);
                    Poly(23.5f, 26f, 31f, 15f, 29f, 13.5f, 22.5f, 21f);
                    var faded = _color;
                    faded.a *= 0.75f;
                    p.strokeColor = faded;
                    Line(6f, 2f, 6f, 11f, 2f);
                    Line(34f, 2f, 34f, 11f, 2f);
                    Line(10f, 0.5f, 10f, 6f, 2f);
                    Line(30f, 0.5f, 30f, 6f, 2f);
                    break;
            }
        }
    }
}
