using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 아이템 종류 아이콘(선으로 그린 작은 그림). 바닥 아이템 모양과 같은 것을 가리킨다:
    /// 날개 신발 · 조준경 · 탄알 셋 · 원판 턱을 넘어 돌아오는 화살표 · 심지 폭탄. 글꼴에 기대지 않는다.
    /// </summary>
    public sealed class KnockbackItemIcon : VisualElement
    {
        private KnockbackItemKind kind;

        public KnockbackItemIcon()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        public KnockbackItemKind Kind
        {
            get => kind;
            set
            {
                if (kind == value) return;
                kind = value;
                MarkDirtyRepaint();
            }
        }

        private void Draw(MeshGenerationContext ctx)
        {
            float w = contentRect.width, h = contentRect.height;
            if (w <= 0f || h <= 0f) return;
            var p = ctx.painter2D;
            var color = KnockbackItemDisplay.ColorOf(kind);
            p.strokeColor = color;
            p.fillColor = color;
            p.lineWidth = Mathf.Max(2f, w * 0.07f);
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            //  0~1 좌표로 그린다(위가 0).
            Vector2 P(float x, float y) => new Vector2(x * w, y * h);

            switch (kind)
            {
                case KnockbackItemKind.Speed:
                    p.BeginPath();
                    p.MoveTo(P(0.12f, 0.82f)); p.LineTo(P(0.88f, 0.82f)); p.LineTo(P(0.86f, 0.68f));
                    p.LineTo(P(0.55f, 0.58f)); p.LineTo(P(0.48f, 0.36f)); p.LineTo(P(0.2f, 0.36f));
                    p.ClosePath(); p.Fill();
                    //  발목 뒤로 펼친 흰 날개 — 깃털 셋.
                    p.fillColor = Color.white;
                    for (int i = 0; i < 3; i++)
                    {
                        float y = 0.08f + i * 0.12f;
                        p.BeginPath();
                        p.MoveTo(P(0.36f, 0.36f + i * 0.03f));
                        p.LineTo(P(0.0f + i * 0.04f, y));
                        p.LineTo(P(0.08f + i * 0.04f, y + 0.12f));
                        p.ClosePath(); p.Fill();
                    }
                    break;

                case KnockbackItemKind.Range:
                    p.BeginPath(); p.Arc(P(0.5f, 0.5f), w * 0.32f, 0f, 360f); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(0.5f, 0.06f)); p.LineTo(P(0.5f, 0.32f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(0.5f, 0.68f)); p.LineTo(P(0.5f, 0.94f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(0.06f, 0.5f)); p.LineTo(P(0.32f, 0.5f)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(0.68f, 0.5f)); p.LineTo(P(0.94f, 0.5f)); p.Stroke();
                    p.fillColor = new Color(1f, 0.3f, 0.25f);
                    p.BeginPath(); p.Arc(P(0.5f, 0.5f), w * 0.07f, 0f, 360f); p.Fill();
                    break;

                case KnockbackItemKind.Ammo:
                    for (int i = 0; i < 3; i++)
                    {
                        float x = 0.2f + i * 0.3f;
                        float top = i == 1 ? 0.12f : 0.2f;
                        p.BeginPath();
                        p.MoveTo(P(x - 0.1f, 0.88f)); p.LineTo(P(x + 0.1f, 0.88f)); p.LineTo(P(x + 0.1f, top + 0.24f));
                        p.LineTo(P(x, top)); p.LineTo(P(x - 0.1f, top + 0.24f));
                        p.ClosePath(); p.Fill();
                    }
                    break;

                case KnockbackItemKind.OneUp:
                    p.strokeColor = new Color(0.75f, 0.72f, 0.8f);
                    p.BeginPath(); p.MoveTo(P(0.06f, 0.5f)); p.LineTo(P(0.56f, 0.5f)); p.Stroke();
                    p.strokeColor = color;
                    p.BeginPath();
                    p.MoveTo(P(0.66f, 0.94f));
                    p.BezierCurveTo(P(0.98f, 0.8f), P(0.98f, 0.26f), P(0.5f, 0.26f));
                    p.Stroke();
                    p.BeginPath();
                    p.MoveTo(P(0.3f, 0.26f)); p.LineTo(P(0.52f, 0.1f)); p.LineTo(P(0.52f, 0.42f));
                    p.ClosePath(); p.Fill();
                    break;

                default:
                    p.fillColor = new Color(0.12f, 0.12f, 0.16f);
                    p.strokeColor = Color.white;
                    p.lineWidth = Mathf.Max(1.5f, w * 0.04f);
                    p.BeginPath(); p.Arc(P(0.44f, 0.6f), w * 0.32f, 0f, 360f); p.Fill(); p.Stroke();
                    p.strokeColor = new Color(0.85f, 0.7f, 0.45f);
                    p.lineWidth = Mathf.Max(2f, w * 0.06f);
                    p.BeginPath(); p.MoveTo(P(0.62f, 0.32f)); p.QuadraticCurveTo(P(0.72f, 0.14f), P(0.84f, 0.14f)); p.Stroke();
                    p.fillColor = color;
                    p.BeginPath(); p.Arc(P(0.86f, 0.12f), w * 0.09f, 0f, 360f); p.Fill();
                    break;
            }
        }
    }
}
