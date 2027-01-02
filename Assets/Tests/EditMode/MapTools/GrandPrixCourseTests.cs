using System;
using System.Collections.Generic;
using System.Linq;
using LOP;
using LOP.MapTools;
using NUnit.Framework;
using UnityEngine;

//  확정 웹 시안(docs/mockups/flappy-mine/core.js)을 node로 돌려 뽑은 값과 대조한다. 틈을 넓히거나 좁히면 여기서 걸린다.
public class GrandPrixCourseTests
{
    const float Dt = 0.02f, Tol = 0.002f;

    //  x, 가운데, 레일, 바닥, 천장 (시안 값. 바닥은 446~518만 나중에 올렸다 — 광차가 구르는 레일이 새가 나는 데까지 올라온다)
    static readonly double[] Golden =
    {
        -10, 0, -31.4, -5, 8,
        -3.3, 0, -31.4, -5, 8,
        3.4, 0, -31.4, -5, 8,
        10.1, 0, -31.4, -5, 8,
        16.8, 0, -31.4, -5, 8,
        23.5, 0, -31.4, -6.2, 8,
        30.2, -0.2692, -31.4, -9.2692, 7.1308,
        36.9, -2.3313, -31.4, -11.3313, 5.0687,
        43.6, -5.864, -31.4, -14.864, 1.536,
        50.3, -10.1925, -31.4, -19.1925, -2.7925,
        57, -14.6419, -31.4, -23.6419, -7.2419,
        63.7, -18.5372, -31.4, -27.5372, -11.1372,
        70.4, -21.2036, -31.4, -30.2036, -13.8036,
        77.1, -22.0034, -31.4, -30.1767, -14.6034,
        83.8, -22.153, -31.4, -29.553, -14.953,
        90.5, -22.4709, -31.4, -29.8709, -15.2709,
        97.2, -22.8828, -31.4, -30.2828, -15.6828,
        103.9, -23.3147, -31.4, -30.7147, -16.1147,
        110.6, -23.6924, -31.4, -31.0924, -16.4924,
        117.3, -23.9416, -31.4, -31.3416, -16.7416,
        124, -24, -31.4, -27, -19.6,
        130.7, -24, -31.4, -27, -19.6,
        137.4, -24, -31.4, -27, -19.6,
        144.1, -24, -31.1816, -27, -19.6,
        150.8, -24, -28.5967, -30.4462, -18.4929,
        157.5, -24, -25.9046, -30.6546, -19.0046,
        164.2, -24, -24.7523, -29.5023, -17.8523,
        170.9, -24, -23.0006, -27.7506, -16.1006,
        177.6, -24, -25.2032, -29.9532, -18.3032,
        184.3, -24, -26.0162, -30.7662, -19.1162,
        191, -24, -23.2963, -28.0463, -20.0963,
        197.7, -24, -24.3317, -29.0817, -19.8367,
        204.4, -24, -26.3868, -31.1368, -19.4868,
        211.1, -24, -23.9791, -28.7291, -17.0791,
        217.8, -24, -23.5487, -28.2987, -16.6487,
        224.5, -24, -26.2276, -26.7776, -19.3276,
        231.2, -24, -25.6789, -26.6489, -18.7789,
        237.9, -24.2741, -24.6004, -29.3504, -16.3331,
        244.6, -28.4065, -28.1166, -32.8666, -19.7166,
        251.3, -34.1172, -34.7915, -39.5415, -26.3915,
        258, -37, -38.4, -43.15, -30.2344,
        264.7, -35.8583, -37.1138, -41.8638, -30.2138,
        271.4, -33.4774, -34.566, -39.316, -27.666,
        278.1, -31.4238, -32.7223, -37.4723, -25.8223,
        284.8, -31, -33.3168, -37.4267, -25.5667,
        291.5, -31, -37.706, -37, -25,
        298.2, -31, -45.4287, -37, -25,
        304.9, -32.7121, -46.1362, -39.6921, -24.5121,
        311.6, -35.657, -46.7343, -43.0695, -24.657,
        318.3, -35.064, -47.7549, -42.8953, -24.064,
        325, -31.3431, -49.1395, -41.7431, -22.1431,
        331.7, -27.7441, -50.8295, -38.7441, -19.7441,
        338.4, -27.7528, -52.7666, -38.7528, -19.7528,
        345.1, -33.8627, -54.8922, -41.3777, -27.8102,
        351.8, -42.7859, -57.1479, -46.9859, -38.5859,
        358.5, -50.4688, -59.4751, -54.6688, -46.2688,
        365.2, -53, -61.8154, -57.68, -48.32,
        371.9, -53, -64.1104, -60.36, -45.64,
        378.6, -53, -66.3015, -60.4, -45.6,
        385.3, -53, -68.3302, -60.4, -45.6,
        392, -53, -70.1381, -60.4, -45.6,
        398.7, -53, -71.6666, -60.4, -45.6,
        405.4, -53, -72.8574, -60.4, -45.6,
        412.1, -53, -73.6519, -60.4, -45.6,
        418.8, -53, -73.9917, -60.4, -45.6,
        425.5, -53, -73.8038, -60.4, -45.6,
        432.2, -53, -73.1869, -57.8867, -47.68,
        438.9, -57.794, -72.4139, -62.5209, -51.794,
        445.6, -66.0395, -71.76, -71.0241, -60.0395,
        452.3, -67, -71.4958, -70.6612, -61.63,
        459, -63.3889, -69.8394, -66.6889, -58.1889,
        465.7, -58.55, -67.4429, -61.85, -53.35,
        472.4, -55.0815, -67.7814, -58.3815, -49.8815,
        479.1, -61.2394, -70.7309, -64.5394, -56.0394,
        485.8, -57.5091, -72.76, -60.8091, -52.3091,
        492.5, -53.6515, -75.9747, -56.9515, -48.4515,
        499.2, -49.7939, -74.6038, -53.0939, -44.5939,
        505.9, -45.9364, -73.0005, -49.2364, -40.7364,
        512.6, -43, -73, -47.542, -13.4,
        519.3, -43, -73, -49, -5,
        526, -43, -73, -49, -5,
        532.7, -43, -73, -49, -5,
        539.4, -43, -73, -49, -5,
    };

