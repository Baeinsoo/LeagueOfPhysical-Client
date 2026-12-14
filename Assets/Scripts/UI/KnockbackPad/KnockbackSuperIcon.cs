using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 필살기 버튼 가운데의 충격파 아이콘 — 여덟 갈래 별(사방으로 밀어낸다)과 가운데 원. 그림 파일 없이 코드로 그린다.
    /// 준비되기 전엔 흐린 흰색, 준비되면 진한 흰색.
    /// </summary>
    [UxmlElement]
    public sealed partial class KnockbackSuperIcon : VisualElement
    {
        private static readonly Color Outline = new Color(0.2f, 0.12f, 0.05f, 0.9f);
        private bool ready;

        public KnockbackSuperIcon()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        public bool Ready
        {
            get => ready;
            set
            {
                if (ready == value) return;
                ready = value;
                MarkDirtyRepaint();
            }
        }

        private void Draw(MeshGenerationContext ctx)
        {
            var r = contentRect;
            float size = Mathf.Min(r.width, r.height);
            if (size <= 0f) return;
            var c = r.center;
            float outer = size * 0.48f, inner = size * 0.24f;
            var p = ctx.painter2D;
            p.BeginPath();
            for (int i = 0; i < 16; i++)
            {
                float a = (i * 22.5f - 90f) * Mathf.Deg2Rad;
                float rad = i % 2 == 0 ? outer : inner;
                var pt = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rad;
                if (i == 0) p.MoveTo(pt); else p.LineTo(pt);
            }
            p.ClosePath();
            p.fillColor = ready ? Color.white : new Color(1f, 1f, 1f, 0.55f);
            p.Fill();
            p.strokeColor = Outline;
            p.lineWidth = Mathf.Max(2f, size * 0.05f);
            p.lineJoin = LineJoin.Round;
            p.Stroke();

            p.BeginPath();
            p.Arc(c, size * 0.13f, 0f, 360f);
            p.fillColor = ready ? new Color(1f, 0.45f, 0.1f) : new Color(1f, 0.6f, 0.3f, 0.6f);
            p.Fill();
        }
    }
}
