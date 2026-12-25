using System;
using System.Collections.Generic;

namespace LOP.MapTools
{
    /// <summary>
    /// 광산 그랑프리 코스의 모양 — 확정 웹 시안 <c>league-of-physical/docs/mockups/flappy-mine/core.js</c>의 식을 그대로 옮긴 것이다.
    ///
    /// <para><b>시안과 다른 점 하나</b>: 게임의 새는 몸통 원 위에 기수 머리 원이 더 있어 <see cref="HeadRoom"/>만큼 키가 크다.
    /// 그래서 <b>위에서 막는 것은 전부 그만큼 올렸다</b>(천장·위 파이프·위 바퀴·매달린 바구니·승강기 칸의 아랫면).
    /// 아래에서 막는 것은 그대로라, 발밑 높이로 보면 시안과 똑같은 길이다 — 시안에서 맞춘 난이도가 그대로 옮겨진다.</para>
    ///
    /// <para>박자는 통과 검사가 전부 훑을 수 있게 틱(0.02초)의 배수로 다듬었다(spec §4 표).</para>
    /// </summary>
    public static class GrandPrixCourse
    {
        public const float Length = 534f;
        /// <summary>기수 머리가 몸통 원 위로 더 나온 높이(m) — 머리 중심 0.70 + 반지름 0.31 − 몸 반지름 0.45.</summary>
        public const float HeadRoom = 0.56f;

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
            349, -4.2, 364, -4.2, 372, -7.4, 427, -7.4, 433, -4.5, 446, -5, 454, -5.2, 508, -5.2, 518, -6, 640, -6,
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
            double y = Mid(x) + Curve(UpPoints, x, ease: false) + HeadRoom;
            if (x > 509) { y += Math.Min(30, (x - 509) * 6); }
            double over = Rail(x) + 6.9 + HeadRoom + 1.5 * Smooth((x - 233) / 6) * (1 - Smooth((x - 256) / 8));
            y += (over - y) * NearRail(x);
            double closed = Shut(RoofClosed, x);
            return y + (Rail(x) + 3.2 - y) * closed;
        }

        public static double Floor(double x)
        {
            double y = Mid(x) + Curve(DownPoints, x, ease: false);
            //  레일 아래로 지나는 길은 레일이 "위에서 막는 것"이라, 올릴 수 없는 대신 바닥을 내린다.
            y += (Rail(x) - 4.75 - HeadRoom - y) * NearRail(x);
            double closed = Shut(BedClosed, x);
            return y + (Rail(x) - 0.55 - y) * closed;
        }

        /// <summary>카메라가 볼 높이 — 열차 구간에서는 레일을 따라간다.</summary>
        public static double CameraY(double x)
        {
            double n = NearRail(x);
            return Mid(x) * (1 - n) + (Rail(x) + 1.1) * n + HeadRoom * 0.5;
        }

