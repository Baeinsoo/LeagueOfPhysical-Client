using UnityEngine;

namespace LOP
{
    /// <summary>아이템·캡슐·필살기 그림의 이름·색·시간 식. 화면(뷰)과 시험이 같은 식을 쓴다.</summary>
    public static class KnockbackItemDisplay
    {
        public const float BlinkSeconds = 3f;
        public const float BlinkPerSecond = 3f;
        public const float BurstSeconds = 0.35f;
        public const float SlamFlashSeconds = 0.4f;

        public static string NameOf(KnockbackItemKind kind)
        {
            switch (kind)
            {
                case KnockbackItemKind.Speed: return "속도";
                case KnockbackItemKind.Range: return "사거리";
                case KnockbackItemKind.Ammo: return "탄 +1";
                case KnockbackItemKind.OneUp: return "되살아남";
                case KnockbackItemKind.Bomb: return "폭탄";
                default: return "";
            }
        }

        public static Color ColorOf(KnockbackItemKind kind)
        {
            switch (kind)
            {
                case KnockbackItemKind.Speed: return new Color(0.3f, 0.8f, 1f);
                case KnockbackItemKind.Range: return new Color(0.4f, 1f, 0.45f);
                case KnockbackItemKind.Ammo: return new Color(1f, 0.85f, 0.2f);
                case KnockbackItemKind.OneUp: return new Color(1f, 0.45f, 0.75f);
                case KnockbackItemKind.Bomb: return new Color(1f, 0.45f, 0.1f);
                default: return Color.white;
            }
        }

        /// <summary>사라지기 3초 전부터 깜박인다. 깜박이는 동안 켜진 구간이면 true.</summary>
        public static bool BlinkOn(double renderTick, long expireTick, float tickInterval)
        {
            float remaining = (float)((expireTick - renderTick) * tickInterval);
            if (remaining > BlinkSeconds) return true;
            return ((int)(Mathf.Max(0f, remaining) * BlinkPerSecond * 2f) & 1) == 0;
        }

        /// <summary>그 틱에 바닥에 있는 아이템인가(떨어진 틱 이상, 사라지는 틱 미만).</summary>
        public static bool IsOnFloor(double renderTick, long dropTick, long expireTick)
            => renderTick >= dropTick && renderTick < expireTick;

        /// <summary>필살기를 드는 동안 0 → 1. 든 틱 전은 0, 터지는 틱 이후는 1.</summary>
        /// <summary>
        /// 필살기를 몇 틱 시점으로 그릴지. 내 것은 내 예측 시계, 남의 것은 남의 몸을 그리는 보간 시계(초)를 틱으로 바꾼 값 —
        /// 고리가 몸을 따라가니 같은 시계여야 예고가 몸과 함께 보인다. 간격을 모르면 내 시계를 쓴다.
        /// </summary>
        public static double SuperRenderTick(bool mine, double ownRenderTick, double remoteRenderSeconds, double secondsPerTick)
            => mine || secondsPerTick <= 0d ? ownRenderTick : remoteRenderSeconds / secondsPerTick;

        public static float WindupProgress01(double renderTick, long startTick, long slamTick)
        {
            if (slamTick <= startTick) return renderTick >= slamTick ? 1f : 0f;
            return (float)System.Math.Max(0d, System.Math.Min(1d, (renderTick - startTick) / (slamTick - startTick)));
        }

        /// <summary>터진 순간 1에서 0으로 줄어드는 번쩍임 세기. 터지기 전이나 끝난 뒤는 0.</summary>
        public static float SlamFlash01(double renderTick, long slamTick, float tickInterval)
        {
            double seconds = (renderTick - slamTick) * tickInterval;
            if (seconds < 0d || seconds >= SlamFlashSeconds) return 0f;
            return 1f - (float)(seconds / SlamFlashSeconds);
        }

        /// <summary>머리 위 표시: 되살아남 ✚, 폭탄 ●, 필살기 준비 ★. 없으면 빈 글자.</summary>
        public static string HeadMarks(bool oneUp, bool hasBomb, bool superReady)
            => (oneUp ? "✚" : "") + (hasBomb ? "●" : "") + (superReady ? "★" : "");

        /// <summary>스탯 점: 찬 단계 ●, 빈 단계 ○.</summary>
        public static string Pips(int level, int max)
        {
            level = Mathf.Clamp(level, 0, max);
            return new string('●', level) + new string('○', max - level);
        }

        /// <summary>들고 있는 스킬 이름. 없으면 빈 글자.</summary>
        public static string SkillName(bool oneUp, bool hasBomb) => oneUp ? "되살아남" : hasBomb ? "폭탄" : "";
    }
}
