using System;
using System.Collections.Generic;

namespace LOP.MapTools
{
    /// <summary>
    /// 광산 그랑프리 코스의 모양 — 확정 웹 시안 <c>league-of-physical/docs/mockups/flappy-mine/core.js</c>의 식을 그대로 옮긴 것이다.
    ///
    /// <para>박자는 통과 검사가 전부 훑을 수 있게 틱(0.02초)의 배수로 다듬었다(spec §4 표).</para>
    /// </summary>
    public static class GrandPrixCourse
    {
        public const float Length = 534f;

        // ── 구간 ──
        public readonly struct Section
        {
            public readonly float X; public readonly string Name; public readonly int Act;
            public Section(float x, string name, int act) { X = x; Name = name; Act = act; }
        }

        public static readonly Section[] Sections =
        {
            new Section(0, "출발식", 1), new Section(27, "꺼지는 채굴장", 1), new Section(78, "낙석 지대", 1), new Section(122, "지하역", 1),
            new Section(150, "폭주 열차", 2), new Section(236, "열차 대낙하", 2), new Section(282, "지하 대공동", 2), new Section(300, "초대형 굴착기", 2),
            new Section(345, "깊은 갱", 3), new Section(374, "추락 승강기", 3), new Section(426, "절벽 급강하", 3), new Section(450, "광차 비탈", 3),
            new Section(512, "지상 결승", 3),
        };

        // ── 통로 ──
        private static readonly double[] MidPoints =
        {
            -60, 0, 27, 0, 76, -22, 122, -24, 236, -24, 258, -37, 282, -31, 299, -31, 314, -36, 335.5, -27, 364, -53, 433, -53, 448, -67, 453, -67, 600, -67,
        };
        private static readonly double[] HillPoints = { 446, -67, 454, -67, 472, -54, 478, -62, 511, -43, 640, -43 };
        private static readonly double[] UpPoints =
        {
            -60, 8, 24, 8, 30, 7.4, 78, 7.4, 82, 7.2, 118, 7.2, 123, 4.4, 145, 4.4, 148, 6, 300, 6, 304, 7, 307, 11, 322, 11, 327, 8, 341, 8, 349, 4.2,
            364, 4.2, 372, 7.4, 427, 7.4, 433, 5, 436, 6, 446, 6, 454, 5.2, 506, 5.2, 512, 8, 640, 8,
        };
        private static readonly double[] DownPoints =
        {
            -60, -5, 22, -5, 27, -9, 74, -9, 80, -7.4, 120, -7.4, 124, -3, 146, -3, 146.6, -6, 284, -6, 300, -6, 305, -7, 321, -8, 326, -11, 341, -11,
            349, -4.2, 364, -4.2, 372, -7.4, 427, -7.4, 433, -4.5, 446, -5, 454, -3.3, 508, -3.3, 518, -6, 640, -6,
        };
        private static readonly double[] RailPoints =
        {
            -60, -31.4, 142, -31.4, 160, -25.6, 171, -23, 182, -26.4, 193, -23, 204, -26.4, 215, -23, 226, -26.4, 238, -24.6, 258, -38.4, 280, -32.6,
            286, -33.4, 300, -46, 420, -74, 700, -74,
        };
        //  기차가 꽉 채우는 자리: 위로는 못 지나가는 곳(천장이 지붕까지 내려옴), 아래로는 못 지나가는 곳(바닥이 레일까지 올라옴).
        private static readonly double[] RoofClosed = { 185.5, 189, 197, 199 };
        private static readonly double[] BedClosed = { 219.5, 223, 231, 233 };

        /// <summary>통로 가운데 높이(시안의 몸통 원 기준).</summary>
        public static double Mid(double x) => x < 448 ? Curve(MidPoints, x, ease: true) : HillMid(x);

        /// <summary>열차 레일 높이.</summary>
        public static double Rail(double x) => Curve(RailPoints, x, ease: true);

        public static double Ceil(double x)
        {
            double y = OpenCeil(x);
            foreach (Mouth m in Mouths) { if (m.Up && m.Covers(x)) { y = Lower(y, m.Rock(x), MouthBlend); } }
            return y;
        }

        public static double Floor(double x)
        {
            double y = OpenFloor(x);
            //  언덕 하나를 두 입구가 나눠 덮는다. 만나는 점에서 두 번 섞이면 턱이 솟으므로 높은 쪽 하나만 섞는다.
            double rock = double.NegativeInfinity;
            foreach (Mouth m in Mouths) { if (m.Up == false && m.Covers(x)) { rock = Math.Max(rock, m.Rock(x)); } }
            return double.IsNegativeInfinity(rock) ? y : -Lower(-y, -rock, MouthBlend);
        }

