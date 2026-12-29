using System.Collections.Generic;
using System.IO;
using Luban;
using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>넉백 설정은 맵 id의 행을 읽는다 - 행이 없는 맵은 크게 실패한다. 쌍둥이 시험이 서버 쪽에도 있다.</summary>
    public class KnockbackConfigProviderMapTests
    {
        private const string Folder = "Packages/com.baegames.lop.masterdata.client/Runtime.Generated/StreamingAssets/MasterData/";

        private sealed class FakeRoomDataStore : IRoomDataStore
        {
            public Room room { get; set; }
            public Match match { get; set; }

            public void Clear() { }
        }

        //  LoadAsync는 UnityWebRequest라 EditMode에서 못 기다린다 - 패키지의 .bytes를 직접 읽어 같은 표를 만든다.
        private static LOP.MasterData.LOPMasterData RealMasterData()
        {
            var tables = new LOP.MasterData.Tables(file =>
                new ByteBuf(File.ReadAllBytes(Path.GetFullPath(Folder + file + ".bytes"))));
            var md = new LOP.MasterData.LOPMasterData();
            typeof(LOP.MasterData.LOPMasterData).GetProperty(nameof(LOP.MasterData.LOPMasterData.Tables))
                .SetValue(md, tables);
            return md;
        }

        private static KnockbackConfig ConfigOf(int mapId, int gameModeId = 11)
        {
            var store = new FakeRoomDataStore
            {
                match = new Match { rounds = new[] { new MatchRound { index = 0, gameModeId = gameModeId, mapId = mapId } } },
            };
            return new KnockbackConfigProvider(RealMasterData(), store).Get();
        }

        [Test]
        public void 기본_원판_맵은_자기_id의_행을_읽는다()
        {
            Assert.AreEqual(4, ConfigOf(15).Pillars.Count);
            Assert.AreEqual(4, ConfigOf(16, 12).Pillars.Count);
        }

        [Test]
        public void 아이템_맵은_원판_32에_원을_배율만큼_키운다()
        {
            var items = ConfigOf(15);
            var plain = ConfigOf(21);
            Assert.IsTrue(items.ItemsEnabled);
            Assert.IsTrue(ConfigOf(16, 12).ItemsEnabled);
            Assert.AreEqual(32f, items.ArenaRadius);
            Assert.AreEqual(21f, items.SpawnRadius);
            Assert.AreEqual(13f, items.Pillars.RingRadius);
            Assert.AreEqual(1.39f, items.ZoneRadiusScale, 1e-5f);
            Assert.AreEqual(plain.ZoneStages[0].endRadius * 1.39f, items.ZoneStages[0].endRadius, 1e-3f);
        }

        [Test]
        public void 금_맵은_아이템이_없고_원도_그대로다()
        {
            var c = ConfigOf(21);
            Assert.IsFalse(c.ItemsEnabled);
            Assert.AreEqual(1f, c.ZoneRadiusScale);
            Assert.IsFalse(ConfigOf(22, 12).ItemsEnabled);
        }

        [Test]
        public void 금_가는_바닥_맵만_금을_켠다()
        {
            Assert.IsTrue(ConfigOf(21).CrackEnabled);
            Assert.IsTrue(ConfigOf(22, 12).CrackEnabled);
            Assert.IsFalse(ConfigOf(15).CrackEnabled);
            Assert.IsFalse(ConfigOf(16, 12).CrackEnabled);
        }

        [Test]
        public void 금_설정_값은_두_번에_1초()
        {
            var c = ConfigOf(21);
            Assert.AreEqual(2, c.CrackHitsToCollapse);
            Assert.AreEqual(1f, c.CrackCollapseSeconds);
            Assert.AreEqual(50, c.CrackCollapseTicks);
        }

        [Test]
        public void 한계와_원_빠르기는_표에서_온다()
        {
            var items = ConfigOf(15);
            var plain = ConfigOf(21);
            Assert.AreEqual(300, items.DangerLimit);
            Assert.AreEqual(300, plain.DangerLimit);
            Assert.AreEqual(25f, items.SuddenDeathSeconds);
            Assert.AreEqual(15f, plain.SuddenDeathSeconds);
            Assert.AreEqual(plain.ZoneStages[0].shrinkSeconds * 0.73f, items.ZoneStages[0].shrinkSeconds, 1e-3f);
            Assert.AreEqual(plain.ZoneStages[0].restSeconds * 0.73f, items.ZoneStages[0].restSeconds, 1e-3f);
        }

        [Test]
        public void 설정_행이_없는_맵은_크게_실패한다()
        {
            var e = Assert.Throws<System.InvalidOperationException>(() => ConfigOf(999));
            StringAssert.Contains("999", e.Message);
        }
    }
}
