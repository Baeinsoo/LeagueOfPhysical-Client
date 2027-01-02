using System.Collections.Generic;
using System.IO;
using Luban;
using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>
    /// 제공자가 실제 표를 제자리에 옮기는지 본다. 숫자를 자리로 넘기므로 두 칸을 바꿔 적어도 컴파일된다.
    /// 서버 쌍둥이 제공자에도 같은 시험이 있다.
    /// </summary>
    public class ArcheryConfigProviderTests
    {
        private const string Folder = "Packages/com.baegames.lop.masterdata.client/Runtime.Generated/StreamingAssets/MasterData/";

        private sealed class FakeRoomDataStore : IRoomDataStore
        {
            public Room room { get; set; }
            public Match match { get; set; }
            public void Clear() { }
        }

        //  LoadAsync는 UnityWebRequest라 EditMode에서 못 기다린다 — 패키지의 .bytes를 직접 읽어 같은 표를 만든다.
        private static LOP.MasterData.LOPMasterData RealMasterData()
        {
            var tables = new LOP.MasterData.Tables(file =>
                new ByteBuf(File.ReadAllBytes(Path.GetFullPath(Folder + file + ".bytes"))));
            var md = new LOP.MasterData.LOPMasterData();
            typeof(LOP.MasterData.LOPMasterData).GetProperty(nameof(LOP.MasterData.LOPMasterData.Tables)).SetValue(md, tables);
            return md;
        }

        [TestCase(7, ArcheryCourseKind.ShootOff)]
        [TestCase(28, ArcheryCourseKind.SetLanes)]
        public void 절벽_양궁_설정은_표의_칸을_제자리에_옮긴다(int mapId, ArcheryCourseKind kind)
        {
            var md = RealMasterData();
            var row = md.Tables.TbArcheryConfig.GetOrDefault(mapId);
            var store = new FakeRoomDataStore
            {
                match = new Match { rounds = new[] { new MatchRound { index = 0, gameModeId = 5, mapId = mapId } } },
            };
            var config = new ArcheryConfigProvider(md, store).Get();

            Assert.AreEqual(kind, config.CourseKind);
            var moved = new (string name, float want, float got)[]
            {
                ("free", row.ShakeFreeSeconds, config.ShakeFreeSeconds),
                ("ramp", row.ShakeRampSeconds, config.ShakeRampSeconds),
                ("max", row.ShakeMaxDegrees, config.ShakeMaxDegrees),
                ("base", row.ShakeBaseRatio, config.ShakeBaseRatio),
                ("arrow min", row.ArrowMinSpeedMps, config.ArrowMinSpeed),
                ("arrow max", row.ArrowMaxSpeedMps, config.ArrowMaxSpeed),
                ("settle", row.ShakeSettleDegrees, config.ShakeSettleDegrees),
                ("settle from", row.ShakeSettleFromS, config.ShakeSettleFromSeconds),
                ("settle end", row.ShakeSettleEndS, config.ShakeSettleEndSeconds),
                ("yaw hz", row.ShakeYawHz, config.ShakeYawHz),
                ("pitch hz", row.ShakePitchHz, config.ShakePitchHz),
                ("pitch ratio", row.ShakePitchRatio, config.ShakePitchRatio),
                ("face", row.ShakeFaceDegrees, config.ShakeFaceDegrees),
            };
            var seen = new HashSet<float>();
            foreach (var (name, want, got) in moved)
            {
                Assert.AreEqual(want, got, 1e-6f, name);
                Assert.IsTrue(seen.Add(want), name + " 값이 다른 칸과 같아 뒤바뀜을 못 잡는다");
            }
        }
    }
}
