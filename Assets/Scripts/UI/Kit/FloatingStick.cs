using UnityEngine;

namespace LOP.UI
{
    /// <summary>
    /// 떠 있는 조이스틱: 손가락이 원 밖으로 나가면 중심이 손가락 쪽으로 끌려온다.
    /// 중심을 고정해 두면 원 밖으로 밀었던 거리만큼 되돌아와야 반대 입력이 나와, 방향을 꺾을 때 유격이 생긴다.
    /// </summary>
    public static class FloatingStick
    {
        /// <summary>origin을 필요하면 손가락 쪽으로 옮기고, −1~1 스틱 값(UI 좌표 그대로, y 아래가 양수)을 돌려준다.</summary>
        public static Vector2 Follow(ref Vector2 origin, Vector2 finger, float radius)
        {
            Vector2 delta = finger - origin;
            if (delta.magnitude > radius)
            {
                origin = finger - delta.normalized * radius;
                delta = finger - origin;
            }
            return delta / radius;
        }
    }
}
