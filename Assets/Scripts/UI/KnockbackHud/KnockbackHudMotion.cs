using System.Collections.Generic;
using UnityEngine;

namespace LOP.UI
{
    /// <summary>
    /// HUD가 바뀌는 순간의 짧은 움직임. 평소엔 가만히 있고, 아이템을 줍거나 단계가 오를 때만 통통 튄다.
    /// </summary>
    public static class KnockbackHudMotion
    {
        public enum SlotChange { None, New, LevelUp }

        /// <summary>새 아이템이 튀어 들어오는 시간(초).</summary>
        public const float PickupSeconds = 0.34f;
        /// <summary>단계가 오르거나 필살기가 찼을 때 한 번 튀는 시간(초).</summary>
        public const float PopSeconds = 0.26f;

        // 작게 나타나 크게 튀었다가 살짝 줄어든 뒤 자리 잡는다(시간, 크기, 기울기).
        private static readonly (float t, float scale, float rotation)[] PickupKeys =
        {
            (0f, 0.45f, -14f), (0.11f, 1.3f, 7f), (0.21f, 0.93f, -3f), (PickupSeconds, 1f, 0f),
        };

        public static float PickupScale(float t) => Sample(t, k => k.scale);
        public static float PickupRotation(float t) => Sample(t, k => k.rotation);
        public static bool PickupDone(float t) => t >= PickupSeconds;

        private static float Sample(float t, System.Func<(float t, float scale, float rotation), float> pick)
        {
            if (t <= PickupKeys[0].t) return pick(PickupKeys[0]);
            for (int i = 1; i < PickupKeys.Length; i++)
            {
                if (t <= PickupKeys[i].t)
                {
                    float u = (t - PickupKeys[i - 1].t) / (PickupKeys[i].t - PickupKeys[i - 1].t);
                    return Mathf.Lerp(pick(PickupKeys[i - 1]), pick(PickupKeys[i]), Mathf.SmoothStep(0f, 1f, u));
                }
            }
            return pick(PickupKeys[PickupKeys.Length - 1]);
        }

        /// <summary>진행(0~1) 동안 1 → peak → 1. 범위 밖은 1.</summary>
        public static float Pop(float progress, float peak)
        {
            if (progress <= 0f || progress >= 1f) return 1f;
            return 1f + (peak - 1f) * Mathf.Sin(progress * Mathf.PI);
        }

        /// <summary>
        /// 칸마다 무엇이 바뀌었나. before가 null이면 판에 들어와 처음 그리는 것이라 튀지 않는다.
        /// </summary>
        public static SlotChange[] Changes(IReadOnlyList<KnockbackItemSlot> before, IReadOnlyList<KnockbackItemSlot> after)
        {
            var result = new SlotChange[after.Count];
            if (before == null) return result;
            for (int i = 0; i < after.Count; i++)
            {
                int previous = -1;
                for (int j = 0; j < before.Count; j++)
                {
                    if (before[j].Kind == after[i].Kind) { previous = before[j].Level; break; }
                }
                if (previous < 0) result[i] = SlotChange.New;
                else if (after[i].Level > previous) result[i] = SlotChange.LevelUp;
            }
            return result;
        }
    }
}
