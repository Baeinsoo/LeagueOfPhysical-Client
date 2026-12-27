using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>
    /// 대시 버튼 그림 — 둘레의 링이 두 토막이고 왼쪽이 첫 칸, 오른쪽이 둘째 칸이다. 다 찬 칸은 금색으로 굳는다.
    /// 박아서 잃은 몫은 빨갛게 남았다 사라진다. 대시 중엔 안쪽 가는 고리가 남은 시간을 보인다.
    /// 요소 크기가 버튼 지름이다(USS가 정한다). 값만 받아 그리고, 규칙은 모른다.
    /// </summary>
    [UxmlElement]
    public partial class DashRingElement : VisualElement
    {
        /// <summary>링 토막 수 = 모을 수 있는 칸 수.</summary>
        public const int Slots = 2;

        /// <summary>잃은 몫이 빨갛게 남아 있는 시간(초).</summary>
        public const float LossSeconds = 0.9f;

        //  아래 길이는 모두 지름 284px 기준이고, 실제 크기에 맞춰 함께 늘고 준다.
        private const float DesignRadius = 142f;
        private const float RingRadius = 121f, RingWidth = 28f, FaceRadius = 96f, TimerRadius = 84f, TimerWidth = 10f;
        private const float SlotGapDegrees = 6f;
        private const float ShakePixels = 14f;

        private static readonly Color Navy = new Color32(0x20, 0x23, 0x44, 0xff);
        private static readonly Color Track = new Color32(0x4a, 0x4f, 0x80, 0xff);
        private static readonly Color Gold = new Color32(0xff, 0xd2, 0x3f, 0xff);
        private static readonly Color CalmFill = new Color32(0xbf, 0xe9, 0xf5, 0xff);
        private static readonly Color Lost = new Color32(0xff, 0x44, 0x36, 0xff);
        private static readonly Color FaceReady = new Color32(0xff, 0x9d, 0x1f, 0xff);
        private static readonly Color FaceEmpty = new Color32(0x34, 0x39, 0x63, 0xff);
        private static readonly Color MarkEmpty = new Color32(0x76, 0x7c, 0xb0, 0xff);
        private static readonly Color DashMark = new Color32(0xff, 0x7a, 0x1a, 0xff);

        private float _charge;
        private float _dashLeft;
        private Color _diveColor = Color.clear;
        private float _lossTop;
        private float _lossLeft;

        public DashRingElement()
        {
            generateVisualContent += Draw;
        }

        /// <summary>모은 게이지(0~<see cref="Slots"/>).</summary>
        public float Charge { get => _charge; set => Change(ref _charge, value); }

        /// <summary>대시가 얼마나 남았나(1 → 0). 0이면 대시 중이 아니다.</summary>
        public float DashLeft { get => _dashLeft; set => Change(ref _dashLeft, value); }

        /// <summary>차오르는 색. 투명이면 평소 색.</summary>
        public Color DiveColor
        {
            get => _diveColor;
            set
            {
                if (_diveColor == value) return;
                _diveColor = value;
                MarkDirtyRepaint();
            }
        }

        /// <summary>박아서 <paramref name="lost"/>칸을 잃었다. 지금 게이지 바로 위의 그만큼이 빨갛게 남는다.</summary>
        public void ShowLoss(float lost)
        {
            if (lost <= 0f) return;
            _lossTop = _charge + lost;
            _lossLeft = LossSeconds;
            MarkDirtyRepaint();
        }

        /// <summary>빨간 몫을 흐리게 하고 흔든다. 화면이 매 프레임 부른다.</summary>
        public void Advance(float seconds)
        {
            if (_lossLeft <= 0f) return;
            _lossLeft = Mathf.Max(0f, _lossLeft - seconds);
            float left = _lossLeft / LossSeconds;
            style.translate = new Translate(Mathf.Sin(left * 60f) * ShakePixels * left, 0f);
            MarkDirtyRepaint();
        }

        /// <summary><paramref name="slot"/>번째 토막에서 찬 비율(0~1).</summary>
        public float Filled(int slot) => Mathf.Clamp01(_charge - slot);

        /// <summary><paramref name="slot"/>번째 토막에서 빨간 몫의 끝(0~1). <see cref="Filled"/>보다 크지 않으면 빨간 몫이 없다.</summary>
        public float LostTo(int slot) => _lossLeft > 0f ? Mathf.Clamp01(_lossTop - slot) : 0f;

        /// <summary>네모 귀퉁이를 누르면 아래 입력면이 받아 날갯짓이 되게 둥근 그림만 눌린다.</summary>
        public override bool ContainsPoint(Vector2 localPoint) => InCircle(localPoint, layout.size);

        internal static bool InCircle(Vector2 point, Vector2 size)
            => (point - size * 0.5f).magnitude <= Mathf.Min(size.x, size.y) * 0.5f;

        private void Change(ref float field, float value)
        {
            if (Mathf.Approximately(field, value)) return;
            field = value;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext ctx)
        {
            var size = contentRect.size;
            if (!(size.x > 0f) || !(size.y > 0f)) return;

            var p = ctx.painter2D;
            float k = Mathf.Min(size.x, size.y) * 0.5f / DesignRadius;
            Vector2 center = size * 0.5f;
            bool ready = _charge >= 1f;
            bool dashing = _dashLeft > 0f;

            Disc(p, center + new Vector2(0f, 14f * k), DesignRadius * k, new Color(0f, 0f, 0f, 0.3f));
            Disc(p, center, DesignRadius * k, Navy);

            p.lineCap = LineCap.Butt;
            float span = 360f / Slots - SlotGapDegrees * 2f;
            for (int i = 0; i < Slots; i++)
            {
                //  패널은 아래가 +y라 각도가 시계 방향으로 는다. 90°가 6시 — 첫 칸은 아래에서 왼쪽으로 올라간다.
                float from = 90f + 360f / Slots * i + SlotGapDegrees;
                float filled = Filled(i), lostTo = LostTo(i);
                Arc(p, center, RingRadius * k, RingWidth * k, from, span, Track);
                Arc(p, center, RingRadius * k, RingWidth * k, from, span * filled,
                    filled >= 1f ? Gold : _diveColor.a > 0f ? Opaque(_diveColor) : CalmFill);
                if (lostTo > filled)
                {
                    var red = Lost;
                    red.a = _lossLeft / LossSeconds;
                    Arc(p, center, RingRadius * k, RingWidth * k, from + span * filled, span * (lostTo - filled), red);
                }
            }

            Disc(p, center, FaceRadius * k, dashing ? Color.white : ready ? FaceReady : FaceEmpty);
            if (dashing)
            {
                Chevrons(p, center, k, DashMark);
                Arc(p, center, TimerRadius * k, TimerWidth * k, -90f, 360f * Mathf.Clamp01(_dashLeft), DashMark);
            }
            else
            {
                Chevrons(p, center - new Vector2(0f, 22f * k), 0.72f * k, ready ? Color.white : MarkEmpty);
            }
        }

        private static Color Opaque(Color c) => new Color(c.r, c.g, c.b, 1f);

        private static void Disc(Painter2D p, Vector2 center, float radius, Color color)
        {
            p.fillColor = color;
            p.BeginPath();
            p.Arc(center, radius, 0f, 360f);
            p.Fill();
        }

        private static void Arc(Painter2D p, Vector2 center, float radius, float width, float from, float degrees, Color color)
        {
            if (degrees <= 0.1f) return;
            p.strokeColor = color;
            p.lineWidth = width;
            p.BeginPath();
            p.Arc(center, radius, from, from + degrees);
            p.Stroke();
        }

        private static void Chevrons(Painter2D p, Vector2 center, float k, Color color)
        {
            p.strokeColor = color;
            p.lineWidth = 22f * k;
            p.lineJoin = LineJoin.Round;
            p.lineCap = LineCap.Round;
            for (int i = 0; i < 2; i++)
            {
                float x = center.x + (i * 44f - 46f) * k;
                p.BeginPath();
                p.MoveTo(new Vector2(x, center.y - 40f * k));
                p.LineTo(new Vector2(x + 40f * k, center.y));
                p.LineTo(new Vector2(x, center.y + 40f * k));
                p.Stroke();
            }
            p.lineCap = LineCap.Butt;
        }
    }
}
