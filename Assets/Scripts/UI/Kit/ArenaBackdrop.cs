using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    // 장식은 레이아웃과 입력에서 분리한다. 크기가 바뀔 때만 다시 그린다.
    [UxmlElement]
    public partial class ArenaBackdrop : VisualElement
    {
        public ArenaBackdrop()
        {
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.top = style.bottom = style.left = style.right = 0;
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext ctx)
        {
            float w = contentRect.width, h = contentRect.height;
            if (w <= 0 || h <= 0) return;
            var mesh = ctx.Allocate(4, 6);
            void Corner(float x, float y, Color32 tint) =>
                mesh.SetNextVertex(new Vertex { position = new Vector3(x, y, Vertex.nearZ), tint = tint });
            Corner(0, 0, new Color32(36, 129, 210, 255));
            Corner(w, 0, new Color32(99, 59, 187, 255));
            Corner(w, h, new Color32(35, 17, 80, 255));
            Corner(0, h, new Color32(31, 28, 104, 255));
            mesh.SetNextIndex(0); mesh.SetNextIndex(1); mesh.SetNextIndex(2);
            mesh.SetNextIndex(2); mesh.SetNextIndex(3); mesh.SetNextIndex(0);

            var pen = ctx.painter2D;
            void Stripe(float start, float width, float alpha)
            {
                pen.fillColor = new Color(1f, 1f, 1f, alpha);
                float x = start * w;
                pen.BeginPath();
                pen.MoveTo(new Vector2(x, 0));
                pen.LineTo(new Vector2(x + width * w, 0));
                pen.LineTo(new Vector2(x + width * w - h * .55f, h));
                pen.LineTo(new Vector2(x - h * .55f, h));
                pen.ClosePath();
                pen.Fill();
            }
            Stripe(.13f, .08f, .05f);
            Stripe(.23f, .012f, .12f);
            Stripe(.59f, .22f, .04f);
            Stripe(.83f, .02f, .05f);
            Stripe(1.06f, .075f, .06f);
        }
    }
}
