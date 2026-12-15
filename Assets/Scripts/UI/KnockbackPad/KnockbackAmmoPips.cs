using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 발사 버튼 위 탄 칸(HUD 2단계 시안 ③) — 굵고 비스듬한 칸. 찬 칸은 노랑(아래로 진한 띠), 차는 중인 칸은 옅은 노랑이
    /// 왼쪽부터 차오르고, 빈 칸은 어두운 보라. 아이템 단계 막대와 같은 모양이라 같은 말로 읽힌다.
    /// </summary>
    public sealed class KnockbackAmmoPips : VisualElement
    {
        public const float PipWidth = 54f;
        public const float PipHeight = 30f;
        public const float Gap = 10f;
        private const float SkewDegrees = 14f;
        private static readonly float Skew = PipHeight * Mathf.Tan(SkewDegrees * Mathf.Deg2Rad);
        private static readonly Color Empty = new Color(58f / 255f, 55f / 255f, 96f / 255f);
        private static readonly Color EmptyShade = new Color(0f, 0f, 0f, 0.28f);
        private static readonly Color Full = LOP.KnockbackTheme.Hex(0xFFD23F);
        private static readonly Color FullShade = LOP.KnockbackTheme.Hex(0xD99A00);
        private static readonly Color Charging = new Color(1f, 210f / 255f, 63f / 255f, 0.55f);
        private const float ShadeHeight = 7f;

        private int max = -1, ammo = -1;
        private float reload01 = -1f;

        public KnockbackAmmoPips()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        public static float WidthOf(int max) => max <= 0 ? 0f : max * PipWidth + (max - 1) * Gap + Skew;

        /// <summary>바뀐 것이 있을 때만 다시 그린다(매 프레임 불린다).</summary>
        public void Set(int max, int ammo, float reload01)
        {
            reload01 = Mathf.Round(Mathf.Clamp01(reload01) * 100f) / 100f;
            if (max == this.max && ammo == this.ammo && Mathf.Approximately(reload01, this.reload01)) return;
            if (max != this.max)
            {
                style.width = WidthOf(max);
                style.height = PipHeight;
            }
            this.max = max;
            this.ammo = ammo;
            this.reload01 = reload01;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            var p = context.painter2D;
            for (int i = 0; i < max; i++)
            {
                float x = i * (PipWidth + Gap);
                float fill = KnockbackPadViewModel.PipFill(i, ammo, reload01);
                Pip(p, x, 1f, 0f, PipHeight, Empty);
                Pip(p, x, 1f, PipHeight - ShadeHeight, PipHeight, EmptyShade);
                if (fill >= 1f)
                {
                    Pip(p, x, 1f, 0f, PipHeight, Full);
                    Pip(p, x, 1f, PipHeight - ShadeHeight, PipHeight, FullShade);
                }
                else if (fill > 0f)
                {
                    Pip(p, x, fill, 0f, PipHeight, Charging);
                }
            }
        }

        // 왼쪽부터 width01만큼, 위 top~아래 bottom 띠를 비스듬한 칸 모양으로 칠한다.
        private static void Pip(Painter2D p, float x, float width01, float top, float bottom, Color color)
        {
            float w = PipWidth * width01;
            float ShiftAt(float y) => Skew * (1f - y / PipHeight);
            p.BeginPath();
            p.MoveTo(new Vector2(x + ShiftAt(top), top));
            p.LineTo(new Vector2(x + ShiftAt(top) + w, top));
            p.LineTo(new Vector2(x + ShiftAt(bottom) + w, bottom));
            p.LineTo(new Vector2(x + ShiftAt(bottom), bottom));
            p.ClosePath();
            p.fillColor = color;
            p.Fill();
        }
    }
}
