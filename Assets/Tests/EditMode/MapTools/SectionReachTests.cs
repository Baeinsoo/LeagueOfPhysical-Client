using System.Linq;
using NUnit.Framework;

namespace LOP.MapTools.Tests
{
    public class SectionReachTests
    {
        //  원조 물리(FlappyConfig) 그대로.
        const float Fwd = 4.5f, Flap = 10.125f, G = 33.75f, VMax = 11.25f, Dt = 0.02f;

        //  평평한 띠(발밑 y가 [lo, hi] 안이면 안 닿음)를 지나는 한 틱 — 커널 대신 쓰는 가짜.
        static System.Func<float, float, float, (bool, float)> Band(float lo, float hi)
            => (x, y, vy) => { float ny = y + vy * Dt; return (ny >= lo && ny <= hi, ny); };

        static SectionReachResult Run(float lo, float hi, int minFlapTicks)
            => SectionReach.Run(0f, 20f, Enumerable.Range(0, 20).Select(i => lo + (hi - lo) * i / 19f),
                                Fwd, Flap, G, VMax, Dt, minFlapTicks, Band(lo, hi));

        [Test]
        public void 출발_높이는_머리_꼭대기까지_통로_안에_든다()
        {
            //  통로 [0, 3], 몸 반지름 0.45, 판정 꼭대기 1.46(머리 원 꼭대기) — 머리가 천장에 묻힌 채 출발하면 쓸기가 첫 겹침을 못 본다.
            var feet = SectionReach.StartFeetHeights(0f, 3f, 1.46f).ToList();
            Assert.IsNotEmpty(feet);
            Assert.That(feet.Min(), Is.GreaterThanOrEqualTo(0f));
            Assert.That(feet.Max() + 1.46f, Is.LessThan(3f), "머리 꼭대기가 천장을 넘었다");
            Assert.That(feet.Max() + 1.46f, Is.GreaterThan(3f - 0.07f), "천장 바로 밑 출발이 빠졌다");
        }

        [Test]
        public void 날갯짓_한_번_높이보다_넓은_띠는_지나간다()
        {
            //  날갯짓 한 번에 오르내리는 높이 ≈ 1.52 m — 2 m 띠면 박자만 맞추면 된다.
            var r = Run(0f, 2f, 12);
            Assert.IsTrue(r.Passed, $"막힌 곳 x={r.BlockedX}");
        }

        [Test]
        public void 날갯짓_한_번_높이보다_좁은_띠는_막히고_막힌_x를_돌려준다()
        {
            var r = Run(0f, 1f, 12);
            Assert.IsFalse(r.Passed);
            Assert.Greater(r.BlockedX, 0f);
            Assert.Less(r.BlockedX, 20f);
        }

        [Test]
        public void 오르막은_칠_수_있는_빠르기에_따라_갈린다()
        {
            //  기울기 1.1(초당 약 5 m 오름) 오르막 띠 2.5 m: 초당 4번(12틱)이면 오르고, 초당 2.5번(20틱)이면 못 오른다.
            System.Func<float, float, float, (bool, float)> slope = (x, y, vy) =>
            {
                float nx = x + Fwd * Dt, ny = y + vy * Dt, floor = 1.1f * nx;
                return (ny >= floor && ny <= floor + 2.5f, ny);
            };
            var heights = Enumerable.Range(0, 10).Select(i => 0.25f * i).ToArray();
            Assert.IsTrue(SectionReach.Run(0f, 15f, heights, Fwd, Flap, G, VMax, Dt, 12, slope).Passed, "초당 4번으로도 못 올랐다");
            Assert.IsFalse(SectionReach.Run(0f, 15f, heights, Fwd, Flap, G, VMax, Dt, 20, slope).Passed, "초당 2.5번으로 올랐다 — 빠르기 상한이 안 먹는다");
        }

        [Test]
        public void keep이_거른_상태는_더_퍼지지_않는다()
        {
            //  띠는 넓지만 keep이 x 5 뒤로 발밑 0.5 아래만 남기면 — 날갯짓 높이보다 좁아 막힌다.
            var r = SectionReach.Run(0f, 20f, new[] { 0.2f }, Fwd, Flap, G, VMax, Dt, 12, Band(0f, 5f),
                                     keep: (x, y) => x < 5f || y < 0.5f);
            Assert.IsFalse(r.Passed);
            Assert.GreaterOrEqual(r.BlockedX, 5f);
            Assert.Less(r.BlockedX, 6.5f, "거른 뒤에도 한참 살아남았다");
        }

        //  x 5~5.5에 벽 — 100틱 주기 중 앞 60틱은 닫혀(모든 높이 막힘) 있고 뒤 40틱은 열려 있다.
        //  한 틱에 0.09 m라 x 0에서 출발하면 55~61틱째에 벽 자리를 지난다.
        static System.Func<float, float, float, (bool, float)> Door(System.Func<long> now, int closedTicks)
            => (x, y, vy) =>
            {
                float nx = x + Fwd * Dt, ny = y + vy * Dt;
                long phase = ((now() % 100) + 100) % 100;
                bool wall = nx >= 5f && x <= 5.5f && phase < closedTicks;
                return (wall == false && ny >= 0f && ny <= 5f, ny);
            };