    static bool Near(double x, double a, double b) => x > a && x < b;

    [Test]
    public void 통로는_시안과_같다()
    {
        Assert.Greater(Golden.Length, 300);
        for (int i = 0; i < Golden.Length; i += 5)
        {
            double x = Golden[i];
            if (Near(x, 454, 511)) { continue; }   // 광차 비탈은 가운데 내리막을 완만하게 고쳐 시안과 다르다
            Assert.AreEqual(Golden[i + 1], GrandPrixCourse.Mid(x), Tol, $"가운데 x={x}");
            //  열차는 바위 속 끝(297)까지만 다닌다 — 그 뒤 레일 값은 쓰는 곳이 없다.
            if (x < 300) { Assert.AreEqual(Golden[i + 2], GrandPrixCourse.Rail(x), Tol, $"레일 x={x}"); }
            bool roof = Near(x, 185.5, 199), bed = Near(x, 219.5, 233);
            //  갱도 입구가 덮은 자리는 시안 뒤에 붙인 바위다 — 아래 입구 시험이 따로 본다.
            bed |= GrandPrixCourse.Mouths.Any(m => m.Up == false && m.Covers(x));
            roof |= GrandPrixCourse.Mouths.Any(m => m.Up && m.Covers(x));
            if (!bed) { Assert.AreEqual(Golden[i + 3], GrandPrixCourse.Floor(x), Tol, $"바닥 x={x}"); }
            if (!roof) { Assert.AreEqual(Golden[i + 4], GrandPrixCourse.Ceil(x), Tol, $"천장 x={x}"); }
        }
    }

