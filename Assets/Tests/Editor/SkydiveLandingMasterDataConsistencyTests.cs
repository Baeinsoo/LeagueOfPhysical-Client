using System.IO;
using Luban;
using NUnit.Framework;

/// <summary>
/// 점프 착지가 죽지 않아야 한다는 것은 <c>SkydiveLandingTests.점프_착지는_절대_안_죽는다</c>가 코드
/// 상수(JumpPower/Lethal)로 지키고 있지만, 그 상수들은 <c>TbSkydiveConfig</c>를 베끼기만 했을 뿐
/// 아무도 실제 표와 맞는지 확인하지 않는다. 그래서 마스터데이터에서 <c>jump_power</c>를 올리거나
/// <c>landing_lethal_speed</c>를 내려도 저 유닛 테스트는 계속 초록이고, 실제 게임에서는 점프
/// 착지가 죽는 사고가 난다.
///
/// <c>LOPMasterData.LoadAsync()</c>는 <c>UnityWebRequest</c>를 써서 EditMode에서 블로킹 대기가
/// 안전하지 않으므로, 패키지가 배포하는 <c>.bytes</c>를 직접 읽는다 —
/// <see cref="SkydiveWindLagConsistencyTests"/>가 이미 쓰는 방식과 같다.
/// </summary>
public class SkydiveLandingMasterDataConsistencyTests
{
    private static LOP.MasterData.SkydiveConfig Row()
    {
        string path = Path.GetFullPath(
            "Packages/com.baegames.lop.masterdata.client/Runtime.Generated/StreamingAssets/MasterData/tbskydiveconfig.bytes");
        Assert.IsTrue(File.Exists(path), "tbskydiveconfig.bytes를 찾지 못했다: " + path);

        var table = new LOP.MasterData.TbSkydiveConfig(new ByteBuf(File.ReadAllBytes(path)));
        var row = table.GetOrDefault(1);
        Assert.IsNotNull(row, "TbSkydiveConfig id=1 행이 없다");
        return row;
    }

    //  엉덩방아 칸이 실제 표에서 비어 있지 않고, 점프 착지가 그 칸에 들지 않아야 한다.
    [Test]
    public void 엉덩방아_문턱은_점프_착지보다_크고_치명_문턱보다_작다()
    {
        var row = Row();
        Assert.Less(row.JumpPower, row.LandingStumbleSpeed, "점프 착지마다 엉덩방아가 된다");
        Assert.Less(row.LandingStumbleSpeed, row.LandingLethalSpeed, "엉덩방아 칸이 비어 있다");
        Assert.Greater(row.StumbleSeconds, 0f);
    }

    [Test]
    public void 점프_착지_속도가_실제_문턱보다_낮다()
    {
        var row = Row();

        Assert.Less(row.JumpPower, row.LandingLethalSpeed,
            "TbSkydiveConfig의 jump_power가 landing_lethal_speed 이상이다 — " +
            "점프해서 착지하는 것만으로 죽는 게임이 된다");
    }
}
