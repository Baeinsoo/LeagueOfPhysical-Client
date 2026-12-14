using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 아이템 단계 표시 — 비스듬한 막대 여러 개(▰▰▱). 찬 칸은 아이템 색, 빈 칸은 어두운 회색에 옅은 흰 테두리.
    /// 둥근 점보다 칠해지는 면적이 두 배 넘어 작은 폰 화면에서도 단계가 읽힌다.
    /// </summary>
    public sealed class KnockbackLevelBar : VisualElement
    {
        public const float BlockWidth = 22f;
        public const float BlockHeight = 15f;
        public const float Gap = 5f;
        private const float SkewDegrees = 12f;
        private static readonly float Skew = BlockHeight * Mathf.Tan(SkewDegrees * Mathf.Deg2Rad);
        private static readonly Color Empty = new Color(57f / 255f, 57f / 255f, 78f / 255f);
        private static readonly Color EmptyEdge = new Color(1f, 1f, 1f, 0.28f);
        private static readonly Color Under = new Color(16f / 255f, 16f / 255f, 32f / 255f, 0.9f);

        private int level, max;
        private Color color = Color.white;
        private int popIndex = -1;
        private float popScale = 1f;

        public KnockbackLevelBar()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        public static float WidthOf(int max) => max <= 0 ? 0f : max * BlockWidth + (max - 1) * Gap + Skew;

        public void Set(int level, int max, Color color)
        {
            this.level = level;
            this.max = max;
            this.color = color;
            style.width = WidthOf(max);
            style.height = BlockHeight + 3f;
            MarkDirtyRepaint();
        }

        /// <summary>새로 찬 칸 하나만 크게 튀게 한다. scale 1이면 원래대로.</summary>
        public void SetPop(int index, float scale)
        {
            popIndex = index;
            popScale = scale;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext ctx)
        {
            var p = ctx.painter2D;
            for (int i = 0; i < max; i++)
            {
                float x = i * (BlockWidth + Gap);
                float s = i == popIndex ? popScale : 1f;
                bool filled = i < level;
                Block(p, x, 2f, s, Under, null, 0f);   // 아래로 비치는 두께
                Block(p, x, 0f, s, filled ? color : Empty, filled ? (Color?)null : EmptyEdge, 2f);
                if (filled)
                {
                    // 윗면 반짝임 — 아이템 색 위에 흰 띠.
                    Block(p, x, 0f, s, new Color(1f, 1f, 1f, 0.35f), null, 0f, 2.5f);
                }
            }
        }

        private static void Block(Painter2D p, float x, float y, float scale, Color fill, Color? stroke, float strokeWidth, float height = BlockHeight)
        {
            var center = new Vector2(x + (BlockWidth + Skew) * 0.5f, y + BlockHeight * 0.5f);
            Vector2 At(float px, float py) => center + (new Vector2(px, py) - center) * scale;
            float shift = Skew * (height / BlockHeight);
            p.BeginPath();
            p.MoveTo(At(x + Skew, y));
            p.LineTo(At(x + Skew + BlockWidth, y));
            p.LineTo(At(x + Skew + BlockWidth - shift, y + height));
            p.LineTo(At(x + Skew - shift, y + height));
            p.ClosePath();
            p.fillColor = fill;
            p.Fill();
            if (stroke.HasValue)
            {
                p.strokeColor = stroke.Value;
                p.lineWidth = strokeWidth;
                p.Stroke();
            }
        }
    }
}
