using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 이기는 법을 글 없이 보여 주는 짧은 반복 그림. 종목별 그림은 <see cref="WinDemoDrawings"/>에 있고,
    /// 없는 종목은 자리를 비운다. 640×470 칸에 그려 요소 크기에 맞춘다.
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
            style.overflow = Overflow.Hidden;
            style.display = DisplayStyle.None;
            generateVisualContent += Paint;
            repaint = schedule.Execute(MarkDirtyRepaint).Every(16);
            repaint.Pause();
        }

        public static bool Has(int gameModeId, int mapId) => WinDemoDrawings.For(gameModeId, mapId) != null;

        public void Show(int gameModeId, int mapId)
        {
            draw = WinDemoDrawings.For(gameModeId, mapId);
            style.display = draw != null ? DisplayStyle.Flex : DisplayStyle.None;
            startedAt = Time.realtimeSinceStartup;
            if (draw != null) repaint.Resume();
            else repaint.Pause();
        }

        private void Paint(MeshGenerationContext context)
        {
            float scale = Mathf.Min(contentRect.width / DesignWidth, contentRect.height / DesignHeight);
            if (draw == null || !(scale > 0f)) return;
            draw(new WinDemoPen(context.painter2D, scale), Mathf.Repeat(Time.realtimeSinceStartup - startedAt, LoopSeconds) / LoopSeconds);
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

        /// <summary>이어진 선. 끝과 끝을 잇지 않는다.</summary>
        public void Line(Color color, float width, params Vector2[] points)
        {
            painter.strokeColor = color;
            painter.lineWidth = width * unit * scale;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            painter.BeginPath();
            painter.MoveTo(Map(points[0]));
            for (int i = 1; i < points.Length; i++) painter.LineTo(Map(points[i]));
            painter.Stroke();
        }

        public void Box(Color color, Rect rect)
            => Polygon(color, new Vector2(rect.xMin, rect.yMin), new Vector2(rect.xMax, rect.yMin), new Vector2(rect.xMax, rect.yMax), new Vector2(rect.xMin, rect.yMax));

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
