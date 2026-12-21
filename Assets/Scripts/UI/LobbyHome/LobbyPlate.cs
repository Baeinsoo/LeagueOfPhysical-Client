using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    // 하단 컨트롤의 공통 외곽선. 높이에 비례해 기울이므로 가로폭이 바뀌어도 각도가 같다.
    [UxmlElement]
    public partial class LobbyPlate : VisualElement
    {
        private static readonly CustomStyleProperty<Color> Top = new("--plate-top");
        private static readonly CustomStyleProperty<Color> Bottom = new("--plate-bottom");
        private static readonly CustomStyleProperty<Color> Rim = new("--plate-rim");
        private static readonly CustomStyleProperty<Color> Edge = new("--plate-edge");
        private static readonly CustomStyleProperty<float> Depth = new("--plate-depth");
        private static readonly Color Ink = new Color32(30, 15, 65, 255);
        private Color _top, _bottom, _rim, _edge;
        private float _depth;
        private Texture2D _art;

        public LobbyPlate()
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
            Layer(ctx, width, height, 0, 0, Ink, Ink);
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
        private static void Layer(MeshGenerationContext ctx, float width, float height, float inset,
            float offset, Color top, Color bottom, Texture2D art = null)
        {
            const int segments = 8;
            const int rows = (segments + 1) * 2;
            var mesh = ctx.Allocate(rows * 2, (rows - 1) * 6, art);
            float skew = height * .19f;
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
                for (int side = 0; side < 2; side++)
                {
                    float x = side == 0 ? left : right;
                    mesh.SetNextVertex(new Vertex
                    {
                        position = new Vector3(x, inset + y + offset, Vertex.nearZ),
                        tint = Color.Lerp(top, bottom, t),
                        uv = new Vector2(.5f + (x / (artWidth + skew * .5f) - .5f) * uvWidth, .5f + (.5f - t) * uvHeight)
                    });
                }
                if (i == 0) continue;
                ushort v = (ushort)(2 * (i - 1));
                mesh.SetNextIndex(v);
                mesh.SetNextIndex((ushort)(v + 1));
                mesh.SetNextIndex((ushort)(v + 2));
                mesh.SetNextIndex((ushort)(v + 2));
                mesh.SetNextIndex((ushort)(v + 1));
                mesh.SetNextIndex((ushort)(v + 3));
            }
        }
    }
}