        //  갱도 입구의 바위를 붙이기 전 통로 선.
        private static double OpenCeil(double x)
        {
            double y = Mid(x) + Curve(UpPoints, x, ease: false);
            //  광차 비탈: 첫 오르막은 광차와 바구니가 잇달아 오므로 조금 높이고, 마지막 오르막은 바구니 밑 틈이 파이프만큼 좁게 낮춘다.
            y += 0.7 * Smooth((x - 459) / 4) * (1 - Smooth((x - 473) / 3));
            y -= 1.3 * Smooth((x - 487) / 4) * (1 - Smooth((x - 499.5) / 4));
            if (x > 509) { y += Math.Min(30, (x - 509) * 6); }
            double over = Rail(x) + 6.9 + 1.5 * Smooth((x - 233) / 6) * (1 - Smooth((x - 256) / 8));
            y += (over - y) * NearRail(x);
            double closed = Shut(RoofClosed, x);
            return y + (Rail(x) + 3.2 - y) * closed;
        }

        private static double OpenFloor(double x)
        {
            //  마지막 입구는 비탈을 평평하게 파고들어 간다. 바위를 솟게 하면 그 위로 바구니가 지날 때 틈이 없다.
            double y = Mid(x) + Curve(DownPoints, x, ease: false);
            y += (Rail(x) - 4.75 - y) * NearRail(x);
            if (x > CutFrom && x < CutTo) { y = Lower(y, CutY, CutBlend); }
            double closed = Shut(BedClosed, x);
            return y + (Rail(x) - 0.55 - y) * closed;
        }

        /// <summary>카메라가 볼 높이 — 열차 구간에서는 레일을 따라간다.</summary>
        public static double CameraY(double x)
        {
            double n = NearRail(x);
            //  광차 비탈: 오르막이라 앞쪽 천장이 화면 위로 벗어난다 — 조금 앞을 봐서 내려오는 바구니가 미리 보이게 한다.
            //  선수가 화면 밖으로 밀리지 않게 3 m까지만 옮긴다.
            double ahead = 3 * Math.Tanh((Mid(x + 7) - Mid(x)) / 3) * NearHill(x);
            return Mid(x) * (1 - n) + (Rail(x) + 1.1) * n + ahead;
        }

        /// <summary>카메라가 더 물러나는 거리(m) — 큰 기계가 한눈에 들어오게.</summary>
        public static double CameraExtra(double x)
        {
            double digger = Smooth((x - 293) / 9) * (1 - Smooth((x - 342) / 9));
            double lift = Smooth((x - 370) / 8) * (1 - Smooth((x - 420) / 8));
            return 6.3 * digger + 3.3 * lift + 6.3 * NearHill(x);
        }

        private static double NearHill(double x) => Smooth((x - 446) / 8) * (1 - Smooth((x - 496) / 10));

        /// <summary>열차 레일이 통로 안에 드러나는 정도(0~1).</summary>
        public static double NearRail(double x) => x < 150 || x > 288 ? 0 : x < 156 ? (x - 150) / 6 : x < 280 ? 1 : (288 - x) / 8;

        // ── 파이프 ──
        //  테와 몸통의 폭이 같다 — 테만 넓으면 위 파이프에 턱이 생겨, 거기 앉은 새가 앞은 파이프·아래는 턱에 막혀 영영 갇힌다(12-26 실제 판).
        public const float PipeHalf = 1.1f;

        /// <summary>구리 파이프 관문. <see cref="Low"/>가 NaN이면 아래 파이프가 없다(발판이 대신한다).</summary>
        public readonly struct Pipe
        {
            public readonly float X, Low, High;
            public Pipe(double x, double low, double high) { X = (float)x; Low = (float)low; High = (float)high; }
            public bool HasLow => float.IsNaN(Low) == false;
        }

        //  (x, 통로 가운데에서의 높이, 시안 틈)
        private static readonly double[] PipeRows =
        {
            14, 1.8, 3.6, 19.5, -1.6, 3.6, 79.5, 0, 3.4, 126.5, -1, 3.6, 132.7, 2, 3.6, 138.9, -1, 3.6, 290, 2.1, 3.6, 296.2, -2.1, 3.6, 374, -2.4, 3.4,
            119.5, 1.5, 3.5, 352, 0, 6, 361, 0.4, 4.6, 368.5, -0.6, 4, 430, -0.8, 4.2, 440, 0, 6, 450.5, 0.6, 4.3, 517, -1, 3.7, 524, 1.6, 3.7,
        };

