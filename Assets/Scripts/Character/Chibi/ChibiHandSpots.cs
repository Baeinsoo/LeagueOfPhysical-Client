using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 손에 물건을 쥐이는 자리. 몸 프리팹이 손 뼈 아래에 손바닥 자리(<see cref="GripName"/>)를 둔다 —
    /// 손 뼈는 손목에 있어서 거기에 붙이면 물건이 손목에 꿰인다.
    /// </summary>
    public static class ChibiHandSpots
    {
        /// <summary>쥔 손 안. 막대를 쥐면 위(로컬 +Y, 엄지 쪽)로 뻗고, 앞(로컬 +Z)은 손바닥이 보는 쪽.</summary>
        public const string GripName = "Grip";

        /// <summary>자리가 없는 몸(기사 등)은 손 뼈를 그대로 준다.</summary>
        public static Transform Grip(Transform hand)
        {
            var spot = hand != null ? hand.Find(GripName) : null;
            return spot != null ? spot : hand;
        }
    }
}
