using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 패러세일 글라이더의 치수(치비 뿌리 기준, 미터). 패러세일 동작의 두 손, 캐노피 프리팹, 코드로 긋는 손잡이·줄이 모두 이 값을 따른다.
    /// </summary>
    public static class SkydiveGliderLook
    {
        /// <summary>캐노피 아트 프리팹의 어드레서블 주소(= 에셋 경로).</summary>
        public const string Address = "Assets/Art/Items/Skydive/SD_Glider.prefab";

        /// <summary>
        /// 손잡이 막대 가운데 — 가슴 앞, 턱 아래. 글라이더 루트가 여기 붙는다.
        /// 머리 위가 아닌 이유: 치비는 머리가 크고(정수리 1.40m, 머리카락 좌우 ±0.48m) 팔이 짧아 손을 끝까지 올려도 0.97m — 머리카락 속이다.
        /// </summary>
        public static readonly Vector3 GliderGrip = new Vector3(0f, 0.70f, 0.17f);

        /// <summary>두 손 사이 거리의 반. 왼손은 −x, 오른손은 +x.</summary>
        public const float GripHalfWidth = 0.155f;

        /// <summary>손잡이 막대 길이의 반. 손보다 넓어서, 양 끝에서 올라가는 줄이 머리카락(±0.48m) 바깥을 지난다.</summary>
        public const float BarHalfLength = 0.55f;

        /// <summary>캐노피 좌우 폭. 줄이 머리 옆을 지나 올라가도록 머리보다 넓게.</summary>
        public const float CanopySpan = 1.4f;

        /// <summary>손잡이에서 캐노피 아랫면까지 높이 — 캐노피가 정수리(1.40m)보다 0.15m 위에 오게.</summary>
        public const float CanopyHeightAboveGrip = 0.85f;
    }
}