        public static List<Pipe> Pipes()
        {
            var list = new List<Pipe>();
            for (int i = 0; i < PipeRows.Length; i += 3)
            {
                double y = Mid(PipeRows[i]) + PipeRows[i + 1], half = PipeRows[i + 2] / 2;
                list.Add(new Pipe(PipeRows[i], y - half, y + half));
            }
            foreach (Pad p in Pads())
            {
                list.Add(new Pipe(p.X0 + 3.6, double.NaN, p.Top + 3.8));
                list.Add(new Pipe(p.X1 - 0.6, double.NaN, p.Top + 3.6));
            }
            list.Sort((a, b) => a.X.CompareTo(b.X));
            return list;
        }

        // ── 꺼지는 발판 ──
        public const float PadPeriod = 8f, PadDrop = 6.5f;
        /// <summary>(박자 안 시각, 높이): 1초 만에 꺼지고 잠시 머물다 천천히 되돌아온다.</summary>
        public static readonly (float t, float y)[] PadKeys = { (0, 0), (1, -PadDrop), (4.2f, -PadDrop), (7, 0), (8, 0) };

        public readonly struct Pad
        {
            public readonly float X0, X1, Top, Phase;
            public Pad(double x0, double x1, double top, double phase) { X0 = (float)x0; X1 = (float)x1; Top = (float)top; Phase = (float)phase; }
        }

        public static List<Pad> Pads()
        {
            var list = new List<Pad>();
            for (int i = 0; i < 5; i++)
            {
                double x0 = 29 + i * 9, x1 = 37.4 + i * 9;
                list.Add(new Pad(x0, x1, Mid((x0 + x1) / 2) - 1.6, -1.1 * i));
            }
            return list;
        }

        // ── 낙석 ──
        public const float RockWarnSeconds = 0.8f;

        public readonly struct Chute
        {
            public readonly float X, Radius, Speed, Period, FallAt;
            /// <param name="fallAt">박자 안에서 떨어지기 시작하는 시각(초).</param>
            public Chute(double x, double r, double v, double period, double fallAt) { X = (float)x; Radius = (float)r; Speed = (float)v; Period = (float)period; FallAt = (float)fallAt; }
        }

        public static readonly Chute[] Chutes =
        {
            new Chute(85.5, 0.7, 9, 2.2, 0.8), new Chute(91, 0.7, 9, 2.2, 1.5), new Chute(96.5, 1.7, 5.7, 3.3, 2.2),
            new Chute(102.5, 0.7, 9, 2.2, 1.2), new Chute(107.5, 0.7, 9, 2.2, 1.9), new Chute(113.5, 1.7, 5.7, 3.3, 3.0),
        };

        // ── 폭주 열차 ──
        public const float TrainSpeed = 9f, TrainGapSeconds = 3f, LocoLength = 4.2f, LocoHeight = 2.9f, CarLength = 3f, CarHeight = 2.3f, CarLink = 0.3f;
        public const int CarsPerTrain = 3, TrainCount = 6;
        /// <summary>열차가 되풀이하는 구간. 양 끝은 바위 속이다. 길이 = 열차 간격(27 m) × 6.</summary>
        public const float TrainStartX = 135f, TrainLoop = TrainSpeed * TrainGapSeconds * TrainCount;
        public const float WindFromX = 150f, WindToX = 290f;

        /// <summary>0초에 칸 가운데가 있는 x(되풀이 구간으로 접기 전). <paramref name="car"/> 0 = 기관차.</summary>
        public static double TrainCenterAtZero(int train, int car)
        {
            double head = -TrainSpeed * TrainGapSeconds * train;
            return car == 0 ? head - LocoLength / 2.0 : head - LocoLength - CarLink - (car - 1) * (CarLength + CarLink) - CarLength / 2.0;
        }

        // ── 초대형 굴착기(원뿔 드릴) ──
        public const float BitePeriod = 4f, BiteReach = 2f;
        /// <summary>멈칫 0.9초 → 1.1초 만에 확 → 멈칫 → 확.</summary>
        public static readonly (float t, float y)[] BiteKeys = { (0, BiteReach), (0.9f, BiteReach), (2, -BiteReach), (2.9f, -BiteReach), (4, BiteReach) };
        /// <summary>덮치기 0일 때 통로 가운데에서 드릴 끝까지. 웹에서 해 보고 고른 "보통 드릴"이다 — 0.3 m만 바꿔도 통과율이 20~30%p 움직인다.</summary>
        public const float DrillGapHalf = 2f;