    [Test]
    public void 기차가_꽉_채우는_자리는_시안_그대로_막힌다()
    {
        Assert.AreEqual(GrandPrixCourse.Rail(193) + 3.2, GrandPrixCourse.Ceil(193), Tol);
        Assert.AreEqual(GrandPrixCourse.Rail(227) - 0.55, GrandPrixCourse.Floor(227), Tol);
    }

    [Test]
    public void 드릴_끝은_웹에서_고른_자리와_때에_움직인다()
    {
        var d = GrandPrixCourse.Diggers();
        Vector2[] keys = Keys(GrandPrixCourse.BiteKeys);
        //  시각, 큰 드릴 위(314), 큰 드릴 아래(335.5), 맞은편 작은 드릴 앞, 맞은편 작은 드릴 가운데 — 웹 시제품(보통 드릴)의 끝 높이
        foreach (var (t, a, b, c, e) in new[] { (0f, -32f, -27f, -33.5f, -23f), (1.3f, -33.2021f, -28.2021f, -34.7021f, -24.2021f), (2.4f, -36f, -31f, -37.5f, -27f), (3.6f, -33.2021f, -28.2021f, -34.7021f, -24.2021f) })
        {
            float off = FlappyCycleCurve.OffsetAt(keys, GrandPrixCourse.BitePeriod, 0f, Mathf.RoundToInt(t / Dt), Dt);
            Assert.AreEqual(a, d[0].Main.Y + off, Tol, $"t={t}");
            Assert.AreEqual(b, d[1].Main.Y + off, Tol, $"t={t}");
            Assert.AreEqual(c, d[0].Jaws[0].Y + off, Tol, $"t={t}");
            Assert.AreEqual(e, d[1].Jaws[1].Y + off, Tol, $"t={t}");
        }
    }

    [Test]
    public void 발판은_시안과_같은_때에_꺼진다()
    {
        var pads = GrandPrixCourse.Pads();
        float[][] rows =
        {
            new[] { 0f, -2.5675f, -6.6618f, -14.9563f, -24.1651f, -28.9465f }, new[] { 0.5f, -5.8175f, -6.6376f, -13.4136f, -22.8179f, -28.9465f },
            new[] { 3f, -9.0675f, -13.1376f, -18.222f, -18.2129f, -22.8066f }, new[] { 5.5f, -6.1651f, -13.0428f, -18.898f, -24.7129f, -28.9465f },
        };
        foreach (float[] r in rows)
        {
            for (int i = 0; i < 5; i++)
            {
                float off = FlappyCycleCurve.OffsetAt(Keys(GrandPrixCourse.PadKeys), GrandPrixCourse.PadPeriod, pads[i].Phase, Mathf.RoundToInt(r[0] / Dt), Dt);
                Assert.AreEqual(r[i + 1], pads[i].Top + off, 0.02f, $"t={r[0]} 발판 {i}");
            }
        }
    }

    [Test]
    public void 모든_박자는_틱의_배수다()
    {
        var all = new List<float> { GrandPrixCourse.PadPeriod, GrandPrixCourse.BitePeriod, GrandPrixCourse.TrainGapSeconds, GrandPrixCourse.TubLoop / -GrandPrixCourse.TubSpeed };
        all.AddRange(GrandPrixCourse.Chutes.Select(c => c.Period));
        all.AddRange(GrandPrixCourse.Shafts.Select(s => s.Period));
        foreach (float p in all) { Assert.AreEqual(Mathf.Round(p / Dt), p / Dt, 1e-2f, $"박자 {p}"); }
    }

