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

        //  젤다 휠처럼 바닥나 갈 때 고리가 흐려지지 않고 초록·빨강을 번갈아 낸다. 한 번 도는 데 걸리는 초.
        public const float BlinkPeriod = 0.5f;

        /// <summary>
        /// 지금 빨강으로 그릴지. 탈진이면 늘 빨강, 경고면 주기의 앞 절반은 빨강·뒤 절반은 초록, 둘 다 아니면 초록.
        /// </summary>
        public static bool ShowAlertColor(bool exhausted, bool warning, float clock)
            => exhausted || (warning && UnityEngine.Mathf.Repeat(clock, BlinkPeriod) < BlinkPeriod * 0.5f);

        //  땅에서 차는 건 한 번에 조금씩이다. 이만큼 한꺼번에 오르면 되살아나기·결승처럼 한 번에 다 채운 것이다.
        public const float InstantRefill = 0.5f;

        /// <summary>
        /// 왕눈처럼 한 번 바닥나면 다 찰 때까지 탈진이다 — 그동안 고리는 빨강으로 찬다.
        /// 한 번에 다 채워진 경우(되살아나기 등)는 그 순간 풀린다 — 곧바로 다시 써서 100%를 못 볼 수 있다.
        /// </summary>
        public static bool Exhausted(bool wasExhausted, float previousRatio, float ratio)
            => ratio <= 0f || (wasExhausted && ratio < 1f && ratio - previousRatio < InstantRefill);

        //  왕눈 패러세일 화면처럼 머리 왼쪽 위(머리 크기의 1.3배 옆, 정수리보다 조금 위).
        //  화면(카메라) 기준이라 몸이 어디를 보든, 다이브로 눕든 머리 옆에 붙는다.
        public const float LeftOfHead = 1.3f;
        public const float AboveCrown = 0.25f;

        /// <summary>고리 중심의 월드 자리. <paramref name="crown"/>은 정수리, 나머지는 카메라의 오른쪽·위 방향.</summary>
        public static UnityEngine.Vector3 Anchor(UnityEngine.Vector3 crown, UnityEngine.Vector3 cameraRight, UnityEngine.Vector3 cameraUp)
            => crown - cameraRight * LeftOfHead + cameraUp * AboveCrown;
    }
}