        /// <summary>드릴의 옆모습: 둥근 끝(반지름) → 비스듬히 넓어짐(끝에서 Length, 반폭 Half) → 몸통(반폭 Body).</summary>
        public readonly struct DrillSize
        {
            public readonly float Tip, Length, Half, Body;
            public DrillSize(float tip, float length, float half, float body) { Tip = tip; Length = length; Half = half; Body = body; }
        }

        public static readonly DrillSize BigDrill = new DrillSize(1f, 6.9f, 5.6f, 6.3f), SmallDrill = new DrillSize(0.6f, 4f, 2.1f, 2.35f);

        public readonly struct Drill
        {
            /// <summary>덮치기 0일 때 드릴 끝의 자리.</summary>
            public readonly float X, Y; public readonly bool FromAbove;
            public Drill(double x, double y, bool fromAbove) { X = (float)x; Y = (float)y; FromAbove = fromAbove; }
        }

        public readonly struct Digger
        {
            /// <summary>큰 드릴과 맞은편 작은 드릴 셋. 통째로 같이 오르내린다.</summary>
            public readonly Drill Main; public readonly Drill[] Jaws;
            public Digger(Drill main, Drill[] jaws) { Main = main; Jaws = jaws; }
        }

        public static List<Digger> Diggers()
        {
            var list = new List<Digger>();
            foreach (var (x, side) in new[] { (314.0, 1), (335.5, -1) })
            {
                var jaws = new Drill[3];
                for (int k = 0; k < 3; k++)
                {
                    double dx = (k - 1) * 5;
                    jaws[k] = new Drill(x + dx, Mid(x) - side * (DrillGapHalf - Math.Abs(dx) * 0.5), side < 0);
                }
                list.Add(new Digger(new Drill(x, Mid(x) + side * DrillGapHalf, side > 0), jaws));
            }
            return list;
        }

        // ── 추락 승강기 ──
        public readonly struct Shaft
        {
            public readonly float X, HalfWidth, Spacing, Period, Rest, PhaseSeconds; public readonly bool Up;
            public Shaft(double x, bool up, double halfWidth, double spacing, double period, double rest, double startFraction)
            {
                X = (float)x; Up = up; HalfWidth = (float)halfWidth; Spacing = (float)spacing; Period = (float)period; Rest = (float)rest;
                PhaseSeconds = (float)(startFraction * period);
            }
            /// <summary>멈칫했다가 한 칸을 확 움직인다. 박자가 끝나면 칸들이 한 칸씩 밀려 처음 모양과 같아진다.</summary>
            public (float t, float y)[] Keys => new[] { (0f, 0f), (Rest * Period, 0f), (Period, Up ? Spacing : -Spacing) };
        }

        public static readonly Shaft[] Shafts =
        {
            new Shaft(383, true, 2.6, 7.4, 1.32, 0.25, 0), new Shaft(392.4, false, 1.9, 8.4, 1.76, 0.15, 2 / 8.4),
            new Shaft(401.8, true, 2.6, 7.4, 1.32, 0.25, 4 / 7.4), new Shaft(411.2, false, 1.9, 8.4, 1.76, 0.15, 1 / 8.4),
            new Shaft(420.3, true, 2.6, 7.4, 1.32, 0.25, 3 / 7.4),
        };

        /// <summary>칸의 윗면·아랫면(칸 가운데 기준).</summary>
        public const float SlabTop = 1.15f, SlabBottom = -1.15f;
        public const int SlabCount = 7;
        /// <summary>움직임 0일 때 k번째 칸의 높이.</summary>
        public static double SlabY(Shaft s, int k) => Mid(s.X) - 13 + (k - 1) * s.Spacing;

        // ── 광차 비탈 ──
        //  바닥의 광차는 열차 칸과 같은 것이 같은 레일 위를 구르고, 바구니는 천장 아래 줄에 걸린 두 바퀴 도르래에 매달려 간다.
        public const float TubSpeed = -5f, TubGap = 10.5f, TubStartX = 449f;
        public const int TubCount = 6;
        public const float TubLoop = TubGap * TubCount;
        private static readonly bool[] TubPattern = { false, true, false, true, true, false };
        public static bool TubHangs(int i) => TubPattern[i];

