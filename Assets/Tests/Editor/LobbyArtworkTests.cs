using LOP.UI;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>종목 아이콘은 그린 그림, 경기장 고르기·로딩은 실제 게임 장면.</summary>
    public class LobbyArtworkTests
    {
        private static readonly int[] PhotographedMaps = { 2, 3, 7, 8, 12, 15, 16, 20, 21, 22, 23, 24, 25, 26, 27 };

        [TestCaseSource(nameof(PhotographedMaps))]
        public void 경기장마다_고르기용과_로딩용_장면이_있다(int mapId)
        {
            var chip = Load(LobbyArtwork.MapKey(0, mapId));
            var loading = Load(LobbyArtwork.LoadingKey(0, mapId));
            Assert.AreNotSame(chip, loading);
            StringAssert.StartsWith("Map/", LobbyArtwork.MapKey(0, mapId));
            StringAssert.StartsWith("Map/", LobbyArtwork.LoadingKey(0, mapId));
            Assert.AreEqual(16f / 9f, (float)loading.width / loading.height, 0.01f, "불러올 때 비율이 눌리면 안 된다");
        }

        [Test]
        public void 종목_아이콘은_장면으로_바뀌지_않는다()
        {
            for (int mode = 5; mode <= 14; mode++)
            {
                StringAssert.DoesNotContain("Map/", LobbyArtwork.SportKey(mode));
                Load(LobbyArtwork.SportKey(mode));
            }
        }

        [Test]
        public void 팀전_경기장은_아레나와_같은_그림()
        {
            foreach (var (solo, team) in new[] { (15, 16), (21, 22), (25, 26) })
            {
                Assert.AreEqual(LobbyArtwork.MapKey(11, solo), LobbyArtwork.MapKey(12, team));
                Assert.AreEqual(LobbyArtwork.LoadingKey(11, solo), LobbyArtwork.LoadingKey(12, team));
            }
        }

        [Test]
        public void 장면이_없는_경기장은_종목_그림()
        {
            Assert.AreEqual("Horse", LobbyArtwork.MapKey(10, 14));
            Assert.AreEqual("Horse", LobbyArtwork.LoadingKey(10, 14));
            Assert.AreEqual("Arena", LobbyArtwork.LoadingKey(0, 0), "종목을 아직 모를 때");
        }

        private static Texture2D Load(string key)
        {
            var art = Resources.Load<Texture2D>("LobbyArt/" + key);
            Assert.IsNotNull(art, key);
            return art;
        }
    }
}
