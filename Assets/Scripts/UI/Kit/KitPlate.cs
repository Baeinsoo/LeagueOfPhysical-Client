using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    // 버튼과 카드의 공통 외곽선. 높이에 비례해 기울이므로 가로폭이 바뀌어도 각도가 같다.
    [UxmlElement]
    public partial class KitPlate : VisualElement
    {
        private static readonly CustomStyleProperty<Color> Top = new("--plate-top");
        private static readonly CustomStyleProperty<Color> Bottom = new("--plate-bottom");
        private static readonly CustomStyleProperty<Color> Rim = new("--plate-rim");
        private static readonly CustomStyleProperty<Color> Edge = new("--plate-edge");
        private static readonly CustomStyleProperty<float> Depth = new("--plate-depth");
        private static readonly Color Ink = new Color32(30, 15, 65, 255);
        private Color _top, _bottom, _rim, _edge;
        private static readonly CustomStyleProperty<float> Tilt = new("--plate-tilt");
        private float _tilt = .19f;
        private float _depth;

        public static KitPlate AddBackground(VisualElement host, string style)
        {
            var plate = new KitPlate();
            plate.AddToClassList("kit-slant");
            plate.AddToClassList(style);
            host.Insert(0, plate);
            return plate;
        }
        private Texture2D _art;

        public KitPlate()
        {
            pickingMode = PickingMode.Ignore;
            RegisterCallback<CustomStyleResolvedEvent>(Resolve);
            generateVisualContent += Paint;
        }

        public void SetArt(Texture2D art)
        {
            if (_art == art) return;
            _art = art;
            MarkDirtyRepaint();
        }

        private void Resolve(CustomStyleResolvedEvent evt)
        {
            var styles = evt.customStyle;
            styles.TryGetValue(Top, out _top);
            styles.TryGetValue(Bottom, out _bottom);
            styles.TryGetValue(Rim, out _rim);
            styles.TryGetValue(Edge, out _edge);
            styles.TryGetValue(Depth, out _depth);
            _tilt = styles.TryGetValue(Tilt, out var tilt) ? Mathf.Clamp(tilt, 0, .19f) : .19f;
            MarkDirtyRepaint();
        }

        private void Paint(MeshGenerationContext ctx)
        {
            float width = contentRect.width, height = contentRect.height - _depth;
            if (!(width > 70 && height > 48)) return;
            if (_depth > 0)
            {
                Layer(ctx, width, height, 0, _depth, Ink, Ink);
                Layer(ctx, width, height, 4, _depth, _edge, _edge);
            }
            // 앞판과 옆면의 접합부에서 검은 외곽선이 두 겹이 되지 않게 한다.
            Layer(ctx, width, height, 0, 0, Ink, _depth > 0 ? _edge : Ink);
            Layer(ctx, width, height, 4, 0, _rim, _bottom);
            Layer(ctx, width, height, 9, 0, _top, _bottom);
            if (_art != null)
                Layer(ctx, width, height, 9, 0, Color.white, Color.white, _art);

            // 플레이 버튼에만 짧은 곡선 반사광을 넣는다.
            if (_depth < 12) return;
            var pen = ctx.painter2D;
            float x = height * .19f;
            pen.lineWidth = 6;
            pen.lineCap = LineCap.Round;
            pen.strokeColor = new Color(1, 1, 1, .72f);
            pen.BeginPath();
            pen.MoveTo(new Vector2(x + 11, 32));
            pen.QuadraticCurveTo(new Vector2(x + 14, 16), new Vector2(x + 32, 16));
            pen.LineTo(new Vector2(x + 86, 16));
            pen.Stroke();
        }

        // 둥근 모서리 부분만 세분화한 가로 띠. 그림의 UV는 화면 좌표 기준이라 그림 자체는 기울지 않는다.
        private void Layer(MeshGenerationContext ctx, float width, float height, float inset,
            float offset, Color top, Color bottom, Texture2D art = null)
        {
            const int segments = 14;
            const int rows = (segments + 1) * 2;
            // 기존 경계의 중심(바깥 0.675px)을 유지하고 양쪽으로 알파를 분산한다.
            // 각 면을 같은 폭으로 처리해야 검은 테두리가 배율에 따라 두꺼워지지 않는다.
            const int stride = 8; // 왼쪽과 오른쪽 각각 네 단계의 피복률
            var mesh = ctx.Allocate(rows * stride, ((rows - 1) * (stride - 1) + 6) * 6, art);
            float pixel = 1f / Mathf.Max(.25f, scaledPixelsPerPoint);
            float center = .675f * pixel;
            // 폭이 좁은 테두리에서도 가운데 불투명한 구간을 유지한다.
            float band = Mathf.Min(1.85f * pixel, 1.95f);

            float tilt = _tilt;
            float skew = height * tilt;
            float radius = Mathf.Min(26f, height * .2f) - inset;
            float span = height - inset * 2;
            float artWidth = width * .46f;
            float uvWidth = art ? Mathf.Min(1, artWidth * art.height / (span * art.width)) : 1;
            float uvHeight = art ? Mathf.Min(1, span * art.width / (artWidth * art.height)) : 1;
            for (int i = 0; i < rows; i++)
            {
                bool lower = i > segments;
                float angle = (lower ? rows - 1 - i : i) * Mathf.PI / (2 * segments);
                float corner = radius * (1 - Mathf.Sin(angle));
                float y = radius * (1 - Mathf.Cos(angle));
                if (lower) y = span - y;
                float t = y / span;
                float lean = skew * (1 - (inset + y) / height);
                float left = inset + corner + lean;
                float right = art ? artWidth + lean - skew * .5f : width - inset - corner - skew + lean;
                var tint = (Color32)Color.Lerp(top, bottom, t);
                float dy = (lower ? 1f : -1f) * Mathf.Cos(angle);
                float dx = Mathf.Sin(angle);
                // 기울인 윤곽의 바깥 법선. 그림 오른쪽만 둥글지 않은 직선이다.
                var leftNormal = new Vector2(-dx, dy - tilt * dx).normalized;
                // 직선 끝도 각 띠의 높이에 맞춰 이동한다. 첫 띠의 안쪽 정점이 다음 띠를 넘지 않게 한다.
                var rightNormal = art
                    ? new Vector2(1f - tilt * dy, dy)
                    : new Vector2(dx, dy + tilt * dx).normalized;
                Vector2 l = new Vector2(left, inset + y + offset);
                Vector2 r = new Vector2(right, l.y);
                Vector2 uvL = new Vector2(.5f + (left / (artWidth + skew * .5f) - .5f) * uvWidth, .5f + (.5f - t) * uvHeight);
                Vector2 uvR = new Vector2(.5f + (right / (artWidth + skew * .5f) - .5f) * uvWidth, uvL.y);
                AddEdge(mesh, l, leftNormal, uvL, tint, center, band, false);
                AddEdge(mesh, r, rightNormal, uvR, tint, center, band, true);

                if (i == 0) continue;
                int v = stride * (i - 1);
                for (int j = v; j < v + stride - 1; j++)
                    Quad(mesh, j, j + 1, j + stride, j + stride + 1);
            }

            // 가로변도 옆면과 같은 알파를 공유해 둥근 모서리에서 이음새가 보이지 않게 한다.
            int last = (rows - 1) * stride;
            for (int j = 0; j < 3; j++)
            {
                Quad(mesh, j, 7 - j, j + 1, 6 - j);
                Quad(mesh, last + j + 1, last + 6 - j, last + j, last + 7 - j);
            }
        }

        // 단일 선형 구간 대신 부드러운 S자 곡선을 근사한다. 좌우 정점은 모두 왼쪽부터 기록한다.
        private static void AddEdge(MeshWriteData mesh, Vector2 point, Vector2 normal, Vector2 uv,
            Color32 color, float center, float band, bool right)
        {
            for (int i = 0; i < 4; i++)
            {
                int step = right ? 3 - i : i;
                var tint = color;
                tint.a = (byte)Mathf.RoundToInt(color.a * (step switch { 0 => 0f, 1 => .21f, 2 => .79f, _ => 1f }));
                float distance = center + band * (1f - step * (2f / 3f));
                AddVertex(mesh, point + normal * distance, tint, uv);
            }
        }

        private static void AddVertex(MeshWriteData mesh, Vector2 point, Color32 tint, Vector2 uv)
        {
            mesh.SetNextVertex(new Vertex { position = new Vector3(point.x, point.y, Vertex.nearZ), tint = tint, uv = uv });
        }

        private static void Quad(MeshWriteData mesh, int a, int b, int c, int d)
        {
            mesh.SetNextIndex((ushort)a);
            mesh.SetNextIndex((ushort)b);
            mesh.SetNextIndex((ushort)c);
            mesh.SetNextIndex((ushort)c);
            mesh.SetNextIndex((ushort)b);
            mesh.SetNextIndex((ushort)d);
        }
    }
}
