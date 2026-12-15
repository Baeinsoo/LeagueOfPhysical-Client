using System.IO;
using Luban;
using NUnit.Framework;

/// <summary>쓰러짐 길이(downed_seconds)가 표에서 실제 설정까지 이어지는지 지킨다.</summary>
public class SkydiveDownedSecondsMasterDataTests
{
    [Test]
    public void 쓰러짐_길이를_표에서_읽는다()
    {
        string path = Path.GetFullPath(
            "Packages/com.baegames.lop.masterdata.client/Runtime.Generated/StreamingAssets/MasterData/tbskydiveconfig.bytes");
        Assert.IsTrue(File.Exists(path), "tbskydiveconfig.bytes를 찾지 못했다: " + path);

        var table = new LOP.MasterData.TbSkydiveConfig(new ByteBuf(File.ReadAllBytes(path)));
        var row = table.GetOrDefault(1);
        Assert.IsNotNull(row, "TbSkydiveConfig id=1 행이 없다");
        Assert.AreEqual(1f, row.DownedSeconds);

        // LoadAsync는 EditMode에서 쓸 수 없어, 표를 직접 읽은 Tables를 넣어 준다.
        var md = new LOP.MasterData.LOPMasterData();
        typeof(LOP.MasterData.LOPMasterData)
            .GetProperty("Tables").SetValue(md, new LOP.MasterData.Tables(file =>
                new ByteBuf(File.ReadAllBytes(Path.GetFullPath(
                    "Packages/com.baegames.lop.masterdata.client/Runtime.Generated/StreamingAssets/MasterData/" + file + ".bytes")))));

        var config = new LOP.SkydiveConfigProvider(md).Get();
        Assert.AreEqual(row.DownedSeconds, config.DownedSeconds);
    }
}