        /// <summary>카메라가 더 물러나는 거리(m) — 큰 기계가 한눈에 들어오게.</summary>
        public static double CameraExtra(double x)
        {
            double digger = Smooth((x - 293) / 9) * (1 - Smooth((x - 342) / 9));
            double lift = Smooth((x - 370) / 8) * (1 - Smooth((x - 420) / 8));
            return 6.3 * digger + 3.3 * lift;
        }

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
                list.Add(new Pipe(PipeRows[i], y - half, y + half + HeadRoom));
            }
            foreach (Pad p in Pads())
            {
                list.Add(new Pipe(p.X0 + 3.6, double.NaN, p.Top + 3.8 + HeadRoom));
                list.Add(new Pipe(p.X1 - 0.6, double.NaN, p.Top + 3.6 + HeadRoom));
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

        // ── 초대형 굴착기 ──
        public const float BitePeriod = 4f, BiteReach = 2f, DiggerHub = 6.5f, DiggerArm = 8f, DiggerTooth = 1.4f, JawHub = 1.5f, JawArm = 1.9f, JawTooth = 0.7f;
        public const float JawPostHalf = 1.2f;
        public const int DiggerTeeth = 7, JawTeeth = 6;
        /// <summary>이빨 한 칸이 지나가는 데 1초(큰 바퀴)·0.8초(맞은편 바퀴).</summary>
        public const float DiggerDegPerSecond = 360f / DiggerTeeth, JawDegPerSecond = 360f / JawTeeth / 0.8f;
        /// <summary>멈칫 0.9초 → 1.1초 만에 확 → 멈칫 → 확.</summary>
        public static readonly (float t, float y)[] BiteKeys = { (0, BiteReach), (0.9f, BiteReach), (2, -BiteReach), (2.9f, -BiteReach), (4, BiteReach) };
        private const double DiggerGapHalf = 2.6;

        public readonly struct Wheel
        {
            public readonly float X, Y; public readonly bool FromAbove;
            public Wheel(double x, double y, bool fromAbove) { X = (float)x; Y = (float)y; FromAbove = fromAbove; }
        }

        public readonly struct Digger
        {
            /// <summary>덮치기 0일 때의 큰 바퀴와 맞은편 작은 바퀴 셋. 통째로 같이 오르내린다.</summary>
            public readonly Wheel Main; public readonly Wheel[] Jaws;
            public Digger(Wheel main, Wheel[] jaws) { Main = main; Jaws = jaws; }
        }

        public static List<Digger> Diggers()
        {
            var list = new List<Digger>();
            foreach (var (x, side) in new[] { (314.0, 1), (335.5, -1) })
            {
                double At(int s, double arm, double tooth, double lift) => Mid(x) + s * (DiggerGapHalf + arm + tooth - lift) + (s > 0 ? HeadRoom : 0);
                var jaws = new Wheel[3];
                for (int k = 0; k < 3; k++)
                {
                    double dx = (k - 1) * 5;
                    jaws[k] = new Wheel(x + dx, At(-side, JawArm, JawTooth, Math.Abs(dx) * 0.5), side < 0);
                }
                list.Add(new Digger(new Wheel(x, At(side, DiggerArm, DiggerTooth, 0), side > 0), jaws));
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

        /// <summary>칸의 윗면·아랫면(칸 가운데 기준). 아랫면을 머리만큼 올려, 아래로 지나는 길이 시안과 같다.</summary>
        public const float SlabTop = 1.15f, SlabBottom = -1.15f + HeadRoom;
        public const int SlabCount = 7;
        /// <summary>움직임 0일 때 k번째 칸의 높이.</summary>
        public static double SlabY(Shaft s, int k) => Mid(s.X) - 13 + (k - 1) * s.Spacing;

        // ── 광차 비탈 ──
        public const float TubSpeed = -3.5f, TubGap = 10.5f, TubRadius = 1.35f, TubStartX = 446f;
        public const int TubCount = 6;
        public const float TubLoop = TubGap * TubCount;
        //  (매달린 바구니인가, 통로 가운데로 내민 정도)
        private static readonly (bool hanging, double reach)[] TubPattern = { (false, 1.1), (true, 1.4), (false, 0.5), (true, 1.1), (true, 0.6), (false, 1.4) };
        private const double DropFrom = 472, DropTo = 478;   // 급강하 — 이 사이에서는 광차가 바위 속으로 들어간다

        //  시안 그대로면 초당 3.3번으로는 "바구니 밑 → 광차 위"로 못 올라오는 출발 박자가 있다(통과 검사 12-26). 전체를 0.65배로 줄이고,
        //  가장 가파른 첫 오르막에서는 0.8 m 더 물린다.
        private const double TubReachScale = 0.65, TubSteepCut = 0.8;
        public static bool TubHangs(int i) => TubPattern[i].hanging;

        /// <summary>i번째 광차의 끝 원(통로 쪽) 가운데 높이.</summary>
        public static double TubY(int i, double x)
        {
            double sink = 9 * Smooth((x - DropFrom + 4.5) / 4) * (1 - Smooth((x - DropTo - 0.5) / 4)) + 9 * (1 - Smooth((x - 454) / 6)) + 9 * Smooth((x - 500) / 6);
            var (hanging, reach) = TubPattern[i];
            reach = reach * TubReachScale - TubSteepCut * (1 - Smooth((x - 468) / 8));
            return hanging ? Mid(x) - reach + TubRadius + HeadRoom + sink : Mid(x) + reach - TubRadius - sink;
        }

        // ── 식 ──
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

        private static double Smooth(double u)
        {
            u = Math.Max(0, Math.Min(1, u));
            return u * u * (3 - 2 * u);
        }

        private static double Shut(double[] z, double x)
            => x <= z[0] || x >= z[3] ? 0 : x < z[1] ? (x - z[0]) / (z[1] - z[0]) : x <= z[2] ? 1 : (z[3] - x) / (z[3] - z[2]);
    }
}