    [Test]
    public void 되풀이_구간의_끝은_바위_속이다()
    {
        //  열차·광차가 갑자기 나타나거나 사라지는 자리가 통로에서 보이면 안 된다.
        foreach (float x in new[] { GrandPrixCourse.TrainStartX, GrandPrixCourse.TrainStartX + GrandPrixCourse.TrainLoop })
        {
            Assert.Less(GrandPrixCourse.Rail(x) + GrandPrixCourse.LocoHeight, GrandPrixCourse.Floor(x), $"열차 x={x}");
        }
        for (int i = 0; i < GrandPrixCourse.TubCount; i++)
        {
            foreach (double x in new double[] { GrandPrixCourse.TubStartX, GrandPrixCourse.TubStartX + GrandPrixCourse.TubLoop })
            {
                double y = GrandPrixCourse.TubY(i, x);
                if (GrandPrixCourse.TubHangs(i)) { Assert.Greater(y - 1.4, GrandPrixCourse.Ceil(x), $"바구니 {i} x={x}"); }
                else { Assert.Less(y + GrandPrixCourse.CarHeight, GrandPrixCourse.Floor(x), $"광차 {i} x={x}"); }
            }
        }
    }

    [Test]
    public void 비탈에서는_광차와_바구니가_번갈아_온다()
    {
        for (int i = 0; i < GrandPrixCourse.TubCount; i++)
        {
            Assert.AreNotEqual(GrandPrixCourse.TubHangs(i), GrandPrixCourse.TubHangs((i + 1) % GrandPrixCourse.TubCount), $"{i}번째와 다음");
        }
    }

    //  더 좁히면 천천히(초당 2.5번) 누르는 사람에게 길이 없는 박자가 생긴다 — 바꾸면 통과 검사를 다시 돌린다.
    [Test]
    public void 비탈의_바구니_밑과_광차_위는_정한_만큼_비어_있다()
    {
        for (double x = 466.5; x <= 502; x += 0.25)
        {
            Assert.Greater(GrandPrixCourse.TubY(1, x) - 1.4 - GrandPrixCourse.Floor(x), x < 478 ? 5.8 : 5.0, $"바구니 밑 x={x}");
            Assert.Greater(GrandPrixCourse.Ceil(x) - GrandPrixCourse.TubY(0, x) - GrandPrixCourse.CarHeight, x < 478 ? 6.9 : 6.4, $"광차 위 x={x}");
        }
    }

    [Test]
    public void 비탈의_광차는_레일에_얹히고_바구니는_줄에_매달려_있다()
    {
        int cart = Enumerable.Range(0, GrandPrixCourse.TubCount).First(i => GrandPrixCourse.TubHangs(i) == false), basket = Enumerable.Range(0, GrandPrixCourse.TubCount).First(GrandPrixCourse.TubHangs);
        for (double x = 461; x <= 499; x += 0.25)
        {
            Assert.AreEqual(GrandPrixCourse.Floor(x) + 0.12, GrandPrixCourse.TubY(cart, x), 1e-6, $"광차 x={x}");
            if (x < 463.5) { continue; }   // 바구니가 바위 속이다
            //  핀은 바구니 바로 위에 있고, 거기서 막대를 따라 줄까지의 거리는 늘 같다.
            double pin = GrandPrixCourse.TubY(basket, x) + GrandPrixCourse.BasketDrop, near = double.MaxValue;
            for (double d = -1; d <= 1; d += 0.01)
            {
                double at = x + d, a = GrandPrixCourse.Cable(at - GrandPrixCourse.TrolleyAxle), b = GrandPrixCourse.Cable(at + GrandPrixCourse.TrolleyAxle);
                near = Math.Min(near, Math.Sqrt(d * d + Math.Pow(pin - (a + b) / 2, 2)));
            }
            Assert.AreEqual(GrandPrixCourse.TrolleyPin, near, 0.02, $"바구니 x={x}");
            if (x > 466 && x < 502.5) { Assert.Less(GrandPrixCourse.Cable(x), GrandPrixCourse.Ceil(x) - 0.5, "줄은 천장 바위 아래에 있다"); }   // 입구에 닿기 3 m 안에서는 줄이 바위로 들어간다
        }
    }

