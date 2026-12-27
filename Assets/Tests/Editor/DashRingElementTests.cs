using LOP.UI;
using NUnit.Framework;

public class DashRingElementTests
{
    [TestCase(0f, 0f, 0f)]
    [TestCase(0.6f, 0.6f, 0f)]
    [TestCase(1f, 1f, 0f)]
    [TestCase(1.25f, 1f, 0.25f)]
    [TestCase(2f, 1f, 1f)]
    public void 첫_칸이_다_차야_둘째_칸이_찬다(float charge, float first, float second)
    {
        var ring = new DashRingElement { Charge = charge };
        Assert.AreEqual(first, ring.Filled(0), 1e-4f);
        Assert.AreEqual(second, ring.Filled(1), 1e-4f);
    }

    [Test]
    public void 잃은_몫은_채우던_칸에만_빨갛게_남았다_사라진다()
    {
        var ring = new DashRingElement { Charge = 1.25f };
        ring.ShowLoss(0.3f);
        Assert.AreEqual(0.55f, ring.LostTo(1), 1e-4f);
        Assert.LessOrEqual(ring.LostTo(0), ring.Filled(0), "지킨 칸은 빨개지지 않는다");

        ring.Advance(DashRingElement.LossSeconds * 0.5f);
        Assert.AreEqual(0.55f, ring.LostTo(1), 1e-4f, "아직 보인다");
        ring.Advance(DashRingElement.LossSeconds);
        Assert.AreEqual(0f, ring.LostTo(1), 1e-4f);
    }

    [Test]
    public void 둥근_그림_안에서만_눌린다()
    {
        Assert.IsTrue(DashRingElement.InCircle(new UnityEngine.Vector2(142f, 5f), new UnityEngine.Vector2(284f, 284f)));
        Assert.IsFalse(DashRingElement.InCircle(new UnityEngine.Vector2(10f, 10f), new UnityEngine.Vector2(284f, 284f)), "귀퉁이는 날갯짓에 남긴다");
    }

    [Test]
    public void 잃은_게_없으면_빨간_몫도_없다()
    {
        var ring = new DashRingElement { Charge = 1f };
        ring.ShowLoss(0f);
        Assert.AreEqual(0f, ring.LostTo(1), 1e-4f);
    }
}
