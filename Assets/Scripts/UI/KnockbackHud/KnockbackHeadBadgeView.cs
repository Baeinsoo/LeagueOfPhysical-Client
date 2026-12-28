using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>머리 위 배지 하나 — 동그라미 바탕(종류별 색) 안에 아이템 그림, 필살기 준비는 흰 별.</summary>
    public static class KnockbackHeadBadgeView
    {
        public static VisualElement Create(LOP.KnockbackHeadBadge badge)
        {
            var circle = new VisualElement { pickingMode = PickingMode.Ignore };
            circle.AddToClassList("head-badge");
            circle.AddToClassList("head-badge--" + badge.ToString().ToLowerInvariant());
            VisualElement inner;
            if (badge == LOP.KnockbackHeadBadge.Super)
            {
                inner = new VisualElement { pickingMode = PickingMode.Ignore };
                inner.generateVisualContent += DrawStar;
            }
            else
            {
                inner = new KnockbackItemIcon { Kind = ItemOf(badge) };
            }
            inner.AddToClassList("head-badge-icon");
            circle.Add(inner);
            return circle;
        }

        private static KnockbackItemKind ItemOf(LOP.KnockbackHeadBadge badge)
            => badge == LOP.KnockbackHeadBadge.Bomb ? KnockbackItemKind.Bomb
             : badge == LOP.KnockbackHeadBadge.Spread ? KnockbackItemKind.Spread
             : badge == LOP.KnockbackHeadBadge.Rapid ? KnockbackItemKind.Rapid
             : KnockbackItemKind.Shield;

        // 다섯 꼭지 흰 별(글꼴에 ★이 없을 수 있어 직접 그린다).
        private static void DrawStar(MeshGenerationContext context)
        {
            var rect = context.visualElement.contentRect;
            var center = rect.center;
            float outer = Mathf.Min(rect.width, rect.height) * 0.5f;
            float innerRadius = outer * 0.45f;
            var p = context.painter2D;
            p.fillColor = Color.white;
            p.BeginPath();
            for (int i = 0; i < 10; i++)
            {
                float radius = i % 2 == 0 ? outer : innerRadius;
                float angle = (-90f + i * 36f) * Mathf.Deg2Rad;
                var point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                if (i == 0) p.MoveTo(point); else p.LineTo(point);
            }
            p.ClosePath();
            p.Fill();
        }
    }
}
