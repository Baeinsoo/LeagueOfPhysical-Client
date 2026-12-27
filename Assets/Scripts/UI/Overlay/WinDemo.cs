using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 이기는 법을 글 없이 보여 주는 짧은 반복 그림. 종목마다 그리는 법 하나를 두고, 없는 종목은 자리를 비운다.
    /// 640×470 칸에 그려 요소 크기에 맞춘다.
    /// </summary>
    [UxmlElement]
    public partial class WinDemo : VisualElement
    {
        private const float DesignWidth = 640f;
        private const float DesignHeight = 470f;
        private const float LoopSeconds = 1.7f;

        private Action<WinDemoPen, float> draw;
        private float startedAt;
        private readonly IVisualElementScheduledItem repaint;

        public WinDemo()
        {
            pickingMode = PickingMode.Ignore;
            style.display = DisplayStyle.None;
            generateVisualContent += Paint;
            repaint = schedule.Execute(MarkDirtyRepaint).Every(16);
            repaint.Pause();
        }

        public static bool Has(int gameModeId) => DrawingFor(gameModeId) != null;

        public void Show(int gameModeId)
        {
            draw = DrawingFor(gameModeId);
            style.display = draw != null ? DisplayStyle.Flex : DisplayStyle.None;
            startedAt = Time.realtimeSinceStartup;
            if (draw != null) repaint.Resume();
            else repaint.Pause();
        }

        private static Action<WinDemoPen, float> DrawingFor(int gameModeId) => gameModeId switch
        {
            11 or 12 => Knockback,
            _ => null,
        };

        private void Paint(MeshGenerationContext context)
        {
            float scale = Mathf.Min(contentRect.width / DesignWidth, contentRect.height / DesignHeight);
            if (draw == null || !(scale > 0f)) return;
            draw(new WinDemoPen(context.painter2D, scale), Mathf.Repeat(Time.realtimeSinceStartup - startedAt, LoopSeconds) / LoopSeconds);
        }

        //  쏜다 → 맞은 상대가 판 밖으로 날아가 떨어진다.
        private static void Knockback(WinDemoPen pen, float t)
        {
            pen.Polygon(new Color32(44, 29, 99, 255), new Vector2(20, 330), new Vector2(540, 330), new Vector2(540, 372), new Vector2(20, 372));
            pen.Polygon(new Color32(74, 52, 154, 255), new Vector2(20, 330), new Vector2(110, 230), new Vector2(470, 230), new Vector2(540, 330));
            pen.Outline(new Color32(255, 220, 112, 255), 8f, new Vector2(20, 330), new Vector2(110, 230), new Vector2(470, 230), new Vector2(540, 330));

            float recoil = 14f * Mathf.Max(0f, 1f - Mathf.Abs(t - .2f) * 12f);
            pen.Place(new Vector2(160f - recoil, 308f), 0f, 1f);
            pen.Ellipse(new Color32(22, 13, 48, 128), new Vector2(0, 8), 50, 15);
            pen.Body(new Color32(82, 219, 255, 255), new Color32(191, 242, 255, 255));
            pen.RoundRect(Color.white, new Rect(18, -68, 62, 24), 10);

            if (t > .2f && t < .42f)
            {
                pen.Place(new Vector2(245f + 130f * Mathf.InverseLerp(.2f, .42f, t), 252f), 0f, 1f);
                pen.Ellipse(Color.white, Vector2.zero, 22, 22);
                pen.Ellipse(new Color32(255, 220, 112, 255), Vector2.zero, 16, 16);
            }

            if (t > .92f) return;
            float hit = Mathf.InverseLerp(.42f, .92f, t);
            pen.Place(new Vector2(410f + 215f * hit, 308f - 150f * Mathf.Sin(hit * 2.4f) + 170f * hit * hit), hit * 300f, 1f - .35f * hit);
            pen.Body(new Color32(255, 106, 92, 255), new Color32(255, 208, 200, 255));
        }
    }

    /// <summary><see cref="WinDemo"/>의 그리기 도구 — 놓을 자리·회전·크기를 정하고 도형을 칠한다.</summary>
    public sealed class WinDemoPen
    {
        private readonly Painter2D painter;
        private readonly float unit;
        private Vector2 origin;
        private float angle, scale = 1f;

        public WinDemoPen(Painter2D painter, float unit)
        {
            this.painter = painter;
            this.unit = unit;
        }

        public void Place(Vector2 position, float degrees, float size)
        {
            origin = position;
            angle = degrees * Mathf.Deg2Rad;
            scale = size;
        }

        private Vector2 Map(Vector2 p)
        {
            float cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
            return (origin + new Vector2(p.x * cos - p.y * sin, p.x * sin + p.y * cos) * scale) * unit;
        }

        private void Trace(Vector2[] points)
        {
            painter.BeginPath();
            painter.MoveTo(Map(points[0]));
            for (int i = 1; i < points.Length; i++) painter.LineTo(Map(points[i]));
            painter.ClosePath();
        }

        public void Polygon(Color color, params Vector2[] points)
        {
            painter.fillColor = color;
            Trace(points);
            painter.Fill();
        }

        public void Outline(Color color, float width, params Vector2[] points)
        {
            painter.strokeColor = color;
            painter.lineWidth = width * unit;
            painter.lineJoin = LineJoin.Round;
            Trace(points);
            painter.Stroke();
        }

        public void Ellipse(Color color, Vector2 center, float rx, float ry)
        {
            var points = new Vector2[28];
            for (int i = 0; i < points.Length; i++)
            {
                float a = i * Mathf.PI * 2f / points.Length;
                points[i] = center + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry);
            }
            Polygon(color, points);
        }

        public void RoundRect(Color color, Rect rect, float radius)
        {
            const int perCorner = 6;
            var points = new Vector2[perCorner * 4];
            for (int corner = 0; corner < 4; corner++)
            {
                var c = new Vector2(corner is 0 or 3 ? rect.xMax - radius : rect.xMin + radius, corner < 2 ? rect.yMax - radius : rect.yMin + radius);
                for (int i = 0; i < perCorner; i++)
                {
                    float a = (corner + i / (perCorner - 1f)) * Mathf.PI * .5f;
                    points[corner * perCorner + i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                }
            }
            Polygon(color, points);
        }

        /// <summary>둥근 몸통과 머리 — 발이 원점.</summary>
        public void Body(Color body, Color head)
        {
            RoundRect(body, new Rect(-32, -88, 64, 94), 30);
            Ellipse(head, new Vector2(0, -116), 42, 42);
        }
    }
}