    [Test]
    public void 입구로_들어간_광차와_바구니는_바위_밖으로_비어져_나오지_않는다()
    {
        int checkedSpots = 0;
        for (int i = 0; i < GrandPrixCourse.TubCount; i++)
        {
            bool up = GrandPrixCourse.TubHangs(i);
            bool Inside(double at) => up ? at < 463.5 || at > 504.3 : at < 459.2 || at > 505;
            for (double x = GrandPrixCourse.TubStartX; x <= GrandPrixCourse.TubStartX + GrandPrixCourse.TubLoop; x += 0.1)
            {
                double y = GrandPrixCourse.TubY(i, x);
                if (up)
                {
                    //  바구니는 가운데까지 들어간 뒤로 본다 — 그 전에는 몸이 반 넘게 밖에 있어 밑 모서리가 보이는 게 맞다.
                    if (Inside(x) == false) { continue; }
                    checkedSpots++;
                    Assert.Greater(y - 1.4, GrandPrixCourse.Ceil(x) - 0.05, $"바구니 {i} x={x:F1}");
                    continue;
                }
                //  광차는 레일을 따라 기운다. 지붕 선의 점들을 기운 대로 옮겨 본다.
                double a = Math.Atan2(GrandPrixCourse.TubY(i, x + GrandPrixCourse.CarAxle) - GrandPrixCourse.TubY(i, x - GrandPrixCourse.CarAxle), GrandPrixCourse.CarAxle * 2);
                for (double d = -1.5; d <= 1.5; d += 0.15)
                {
                    double px = x + d * Math.Cos(a) - GrandPrixCourse.CarHeight * Math.Sin(a), py = y + d * Math.Sin(a) + GrandPrixCourse.CarHeight * Math.Cos(a);
                    if (Inside(px) == false) { continue; }
                    checkedSpots++;
                    Assert.Less(py, GrandPrixCourse.Floor(px) + 0.05, $"광차 {i} x={x:F1} {d:F1}");
                }
            }
        }
        Assert.Greater(checkedSpots, 1500);
    }

    [Test]
    public void 비탈의_바닥에는_턱이나_꺾임이_없다()
    {
        //  바위 선이 0.05 m 사이에 꺾이는 정도. 두 입구가 만나는 점에서 두 번 섞이면 여기서 크게 튄다.
        //  입구 면(459.2·505)은 곧게 선 벽이라 뺀다.
        const double step = 0.05;
        foreach (var (from, to) in new[] { (451.0, 459.0), (459.4, 504.8) })
        for (double x = from; x < to; x += step)
        {
            double bend = GrandPrixCourse.Floor(x + step) - 2 * GrandPrixCourse.Floor(x) + GrandPrixCourse.Floor(x - step);
            Assert.Less(System.Math.Abs(bend), 0.03, $"x {x:F2}");
        }
    }

    [Test]
    public void 갱도_입구는_통로를_4_4m보다_좁히지_않는다()
    {
        for (double x = 452; x < 510; x += 0.05)
        {
            Assert.Greater(GrandPrixCourse.Ceil(x) - GrandPrixCourse.Floor(x), 4.4, $"x={x:F2}");
        }
        foreach (var m in GrandPrixCourse.Mouths)
        {
            double At(double x) => m.Up ? GrandPrixCourse.Ceil(x) : GrandPrixCourse.Floor(x);
            Assert.Greater(Math.Abs(At(m.Face + m.Opens * 0.15) - At(m.Face - m.Opens * 0.15)), 2.2, $"입구 {m.Face}는 곧게 선다");
        }
    }

