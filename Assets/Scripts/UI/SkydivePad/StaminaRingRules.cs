namespace LOP.UI
{
    /// <summary>스태미나 고리를 언제 보이고 언제 경고색으로 바꿀지 정한다(순수 규칙).</summary>
    public static class StaminaRingRules
    {
        // 가득 찬 뒤에도 이만큼은 보여 줘서 "다 찼다"를 확인하게 한다(초).
        public const float LingerAfterFull = 0.8f;
        public const float WarningBelow = 0.25f;

        public static bool Visible(float ratio, bool gliding, float sinceFull)
            => gliding || ratio < 1f || sinceFull < LingerAfterFull;

        public static bool Warning(float ratio) => ratio < WarningBelow;

        //  젤다처럼 머리 바로 오른쪽 옆 — 화면(카메라) 기준이라 몸이 어디를 보든, 다이브로 눕든 머리 옆에 붙는다.
        public const float BesideHead = 0.8f;
        public const float BelowCrown = 0.35f;

        /// <summary>고리 중심의 월드 자리. <paramref name="crown"/>은 정수리, 나머지는 카메라의 오른쪽·위 방향.</summary>
        public static UnityEngine.Vector3 Anchor(UnityEngine.Vector3 crown, UnityEngine.Vector3 cameraRight, UnityEngine.Vector3 cameraUp)
            => crown + cameraRight * BesideHead - cameraUp * BelowCrown;
    }
}
