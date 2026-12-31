using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>선수 명단·색·이름.</summary>
    public static class ArcheryShootOffResultLayout
    {
        private static readonly Color[] Palette =
        {
            new Color(1f, 0x4F / 255f, 0x5E / 255f),
            new Color(0x2E / 255f, 0xC4 / 255f, 0xA6 / 255f),
            new Color(0x6C / 255f, 0x63 / 255f, 0xFF / 255f),
            new Color(0xF5 / 255f, 0x9E / 255f, 0x0B / 255f),
            //  투석기는 최대 8명이 한 사대에 서고 "누가 맞혔나"를 색으로 읽는다 — 앞 넷(한 발 승부)은 그대로 둔다.
            new Color(0x38 / 255f, 0xBD / 255f, 0xF8 / 255f),
            new Color(0xF4 / 255f, 0x72 / 255f, 0xB6 / 255f),
            new Color(0xA3 / 255f, 0xE6 / 255f, 0x35 / 255f),
            new Color(0xC0 / 255f, 0x84 / 255f, 0x57 / 255f),
        };

        //  엔티티 id 순서 — 누구 화면에서 줄 세워도 같은 순서다(서는 자리와는 별개다, 자리는 라운드마다 돈다).
        public static List<string> Roster(IEnumerable<string> ids)
        {
            var list = new List<string>(ids);
            list.Sort(string.CompareOrdinal);
            return list;
        }

        public static Color ColorOf(IReadOnlyList<string> roster, string id)
        {
            for (int i = 0; i < roster.Count; i++)
            {
                if (roster[i] == id)
                {
                    return Palette[i % Palette.Length];
                }
            }
            return Color.white;   // 판 중간에 나간 사람
        }

        /// <summary>룩(표시 이름)이 있으면 그 이름, 없으면 명단 서수로 "{n}P 선수".</summary>
        public static string NameOf(GameFramework.World.EntityRegistry registry, IReadOnlyList<string> roster, string id)
        {
            int at = -1;
            for (int i = 0; i < roster.Count; i++)
            {
                if (roster[i] == id)
                {
                    at = i;
                    break;
                }
            }
            string fallback = at >= 0 ? $"{at + 1}P 선수" : "선수";
            return PlayerNames.For(registry, id, fallback);
        }
    }
}
