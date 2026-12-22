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
    /// 프리팹 하나에 두 캐릭터의 그림(몸 재질·머리·고글)이 함께 들어 있고, 고른 쪽만 켠다 — 뼈대·크기·판정은 같다.
    /// 어느 쪽 그림인지는 렌더러 이름 끝(_Boy / _Girl)으로 가른다. 프리팹은 서버도 로드해서 스크립트를 붙일 수 없기 때문이다.
    /// </summary>
    public static class ChibiBodyStyles
    {
        /// <summary>0(모름)·없는 번호는 소년 — 프리팹이 켜 둔 기본과 같다.</summary>
        public static ChibiBodyStyle Resolve(int id) => id == (int)ChibiBodyStyle.Girl ? ChibiBodyStyle.Girl : ChibiBodyStyle.Boy;

        public static string SuffixOf(ChibiBodyStyle style) => style == ChibiBodyStyle.Girl ? "_Girl" : "_Boy";

        public static string NameOf(ChibiBodyStyle style) => style == ChibiBodyStyle.Girl ? "소녀" : "소년";

        /// <summary>그 캐릭터가 처음부터 가진 색. 옷·머리·피부를 따로 고르지 않은 사람은 이 색으로 그린다.</summary>
        public static ChibiColors DefaultColors(ChibiBodyStyle style) => style == ChibiBodyStyle.Girl ? GirlColors : BoyColors;

        private static readonly ChibiColors BoyColors = new ChibiColors(
            top: Rgb(54, 70, 220), skin: Rgb(252, 186, 154), hair: Rgb(58, 72, 224), bottom: Rgb(54, 70, 220));

        private static readonly ChibiColors GirlColors = new ChibiColors(
            top: Rgb(238, 235, 247), skin: Rgb(252, 186, 154), hair: Rgb(196, 106, 68), bottom: Rgb(66, 62, 158));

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

        private static Color Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);
    }
}