        /// <summary>광차의 앞뒤 바퀴 · 도르래의 앞뒤 바퀴가 가운데에서 떨어진 거리(m).</summary>
        public const float CarAxle = 0.71f, TrolleyAxle = 0.52f;
        /// <summary>도르래 회전 핀이 줄에서 올라간 높이, 핀에서 바구니 가운데까지의 길이(m).</summary>
        public const float TrolleyPin = 0.36f, BasketDrop = 2.08f;
        //  급한 내리막에서는 광차와 바구니를 못 피한다(1~2초 앞서 자리를 잡아야 했다). 그래서 레일은 언덕 속을, 줄은 천장 바위 속을 지나고,
        //  드나드는 자리마다 통나무로 받친 갱도 입구가 있다. 입구의 바위는 통로 선 자체라 부딪히는 면과 그림이 같다.
        /// <summary>갱도 입구 하나.</summary>
        public readonly struct Mouth
        {
            /// <summary>입구 면의 x와, 들보 윗면·기둥 발의 높이.</summary>
            public readonly float Face, Top, Foot;
            /// <summary>입구가 열린 쪽(-1 왼쪽, +1 오른쪽). 천장에 달렸으면 <see cref="Up"/>.</summary>
            public readonly int Opens;
            public readonly bool Up;
            /// <summary>나오는 입구의 경고등이 미리 깜박이기 시작하는 거리(m). 들어가는 입구는 0.</summary>
            public readonly float Lead;
            private readonly double[] rock;

            public Mouth(float face, int opens, bool up, float top, float foot, float lead, params double[] rock)
            {
                Face = face; Opens = opens; Up = up; Top = top; Foot = foot; Lead = lead; this.rock = rock;
            }

            /// <summary>경고등이 붙은 기둥 위의 높이.</summary>
            public float LampY => Foot + (Top - Foot) * 0.6f;

            public bool Covers(double x) => rock.Length > 0 && x >= rock[0] - 1e-3 && x <= rock[rock.Length - 2] + 1e-3;
            /// <summary>입구를 덮은 바위의 통로 쪽 높이(<see cref="Covers"/>인 x에서만).</summary>
            public double Rock(double x) => Smoothed(rock, x);
        }

        //  입구의 바위가 원래 바위와 만나는 골을 둥글게 잇는 폭(m).
        private const double MouthBlend = 1.4;
        private const double CutFrom = 495, CutTo = 505, CutY = -52.5, CutBlend = 2;

        public static readonly Mouth[] Mouths =
        {
            new Mouth(459.2f, 1, false, -63.3f, -67f, 0f, 450.8, -72.5, 452.6, -69.8, 454.6, -67.2, 456.6, -64.9, 458, -63.6, 459.2, -63.3),
            new Mouth(466.3f, -1, false, -58.5f, -61.75f, 13f, 466.3, -58.5, 467.6, -58.35, 469, -58, 470.2, -57.65, 471, -57.55, 472, -57.55),
            new Mouth(477.9f, 1, false, -61.75f, -64.8f, 0f, 472, -57.55, 472.8, -57.75, 474, -58.7, 475.2, -60, 476.3, -61.1, 477.1, -61.6, 477.9, -61.75),
            new Mouth(505f, -1, false, -49.6f, -52.5f, 8f),
            new Mouth(463.5f, 1, true, -54.25f, -57.9f, 0f, 455.5, -57.9, 463.5, -57.9),
            new Mouth(472f, -1, true, -48.7f, -52.65f, 8f, 472, -52.65, 477, -52.65),
            new Mouth(485.7f, 1, true, -51.8f, -55.45f, 0f, 474, -44, 477, -53.6, 479, -55.3, 481, -55.45, 485.7, -55.45),
            new Mouth(504.3f, -1, true, -41.4f, -45.15f, 8f, 504.3, -45.15, 505.6, -44.85, 507, -43.9, 508.2, -42.4, 509, -40, 509.6, -35, 510.2, -29, 510.6, -24),
        };

        private static readonly double[] HillRail = { 440, -30, 465.7, -61.45, 467.3, -61.55, 473, -64.4, 479.4, -64.4, 481, -50, 500, -30, 640, -30 };
        private static readonly double[] HillCable = { 440, -40, 457, -40, 461, -54.3, 463.6, -54.3, 468, -59, 470.5, -65, 473.3, -46, 476, -44, 479, -51.9, 486.6, -51.9, 491, -55.5, 495, -65, 640, -90 };
        private const double RailTop = 0.12, CableGap = 0.85;

