using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 디버그 HUD의 순간 핑 그래프 — 최근 10초 핑 하나하나를 막대로, 평균 핑을 가로선으로 그린다.
    /// 평균은 튐을 감추므로, 평균은 멀쩡한데 막대가 튀면 "순간 흔들림"이다. 세로 끝은 300 ms(넘으면 잘린다).
    /// </summary>
    public class RttGraphElement : VisualElement
    {
        private const double SpanSeconds = 10;
        private const double TopMs = 300;

        private static readonly Color BarColor = new Color(0.55f, 0.85f, 0.55f);
        private static readonly Color SpikeColor = new Color(1f, 0.45f, 0.35f);
        private static readonly Color AverageColor = new Color(1f, 1f, 1f, 0.7f);

        private readonly List<(double time, double rtt)> samples = new List<(double, double)>();
        private double now;
        private double averageMs;

        public RttGraphElement()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        /// <summary>매 프레임 부른다. 표본은 같은 리스트에 다시 받아 할당이 없다.</summary>
        public void SetData(GameFramework.Netcode.RttSampleWindow window, double nowSeconds, double averageRttMs)
        {
            window.CopyTo(samples);
            now = nowSeconds;
            averageMs = averageRttMs;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext ctx)
        {
            float w = contentRect.width, h = contentRect.height;
            if (w <= 0 || h <= 0)
            {
                return;
            }
            var p = ctx.painter2D;
            float y(double ms) => h - (float)(System.Math.Min(ms, TopMs) / TopMs) * h;

            p.lineWidth = 2;
            foreach (var (time, rtt) in samples)
            {
                double age = now - time;
                if (age < 0 || age > SpanSeconds)
                {
                    continue;
                }
                float x = w - (float)(age / SpanSeconds) * w;
                double ms = rtt * 1000;
                p.strokeColor = ms > averageMs * 1.5 + 20 ? SpikeColor : BarColor;
                p.BeginPath();
                p.MoveTo(new Vector2(x, h));
                p.LineTo(new Vector2(x, y(ms)));
                p.Stroke();
            }

            p.strokeColor = AverageColor;
            p.lineWidth = 1;
            p.BeginPath();
            p.MoveTo(new Vector2(0, y(averageMs)));
            p.LineTo(new Vector2(w, y(averageMs)));
            p.Stroke();
        }
    }
}
