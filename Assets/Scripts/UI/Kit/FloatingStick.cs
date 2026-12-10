using UnityEngine;

namespace LOP.UI
{
    /// <summary>
    /// 떠 있는 조이스틱: 손가락이 원 밖으로 나가면 중심이 손가락 쪽으로 끌려온다.
    /// 중심을 고정해 두면 원 밖으로 밀었던 거리만큼 되돌아와야 반대 입력이 나와, 방향을 꺾을 때 유격이 생긴다.
    /// 다만 끝없이 따라오면 엄지가 화면 가운데까지 흘러가므로, 중심은 처음 누른 자리에서 <c>maxDrift</c>까지만 간다.
    /// </summary>
    public static class FloatingStick
    {
        /// <summary>
        /// origin을 필요하면 손가락 쪽으로 옮기고(처음 누른 자리 anchor에서 maxDrift 안으로), −1~1 스틱 값(UI 좌표 그대로, y 아래가 양수)을 돌려준다.
        /// maxDrift가 0이면 중심이 고정된다.
        /// </summary>
        public static Vector2 Follow(ref Vector2 origin, Vector2 anchor, Vector2 finger, float radius, float maxDrift)
        {
            Vector2 delta = finger - origin;
            if (delta.magnitude > radius)
            {
                origin = finger - delta.normalized * radius;
            }
            Vector2 drift = origin - anchor;
            if (drift.magnitude > maxDrift)
            {
                origin = anchor + drift.normalized * maxDrift;
            }
            return Vector2.ClampMagnitude((finger - origin) / radius, 1f);
        }
    }
}