        [Test]
        public void 움직이는_벽은_박자를_맞춰야_지나간다()
        {
            long now = -1;
            var step = Door(() => now, 60);
            SectionReachResult Go(long start) => SectionReach.Run(0f, 10f, new[] { 2f }, Fwd, Flap, G, VMax, Dt, 12, step,
                                                                   beginTick: t => now = t, startTick: start);
            Assert.IsFalse(Go(0).Passed, "0틱 출발은 55~61틱(닫힘)에 벽을 만난다");
            Assert.IsTrue(Go(10).Passed, "10틱 출발은 65~71틱(열림)에 지난다");
        }

        [Test]
        public void 열린_창이_지나는_시간보다_짧으면_어떤_박자로도_막힌다()
        {
            long now = -1;
            var step = Door(() => now, 95);   // 5틱만 열린다 — 벽(0.5 m + 앞뒤)을 지나는 데 7틱
            for (long start = 0; start < 100; start += 5)
            {
                var r = SectionReach.Run(0f, 10f, new[] { 2f }, Fwd, Flap, G, VMax, Dt, 12, step,
                                         beginTick: t => now = t, startTick: start);
                Assert.IsFalse(r.Passed, $"출발 {start}틱에 지나갔다");
            }
        }

        [Test]
        public void 틱은_한_틱에_한_번_오름차순으로_모든_상태가_같이_본다()
        {
            var ticks = new System.Collections.Generic.List<long>();
            long now = -1;
            int calls = 0;
            System.Func<float, float, float, (bool, float)> step = (x, y, vy) =>
            {
                calls++;
                Assert.AreEqual(ticks[ticks.Count - 1], now, "상태를 굴리는 동안 틱이 바뀌었다");
                return (true, y + vy * Dt);
            };
            var heights = Enumerable.Range(0, 10).Select(i => 0.5f * i).ToArray();
            SectionReach.Run(0f, 0.9f, heights, Fwd, Flap, G, VMax, Dt, 12, step,
                             beginTick: t => { now = t; ticks.Add(t); }, startTick: 40);
            Assert.AreEqual(40, ticks[0]);
            for (int i = 1; i < ticks.Count; i++) { Assert.AreEqual(ticks[i - 1] + 1, ticks[i]); }
            Assert.AreEqual(10, ticks.Count, "0.9 m ÷ 0.09 = 10틱");
            Assert.Greater(calls, ticks.Count, "상태가 여럿이면 한 틱에 여러 번 굴린다 — 틱은 한 번만 센다");
        }
        //  새의 기울기(spec 2026-12-10 §1.1)는 세로 속도를 따라가고, 세로 속도는 날갯짓 뒤 틱 수 k만으로 정해진다 —
        //  그래서 기울기도 k로 정하는 표로 충분하다(날갯짓 간격 ≥ 12틱이면 앞 기울기는 1% 남짓만 남는다).
        [Test]
        public void 기울기_표는_날갯짓에_부리를_들고_떨어지며_숙인다()
        {
            float[] tilt = SectionReach.TiltByFlapAge(Flap, G, VMax, Dt, 12);

            Assert.Greater(tilt[0], 0f, "날갯짓한 틱에 부리를 들기 시작한다");
            Assert.Less(tilt[0], 25f, "한 틱에 다 들지 않는다 — 시뮬처럼 따라간다");
            Assert.Greater(tilt[3], tilt[0], "몇 틱 더 든다");
            Assert.Less(tilt[tilt.Length - 1], -20f, "오래 떨어지면 거의 최대로 숙인다");
        }

        //  한 틱의 기울기는 시뮬처럼 "그 상태의 직전 기울기"에서 한 걸음 — 날갯짓 박자마다 직전 기울기가 다르다.
        static float NextTilt(float before, float vy) => LOP.FlappyTilt.Step(before, LOP.FlappyTilt.Target(vy, Flap, VMax), Dt);

        static System.Collections.Generic.List<(float vy, float tilt)> FirstTick(int startFlapAge)
        {
            var seen = new System.Collections.Generic.List<(float vy, float tilt)>();
            System.Func<float, float, float, float, (bool, float)> step = (x, y, vy, tilt) =>
            {
                seen.Add((vy, tilt));
                return (true, y + vy * Dt);
            };
            SectionReach.Run(0f, 0.09f, new[] { 2f }, Fwd, Flap, G, VMax, Dt, 12, step, startFlapAge: startFlapAge);
            return seen;
        }

        [Test]
        public void 한_틱은_그_상태의_직전_기울기에서_한_걸음_간다()
        {
            float[] table = SectionReach.TiltByFlapAge(Flap, G, VMax, Dt, 12);
            var seen = FirstTick(15);
            float Vy16 = Flap - G * Dt * 16;
            Assert.AreEqual(2, seen.Count, "날갯짓·안 함 둘");
            Assert.AreEqual(NextTilt(table[15], Flap), seen.Single(s => s.vy == Flap).tilt, 1e-4f, "날갯짓");
            Assert.AreEqual(NextTilt(table[15], Vy16), seen.Single(s => s.vy != Flap).tilt, 1e-4f, "안 함");
        }

