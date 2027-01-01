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
    /// 프리팹 하나에 두 캐릭터의 부위(머리·머리카락·살·윗옷·바지·신발·고글)가 함께 들어 있고, 고른 것만 켠다 — 뼈대·크기·판정은 같다.
    /// 어느 부위의 어느 것인지는 렌더러 이름(Head_Boy, Hair_Girl …)으로 가른다. 프리팹은 서버도 로드해서 스크립트를 붙일 수 없기 때문이다.
    /// </summary>
    public static class ChibiBodyStyles
    {
        /// <summary>고를 수 있는 캐릭터 전부, 보이는 순서대로. 첫 고르기 화면과 라커룸이 이 목록을 쓴다.</summary>
        public static readonly System.Collections.Generic.IReadOnlyList<ChibiBodyStyle> All = new[] { ChibiBodyStyle.Boy, ChibiBodyStyle.Girl };

        /// <summary>0(모름)·없는 번호는 소년 — 프리팹이 켜 둔 기본과 같다.</summary>
        public static ChibiBodyStyle Resolve(int id) => id == (int)ChibiBodyStyle.Girl ? ChibiBodyStyle.Girl : ChibiBodyStyle.Boy;

        public static string AssetNameOf(ChibiBodyStyle style) => style == ChibiBodyStyle.Girl ? "Girl" : "Boy";

        public static string SuffixOf(ChibiBodyStyle style) => "_" + AssetNameOf(style);

        /// <summary>그 캐릭터의 원래 부위들. 고글은 소년만 쓴다.</summary>
        public static ChibiParts OriginalParts(ChibiBodyStyle style)
        {
            string name = AssetNameOf(style);
            return new ChibiParts(name, name, name, style == ChibiBodyStyle.Boy ? name : null);
        }

        public static string NameOf(ChibiBodyStyle style) => style == ChibiBodyStyle.Girl ? "소녀" : "소년";

        /// <summary>
        /// 그 캐릭터가 처음부터 가진 색 — 그림에 칠해진 그 구역의 평균색. 옷·머리·피부를 따로 고르지 않은 사람은 이 색으로 그린다.
        /// 셰이더는 "고른 색 − 이 색"만큼만 바꾸므로(재질의 _Own*Color), 그림을 바꾸면 이 값도 다시 재고 프리팹을 다시 만든다.
        /// </summary>
        public static ChibiColors DefaultColors(ChibiBodyStyle style) => style == ChibiBodyStyle.Girl ? GirlColors : BoyColors;

        /// <summary>그 머리 모양 그림에 칠해진 머리색. 모르는 모양이면 null.</summary>
        public static Color? DefaultHairColor(string hairAsset)
        {
            foreach (var style in All) if (AssetNameOf(style) == hairAsset) return DefaultColors(style).Hair;
            return null;
        }

        private static readonly ChibiColors BoyColors = new ChibiColors(
            top: Rgb(49, 67, 205), skin: Rgb(249, 191, 174), hair: Rgb(45, 46, 139), bottom: Rgb(45, 64, 197));

        private static readonly ChibiColors GirlColors = new ChibiColors(
            top: Rgb(228, 214, 239), skin: Rgb(249, 193, 178), hair: Rgb(175, 93, 69), bottom: Rgb(96, 67, 174));

        public static void Apply(GameObject visual, ChibiBodyStyle style) => Apply(visual, OriginalParts(style));

        /// <summary>그 부위들만 켠다. 이 몸에 없는 얼굴·머리 모양이면 몸의 원래 것을 켠다 — 머리 없는 몸이 되지 않게.</summary>
        public static void Apply(GameObject visual, ChibiParts parts)
        {
            var renderers = visual.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            string face = Has(renderers, "Head_" + parts.Face) ? parts.Face : parts.Body;
            string hair = Has(renderers, "Hair_" + parts.Hair) ? parts.Hair : parts.Body;
            foreach (var r in renderers)
            {
                int split = r.name.IndexOf('_');
                if (split < 0) continue;
                string want;
                switch (r.name.Substring(0, split))
                {
                    case "Head": want = face; break;
                    case "Hair": want = hair; break;
                    case "Goggles": want = parts.Goggles; break;
                    case "Skin": case "Top": case "Bottom": case "Shoes": want = parts.Body; break;
                    default: continue;
                }
                r.gameObject.SetActive(r.name.Substring(split + 1) == want);
            }
            MatchBrowsToHair(renderers, face, hair);
        }

        //  눈썹은 머리 재질이 칠한다 — 다른 캐릭터의 머리카락을 얹으면 그 머리카락 색으로 맞춘다. 색을 입히는 모드는 뒤이어 덮어쓴다.
        private static void MatchBrowsToHair(SkinnedMeshRenderer[] renderers, string face, string hair)
        {
            if (!(DefaultHairColor(hair) is Color color)) return;
            foreach (var r in renderers)
            {
                if (r.name != "Head_" + face) continue;
                var block = new MaterialPropertyBlock();
                r.GetPropertyBlock(block);
                block.SetColor("_HairColor", color);
                r.SetPropertyBlock(block);
            }
        }

        private static bool Has(SkinnedMeshRenderer[] renderers, string name)
        {
            foreach (var r in renderers) if (r.name == name) return true;
            return false;
        }

        /// <summary>그 캐릭터의 부위(머리는 "Head"). 켜져 있으면(<c>activeSelf</c>) 지금 쓰는 것이다. 없는 몸이면 null.</summary>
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
