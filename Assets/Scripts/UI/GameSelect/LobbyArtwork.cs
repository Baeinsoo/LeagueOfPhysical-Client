using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.UI
{
    // 표시 순서와 무관하게 마스터데이터 ID로 찾는다. 새 맵은 해당 종목 그림으로 대체한다.
    internal static class LobbyArtwork
    {
        private static string Sport(int id) => id switch
        {
            5 => "Bow", 6 => "Flight", 7 => "Coin", 8 => "Dive",
            9 => "Dodge", 10 => "Horse", 11 or 12 => "Knockback",
            13 => "Cards", 14 => "Grab", _ => "Arena"
        };

        public static void Apply(VisualElement target, int gameId, int mapId = 0)
        {
            string key = mapId switch
            {
                2 => "Flappy", 7 => "Archery", 13 => "Catapult",
                15 or 16 => "Lava", 21 or 22 => "Crack", 25 or 26 => "Arcade",
                24 => "Wall", 27 => "Palm", _ => Sport(gameId)
            };
            var art = Resources.Load<Texture2D>("LobbyArt/" + key);
            if (target is KitPlate plate) plate.SetArt(art);
            else target.style.backgroundImage = art;
        }
    }
}