    [Test]
    public void 파이프_틈은_시안과_같다()
    {
        var pipes = GrandPrixCourse.Pipes();
        Assert.AreEqual(28, pipes.Count);
        var first = pipes.First(p => Mathf.Approximately(p.X, 14f));
        Assert.AreEqual(0f, first.Low, Tol);
        Assert.AreEqual(3.6f, first.High, Tol);
        Assert.AreEqual(10, pipes.Count(p => !p.HasLow));
        //  시안 GATE의 틈 전부(왼쪽부터)와, 발판에서 윗 파이프까지의 높이.
        float[] gaps = { 3.6f, 3.6f, 3.4f, 3.5f, 3.6f, 3.6f, 3.6f, 3.6f, 3.6f, 6f, 4.6f, 4f, 3.4f, 4.2f, 6f, 4.3f, 3.7f, 3.7f };
        CollectionAssert.AreEqual(gaps, pipes.Where(p => p.HasLow).Select(p => Mathf.Round((p.High - p.Low) * 100f) / 100f).ToArray());
        foreach (var pad in GrandPrixCourse.Pads())
        {
            Assert.AreEqual(pad.Top + 3.8f, pipes.First(p => Mathf.Abs(p.X - pad.X0 - 3.6f) < Tol).High, Tol);
            Assert.AreEqual(pad.Top + 3.6f, pipes.First(p => Mathf.Abs(p.X - pad.X1 + 0.6f) < Tol).High, Tol);
        }
    }

    [Test]
    public void 승강기_칸은_시안과_같은_두께다()
    {
        Assert.AreEqual(1.15f, GrandPrixCourse.SlabTop, Tol);
        Assert.AreEqual(-1.15f, GrandPrixCourse.SlabBottom, Tol);
    }

    static Vector2[] Keys((float t, float y)[] k) => k.Select(q => new Vector2(q.t, q.y)).ToArray();

    [Test]
    public void 저장된_맵_씬의_낙석_마커는_코스와_같다()
    {
        //  코스 숫자를 고치고 맵을 안 구우면 여기서 걸린다 — 서버·클라가 코스와 다른 박자로 돈다.
        string text = System.IO.File.ReadAllText(System.IO.Path.Combine(Application.dataPath, "Art/Scenes/FlappyRaceMap.unity"));
        string[] docs = System.Text.RegularExpressions.Regex.Split(text, "\n--- ");
        var names = new Dictionary<string, string>();
        foreach (string d in docs)
        {
            var go = System.Text.RegularExpressions.Regex.Match(d, @"^!u!1 &(\d+)");
            if (go.Success) { names[go.Groups[1].Value] = System.Text.RegularExpressions.Regex.Match(d, @"m_Name: (.*)").Groups[1].Value.Trim(); }
        }
        float Field(string d, string key) => float.Parse(System.Text.RegularExpressions.Regex.Match(d, $@"\n  {key}: (\S+)").Groups[1].Value,
                                                         System.Globalization.CultureInfo.InvariantCulture);
        var scene = new Dictionary<string, string>();
        foreach (string d in docs)
        {
            if (d.Contains("\n  HiddenRise: ") == false) { continue; }
            string owner = System.Text.RegularExpressions.Regex.Match(d, @"m_GameObject: \{fileID: (\d+)\}").Groups[1].Value;
            scene[names[owner]] = d;
        }
        Assert.AreEqual(GrandPrixCourse.Chutes.Length, scene.Count, "씬 낙석 마커 수 = 코스 줄 수");
        foreach (GrandPrixCourse.Chute c in GrandPrixCourse.Chutes)
        {
            string name = $"Rockfall_{c.X:F1}";
            Assert.IsTrue(scene.TryGetValue(name, out string d), $"{name} 마커가 씬에 없다");
            Assert.AreEqual((c.Period - c.FallAt) / c.Period * 360f, Field(d, "Phase"), 1e-3f, $"{name} 위상");
            Assert.AreEqual(c.Period, Field(d, "Period"), 1e-6f, $"{name} 주기");
            Assert.AreEqual(c.Speed, Field(d, "Speed"), 1e-6f, $"{name} 속도");
            Assert.AreEqual(GrandPrixCourse.Ceil(c.X) - GrandPrixCourse.Floor(c.X) + c.Radius * 2f, Field(d, "Drop"), 1e-4f, $"{name} 낙하 거리");
            Assert.AreEqual(c.Radius * 2f, Field(d, "Size"), 1e-6f, $"{name} 크기");
        }
    }
}