        //  입구로 들어간 뒤에는 점점 깊이 숨는다 — 되돌아가는 순간이 바위에 가린다.
        private static double Sink(double past) => past > 0 ? past * past * 0.6 : 0;

        /// <summary>광차가 구르는 레일 윗면.</summary>
        public static double TubRail(double x)
            => x >= CutTo ? CutY + RailTop : Lower(OpenFloor(x) + RailTop - Sink(459.2 - x), Curve(HillRail, x, ease: false), 0.5);

        /// <summary>바구니 도르래가 구르는 줄.</summary>
        public static double Cable(double x)
        {
            //  나오는 입구에서는 줄이 천장 쪽으로 조금 붙어, 가운데까지 들어간 바구니는 밑이 바위에 가린다.
            double near = 0.4 * (Smooth((x - 500.5) / 3) + Smooth((x - 468.5) / 3) * (1 - Smooth((x - 474) / 2)));
            return -Lower(-(OpenCeil(x) - CableGap + near + Sink(x - 504.6)), -Curve(HillCable, x, ease: false), 1.6);
        }

        /// <summary>i번째 길의 높이: 광차는 레일 윗면, 바구니는 바구니 가운데.</summary>
        public static double TubY(int i, double x) => TubHangs(i) ? BasketY(x) : TubRail(x);

        //  두 바퀴가 줄에 얹힌 막대의 핀에서 곧장 아래로 매달린다. 막대가 기울면 핀이 옆으로 밀리므로, 핀이 x에 오는 막대 자리를 되풀이해 맞춘다.
        private static double BasketY(double x)
        {
            double at = x, tilt = 0;
            for (int n = 0; n < 4; n++)
            {
                tilt = Math.Atan((Cable(at + TrolleyAxle) - Cable(at - TrolleyAxle)) / (2 * TrolleyAxle));
                at = x + TrolleyPin * Math.Sin(tilt);
            }
            return (Cable(at + TrolleyAxle) + Cable(at - TrolleyAxle)) / 2 + TrolleyPin * Math.Cos(tilt) - BasketDrop;
        }

        // ── 식 ──
        /// <summary>둘 중 낮은 쪽. 만나는 자리는 폭 <paramref name="round"/>만큼 둥글게 잇는다.</summary>
        private static double Lower(double a, double b, double round)
        {
            double h = Math.Max(round - Math.Abs(a - b), 0) / round;
            return Math.Min(a, b) - h * h * round / 4;
        }

        private static double HillMid(double x)
        {
            //  꺾은선을 0.4 m 간격 아홉 점의 평균으로 살짝 둥글린다(시안과 같은 격자 0.1 m).
            double u = Math.Min(1999.99, (x - 446) * 10);
            int n = (int)Math.Floor(u);
            return HillAverage(n) + (HillAverage(n + 1) - HillAverage(n)) * (u - n);
        }

        private static double HillAverage(int i)
        {
            double y = 0;
            for (int k = -4; k < 5; k++) { y += Curve(HillPoints, 446 + i * 0.1 + k * 0.4, ease: false); }
            return y / 9;
        }

        private static double Curve(double[] p, double x, bool ease)
        {
            int i = 2;
            while (i < p.Length - 2 && p[i] < x) { i += 2; }
            double u = Math.Max(0, Math.Min(1, (x - p[i - 2]) / (p[i] - p[i - 2])));
            return p[i - 1] + (p[i + 1] - p[i - 1]) * (ease ? Smooth(u) : u);
        }

        //  꺾은선을 1.6 m 폭으로 둥글린다. 양 끝은 그대로 둔다 — 입구 면은 곧게 선다.
        private static double Smoothed(double[] p, double x)
        {
            double w = Math.Min(0.8, Math.Min(x - p[0], p[p.Length - 2] - x)), y = 0;
            for (int k = -2; k < 3; k++) { y += Curve(p, x + k * w * 0.5, ease: false); }
            return y / 5;
        }

        private static double Smooth(double u)
        {
            u = Math.Max(0, Math.Min(1, u));
            return u * u * (3 - 2 * u);
        }

        private static double Shut(double[] z, double x)
            => x <= z[0] || x >= z[3] ? 0 : x < z[1] ? (x - z[0]) / (z[1] - z[0]) : x <= z[2] ? 1 : (z[3] - x) / (z[3] - z[2]);
    }
}
