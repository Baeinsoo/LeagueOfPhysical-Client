using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>절벽 양궁의 사람 색 — 내 화면에서 나는 늘 노랑이고, 남들은 명단 순서대로 나머지 색을 쓴다.</summary>
    public static class ArcheryPlankColors
    {
        public static readonly Color Mine = ArcheryShapeBuilder.Hex("#FFD23E");

        private static readonly Color[] Others =
        {
            ArcheryShapeBuilder.Hex("#FF5A4E"), ArcheryShapeBuilder.Hex("#2F8DF0"), ArcheryShapeBuilder.Hex("#36B86A"),
            ArcheryShapeBuilder.Hex("#A463E8"), ArcheryShapeBuilder.Hex("#FF8A2B"), ArcheryShapeBuilder.Hex("#19C3C9"),
            ArcheryShapeBuilder.Hex("#FF6FB0"),
        };

        public static Color Of(IReadOnlyList<string> roster, string id, string me)
        {
            if (id == me)
            {
                return Mine;
            }
            int at = 0;
            for (int i = 0; i < roster.Count; i++)   // 매 프레임 여러 번 불린다 — foreach는 부를 때마다 메모리를 쓴다
            {
                string other = roster[i];
                if (other == id)
                {
                    return Others[at % Others.Length];
                }
                if (other != me) { at++; }
            }
            return Color.white;   // 판 중간에 나간 사람
        }
    }
}
