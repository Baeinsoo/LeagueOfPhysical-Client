using LOP;
using LOP.MapTools;
using NUnit.Framework;

public class FlightSearchTests
{
    static readonly FlightBody Bird = new FlightBody(4.5f, 10.125f, 33.75f, 11.25f, 0.02f, 0.45f, 0.31f, 0.7f, 0.07f);

    static FlightResult Fly(System.Func<int, FlightShape[]> shapes, float ceiling = 6f, int limit = 15)
        => FlightSearch.Run(Bird, 0f, 14f, new[] { -1f, 0f, 1f }, limit, shapes, Flat(-6f), Flat(ceiling), null, 0f, 0.05f);

    static HeightTable Flat(float y) => new HeightTable(_ => y, -2f, 16f);

    static FlightShape[] Gate(float low, float high) => new[] { FlightShape.Box(7f, low - 10f, 0.8f, 10f), FlightShape.Box(7f, high + 10f, 0.8f, 10f) };

    [Test]
    public void 넓은_틈은_지나가고_몸보다_좁은_틈은_막힌다()
    {
        FlightResult wide = Fly(_ => Gate(-2f, 2f));
        Assert.IsTrue(wide.Passed);
        Assert.AreEqual(156, wide.Flaps.Length);
        FlightResult narrow = Fly(_ => Gate(-0.7f, 0.7f));
        Assert.IsFalse(narrow.Passed);
        Assert.AreEqual(6f, narrow.LastX, 0.7f, "막힌 자리는 관문 앞");
    }

    [Test]
    public void 여유를_두면_빠듯한_틈은_막힌다()
    {
        FlightResult With(float margin) => FlightSearch.Run(Bird, 0f, 14f, new[] { -1f, 0f, 1f }, 15, _ => Gate(-2f, 2f), Flat(-9f), Flat(9f), null, margin, 0.05f);
        Assert.IsTrue(With(0.2f).Passed);
        Assert.IsFalse(With(1.2f).Passed);
    }

    [Test]
    public void 머리가_천장에_닿으면_막힌다()
    {
        Assert.IsTrue(Fly(_ => new FlightShape[0], ceiling: -3f + 1.6f + 2f).Passed);
        var low = FlightSearch.Run(Bird, 0f, 14f, new[] { -5.5f }, 15, _ => new FlightShape[0], Flat(-6f), Flat(-4.7f), null, 0f, 0.05f);
        Assert.IsFalse(low.Passed, "몸통 원만 보면 들어가지만 머리까지 치면 못 들어가는 높이");
    }

    [Test]
    public void 움직이는_것은_그_틱의_자리로_잰다()
    {
        //  새가 관문에 닿을 무렵(70틱 앞뒤)에만 틈을 막는 마개.
        var plug = FlightShape.Box(7f, 0f, 0.8f, 8f);
        Assert.IsFalse(Fly(t => t > 50 && t < 100 ? new[] { plug } : new FlightShape[0]).Passed);
        Assert.IsTrue(Fly(t => t > 100 ? new[] { plug } : new FlightShape[0]).Passed);
    }

    [Test]
    public void 바람을_타면_더_빨리_도착한다()
    {
        FlightResult r = FlightSearch.Run(Bird, 0f, 14f, new[] { 0f }, 15, _ => new FlightShape[0], Flat(-6f), Flat(6f), (t, x, y) => 6.3f, 0f, 0.05f);
        Assert.IsTrue(r.Passed);
        Assert.AreEqual(112, r.Flaps.Length, 1);
    }

    //  비스듬히 떨어지며 턱 모서리를 스치는 몸. 같은 턱을 통로 선으로 주든 상자로 주든 판정이 같아야 한다.
    [Test]
    public void 통로_선의_곧은_턱은_상자와_똑같이_잰다([Values(1, -1)] int up)
    {
        var faller = new FlightBody(4.5f, -11.25f * up, 0f, 11.25f, 0.02f, 0.45f, 0f, 0f, 0f);
        HeightTable Edge(float side, bool step) => new HeightTable(x => step && x < 7.001f ? 0f : side * 40f, -2f, 16f);
        FlightShape box = FlightShape.Box(-3f, -5f * up, 10f, 5f);
        int hit = 0, clear = 0;
        for (float y = 14f; y < 21f; y += 0.03f)
        {
            bool Passes(bool asLine) => FlightSearch.Run(faller, 0f, 7.6f, new[] { y * up }, 1, _ => asLine ? new FlightShape[0] : new[] { box },
                Edge(-1f, asLine && up > 0), Edge(1f, asLine && up < 0), null, 0f, 0.001f, 1).Passed;
            bool real = Passes(asLine: false);
            if (real) { clear++; } else { hit++; }
            Assert.AreEqual(real, Passes(asLine: true), $"시작 높이 {y:F2}");
        }
        Assert.Greater(hit, 10);
        Assert.Greater(clear, 10);
    }

    [Test]
    public void 기운_상자와_둥근_막대()
    {
        var tilted = FlightShape.Box(0f, 0f, 4f, 0.5f, (float)System.Math.PI / 4f);
        Assert.IsTrue(tilted.Touches(2f, 2f, 0.1f));
        Assert.IsFalse(tilted.Touches(2f, -2f, 0.5f));
        var rod = FlightShape.Rod(0f, 0f, 0f, 10f, 1f);
        Assert.IsTrue(rod.Touches(1.4f, 5f, 0.45f));
        Assert.IsFalse(rod.Touches(1.5f, 5f, 0.45f));
        Assert.IsFalse(rod.Touches(0f, -1.5f, 0.45f));
    }
}
