using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    /// <summary>종목·경기장 그림. 종목 아이콘은 그린 그림, 경기장 고르기와 로딩 화면은 실제 게임 장면이다.</summary>
    internal static class LobbyArtwork
    {
        internal static string SportKey(int gameId) => gameId switch
        {
            5 => "Bow", 6 => "Flight", 7 => "Coin", 8 => "Dive",
            9 => "Dodge", 10 => "Horse", 11 or 12 => "Knockback",
            13 => "Cards", 14 => "Grab", _ => "Arena"
        };

        //  찍어 둔 장면이 없는 경기장은 null — 종목 그림으로 대신한다.
        private static string SceneKey(int mapId) => mapId switch
        {
            2 => "Flappy", 3 => "Coin", 7 or 28 => "Archery", 8 => "Dodge", 12 => "Sky",
            15 or 16 => "Lava", 20 => "Cards", 21 or 22 => "Crack", 23 => "Spin",
            24 => "Jar", 25 or 26 => "Arcade", 27 => "Palm", _ => null
        };

        /// <summary>경기장 고르기용 — 주인공이 가운데.</summary>
        internal static string MapKey(int gameId, int mapId) =>
            SceneKey(mapId) is string scene ? $"Map/{scene}Chip" : SportKey(gameId);

        /// <summary>로딩 화면용 — 왼쪽은 글자 자리라 주인공이 오른쪽.</summary>
        internal static string LoadingKey(int gameId, int mapId) =>
            SceneKey(mapId) is string scene ? $"Map/{scene}" : SportKey(gameId);

        public static void ApplySport(VisualElement target, int gameId) => Set(target, SportKey(gameId));
        public static void ApplyMap(VisualElement target, int gameId, int mapId) => Set(target, MapKey(gameId, mapId));
        public static void ApplyLoading(VisualElement target, int gameId, int mapId) => Set(target, LoadingKey(gameId, mapId));

        private static void Set(VisualElement target, string key)
        {
            var art = Resources.Load<Texture2D>("LobbyArt/" + key);
            if (target is KitPlate plate) plate.SetArt(art);
            else target.style.backgroundImage = art;
        }
    }
}
