using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>경기장 그림 위 왼쪽을 어둡게 덮어 글이 읽히게 한다. 오른쪽으로 갈수록 투명해진다.</summary>
    [UxmlElement]
    public partial class LoadingShade : VisualElement
    {
        private static readonly Color32 Dark = new Color32(22, 13, 48, 232);
        private static readonly Color32 Half = new Color32(22, 13, 48, 150);
        private static readonly Color32 Light = new Color32(22, 13, 48, 40);

        public LoadingShade()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Paint;
        }

        private void Paint(MeshGenerationContext context)
        {
            float w = contentRect.width, h = contentRect.height;
            if (!(w > 0f && h > 0f)) return;
            var stops = new[] { (0f, Dark), (.28f, Dark), (.52f, Half), (.78f, Light), (1f, Light) };
            var mesh = context.Allocate(stops.Length * 2, (stops.Length - 1) * 6);
            foreach (var (x, color) in stops)
            {
                mesh.SetNextVertex(new Vertex { position = new Vector3(x * w, 0, Vertex.nearZ), tint = color });
                mesh.SetNextVertex(new Vertex { position = new Vector3(x * w, h, Vertex.nearZ), tint = color });
            }
            for (ushort i = 0; i < stops.Length - 1; i++)
            {
                ushort a = (ushort)(i * 2);
                foreach (var k in new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 }) mesh.SetNextIndex((ushort)k);
            }
        }
    }
}
