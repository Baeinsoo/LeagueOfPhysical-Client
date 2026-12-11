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
    }
}
