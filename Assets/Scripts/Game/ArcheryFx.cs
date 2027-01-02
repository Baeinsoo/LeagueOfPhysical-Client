using UnityEngine;

namespace LOP
{
    /// <summary>한 번에 뿜는 색종이 한 묶음. 방향은 고른 구면, 속도·수명·크기는 범위 안, 색은 팔레트에서 고르게.</summary>
    public readonly struct ArcheryFxBurst
    {
        public readonly int Count;
        public readonly float SpeedMin, SpeedMax;
        public readonly float UpBoost;    // 위로 더하는 속도(m/s)
        public readonly float LifeMin, LifeMax;
        public readonly float SizeMin, SizeMax;
        public readonly Color32[] Palette;

        public ArcheryFxBurst(int count, float speedMin, float speedMax, float upBoost,
                              float lifeMin, float lifeMax, float sizeMin, float sizeMax, Color32[] palette)
        {
            Count = count; SpeedMin = speedMin; SpeedMax = speedMax; UpBoost = upBoost;
            LifeMin = lifeMin; LifeMax = lifeMax; SizeMin = sizeMin; SizeMax = sizeMax; Palette = palette;
        }
    }

    /// <summary>한 점에서 <see cref="Grow"/>(m)까지 커지며 사라지는 고리(카메라를 본다).</summary>
    public readonly struct ArcheryFxRing
    {
        public readonly float Seconds, Grow;
        public readonly Color32 Color;

        public ArcheryFxRing(float seconds, float grow, Color32 color)
        {
            Seconds = seconds; Grow = grow; Color = color;
        }

        /// <summary>나온 뒤 t초의 고리. 끝난 뒤엔 거짓. 알파는 1에서 0으로 곧게 준다.</summary>
        public bool At(float t, out float radius, out float alpha)
        {
            float k = Seconds > 0f ? t / Seconds : -1f;
            radius = 0f;
            alpha = 0f;
            if (k < 0f || k > 1f)
            {
                return false;
            }
            radius = Grow * k;
            alpha = 1f - k;
            return true;
        }
    }
}