        [Test]
        public void 긴_다이브_뒤_날갯짓은_숙인_기울기에서_시작한다()
        {
            //  12-13 리뷰 I-1: 날갯짓 직전 기울기를 한 값(가장 빠른 박자)으로 고정하면 다이브 뒤 날갯짓에서 ~20° 어긋나
            //  머리가 0.24 m 다른 자리로 잰다 — 실제로 막힌 곳을 통과로 잴 수 있다.
            float[] table = SectionReach.TiltByFlapAge(Flap, G, VMax, Dt, 12);
            float flapTilt = FirstTick(SectionReach.MaxAge - 1).Single(s => s.vy == Flap).tilt;
            Assert.AreEqual(NextTilt(table[SectionReach.MaxAge - 1], Flap), flapTilt, 1e-4f);
            Assert.Less(flapTilt, table[0] - 5f, "다이브 뒤인데 빠른 박자 날갯짓과 같은 기울기로 쟀다");
        }

        [Test]
        public void 높이와_k가_같아도_기울기가_크게_다르면_따로_남는다()
        {
            //  다이브 뒤 날갯짓과 빠른 박자 날갯짓은 같은 (y, k)에 닿아도 머리 자리가 다르다 — 하나로 묶으면 버린 쪽 머리만 지나가는 틈을 놓친다.
            var tilts = new System.Collections.Generic.HashSet<int>();
            System.Func<float, float, float, float, (bool, float)> step = (x, y, vy, tilt) =>
            {
                if (vy == Flap && x > 1f) { tilts.Add((int)System.Math.Round(tilt)); }
                return (true, 2f);   // 높이를 고정해 (y, k)를 겹치게 한다
            };
            SectionReach.Run(0f, 2.5f, new[] { 2f }, Fwd, Flap, G, VMax, Dt, 12, step, startFlapAge: 12);
            Assert.Greater(tilts.Count, 3, "같은 (y, k=0)의 날갯짓이 기울기 하나로만 남았다");
        }

        //  같은 2 cm 칸에 출발 높이 둘(1.009·1.000) — 칸마다 하나만 남기면 1.000이 남고, 첫 틱 틈은 1.005 위만 지난다.
        //  빠듯한 통로에서 "길은 있는데 검사가 버린" 오판의 축소판(12-13 고수 굴 출구 x≈444).
        static readonly float[] SameCellStarts = { 1.009f, 1.000f };
        static readonly System.Func<float, float, float, float, (bool, float)> SlitAtStart = (x, y, vy, tilt) =>
        {
            float ny = y + vy * Dt;
            return (x > 0.01f ? ny >= 0f && ny <= 5f : y >= 1.005f, ny);
        };

        [Test]
        public void 거친_칸은_같은_칸의_통과하는_출발을_버린다()
        {
            //  양성 대조 — 이 함정이 실제로 2 cm 칸을 속이는지.
            var r = SectionReach.Run(0f, 2f, SameCellStarts, Fwd, Flap, G, VMax, Dt, 12, SlitAtStart);
            Assert.IsFalse(r.Passed, "2 cm 칸이 두 출발을 다 남겼다 — 시험이 함정을 못 만든다");
        }

        [Test]
        public void 막히면_더_촘촘한_칸으로_다시_재서_길을_찾는다()
        {
            var r = SectionReach.RunRefining(0f, 2f, SameCellStarts, Fwd, Flap, G, VMax, Dt, 12, SlitAtStart);
            Assert.IsTrue(r.Passed, "촘촘히 다시 재도 못 찾았다");
            Assert.Less(r.Grid, SectionReach.RefineGrids[0], "통과를 거친 칸에서 찾았다고 적었다 — 다시 잰 흔적이 없다");
        }

        [Test]
        public void 거친_칸에서_통과하면_다시_재지_않는다()
        {
            var r = SectionReach.RunRefining(0f, 20f, new[] { 0.5f }, Fwd, Flap, G, VMax, Dt, 12, (x, y, vy, t) => Band(0f, 2f)(x, y, vy));
            Assert.IsTrue(r.Passed);
            Assert.AreEqual(SectionReach.RefineGrids[0], r.Grid);
        }

        [Test]
        public void 정말_막힌_길은_가장_촘촘한_칸까지_재고도_막힌다()
        {
            var r = SectionReach.RunRefining(0f, 20f, Enumerable.Range(0, 20).Select(i => i / 19f).ToList(),
                                             Fwd, Flap, G, VMax, Dt, 12, (x, y, vy, t) => Band(0f, 1f)(x, y, vy));
            Assert.IsFalse(r.Passed);
            Assert.AreEqual(SectionReach.RefineGrids[SectionReach.RefineGrids.Length - 1], r.Grid);
            Assert.Greater(r.BlockedX, 0f);
        }
    }
}
