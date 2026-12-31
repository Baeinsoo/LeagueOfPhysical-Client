using UnityEngine;

namespace LOP
{
    /// <summary>계정이 고르는 캐릭터(<see cref="CharacterAppearance.BodyStyleId"/>). 번호는 저장·전송되는 값이라 바꾸지 않는다.</summary>
    public enum ChibiBodyStyle
    {
        Boy = 1,
        Girl = 2,
    }

    /// <summary>
    /// 프리팹 하나에 두 캐릭터의 부위(머리·머리카락·살·윗옷·바지·신발·고글)가 함께 들어 있고, 고른 쪽만 켠다 — 뼈대·크기·판정은 같다.
    /// 어느 쪽 그림인지는 렌더러 이름 끝(_Boy / _Girl)으로 가른다. 프리팹은 서버도 로드해서 스크립트를 붙일 수 없기 때문이다.
    /// </summary>
    public static class ChibiBodyStyles
    {
        /// <summary>고를 수 있는 캐릭터 전부, 보이는 순서대로. 첫 고르기 화면과 라커룸이 이 목록을 쓴다.</summary>
        public static readonly System.Collections.Generic.IReadOnlyList<ChibiBodyStyle> All = new[] { ChibiBodyStyle.Boy, ChibiBodyStyle.Girl };

        /// <summary>0(모름)·없는 번호는 소년 — 프리팹이 켜 둔 기본과 같다.</summary>
        public static ChibiBodyStyle Resolve(int id) => id == (int)ChibiBodyStyle.Girl ? ChibiBodyStyle.Girl : ChibiBodyStyle.Boy;

        public static string SuffixOf(ChibiBodyStyle style) => style == ChibiBodyStyle.Girl ? "_Girl" : "_Boy";

        public static string NameOf(ChibiBodyStyle style) => style == ChibiBodyStyle.Girl ? "소녀" : "소년";

        /// <summary>
        /// 그 캐릭터가 처음부터 가진 색 — 그림에 칠해진 그 구역의 평균색. 옷·머리·피부를 따로 고르지 않은 사람은 이 색으로 그린다.
        /// 셰이더는 "고른 색 − 이 색"만큼만 바꾸므로(재질의 _Own*Color), 그림을 바꾸면 이 값도 다시 재고 프리팹을 다시 만든다.
        /// </summary>
        public static ChibiColors DefaultColors(ChibiBodyStyle style) => style == ChibiBodyStyle.Girl ? GirlColors : BoyColors;

        private static readonly ChibiColors BoyColors = new ChibiColors(
            top: Rgb(49, 67, 205), skin: Rgb(249, 191, 174), hair: Rgb(45, 46, 139), bottom: Rgb(45, 64, 197));

        private static readonly ChibiColors GirlColors = new ChibiColors(
            top: Rgb(228, 214, 239), skin: Rgb(249, 193, 178), hair: Rgb(175, 93, 69), bottom: Rgb(96, 67, 174));

        public static void Apply(GameObject visual, ChibiBodyStyle style)
        {
            string on = SuffixOf(style);
            string off = SuffixOf(style == ChibiBodyStyle.Girl ? ChibiBodyStyle.Boy : ChibiBodyStyle.Girl);
            foreach (var r in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (r.name.EndsWith(on, System.StringComparison.Ordinal)) r.gameObject.SetActive(true);
                else if (r.name.EndsWith(off, System.StringComparison.Ordinal)) r.gameObject.SetActive(false);
            }
        }

        /// <summary>그 캐릭터의 부위(머리는 "Head"). 켜져 있으면(<c>activeSelf</c>) 지금 입은 캐릭터다. 없는 몸이면 null.</summary>
        public static Transform PartOf(GameObject visual, string part, ChibiBodyStyle style)
        {
            string name = part + SuffixOf(style);
            foreach (var r in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (r.name == name) return r.transform;
            }
            return null;
        }

        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);
    }
}
