using UnityEngine;

namespace LOP.UI
{
    /// <summary>
    /// 이동 조이스틱 방식을 기기에 기억한다. 기본은 "따라오기"(브롤스타즈처럼 끝까지 따라온다), 설정에서 "고정"을 고를 수 있다.
    /// </summary>
    public static class MoveStickPrefs
    {
        public const string LockedKey = "lop.controls.moveStickLocked";

        public static bool Locked => PlayerPrefs.GetInt(LockedKey, 0) != 0;

        public static void SetLocked(bool locked) => PlayerPrefs.SetInt(LockedKey, locked ? 1 : 0);

        /// <summary>중심이 처음 누른 자리에서 끌려갈 수 있는 최대 거리. 따라오기면 한도 없음, 고정이면 0.</summary>
        public static float MaxDrift(float radius) => Locked ? 0f : float.PositiveInfinity;
    }
}
