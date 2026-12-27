using UnityEngine;

namespace LOP.UI
{
    /// <summary>활쏘기 조준 감도(%)를 기기에 기억한다. 설정에서 고르고 다음 판부터 쓴다.</summary>
    public static class ArcheryAimPrefs
    {
        public const string SensitivityKey = "lop.archery.sensitivityPercent";
        public const int MinPercent = 50;
        public const int MaxPercent = 200;
        public const int StepPercent = 5;
        public const int DefaultPercent = 100;

        public static int SensitivityPercent => Snap(PlayerPrefs.GetInt(SensitivityKey, DefaultPercent));

        /// <summary>끈 거리에 곱할 배율(100% = 1).</summary>
        public static float Sensitivity => SensitivityPercent / 100f;

        public static void SetSensitivityPercent(int percent) => PlayerPrefs.SetInt(SensitivityKey, Snap(percent));

        /// <summary>범위 안의 가장 가까운 5% 눈금.</summary>
        public static int Snap(int percent)
            => Mathf.Clamp(Mathf.RoundToInt(percent / (float)StepPercent) * StepPercent, MinPercent, MaxPercent);
    }
}
