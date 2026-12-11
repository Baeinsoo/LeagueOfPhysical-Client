using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 보호막을 보일지 정한다(그림 없는 규칙). 막은 뒤에는 그 몸이 새 방패를 주울 때까지 끈다 — 막음보다 낡은 스냅샷이
    /// "방패 있음"을 잠깐 되돌려 놓아도 다시 켜지지 않게. 서버가 아직 확인하지 않은 내 몸 예측 막음은 잠깐만 끈다.
    /// </summary>
    public sealed class KnockbackShieldBubbleRule
    {
        /// <summary>
        /// 내 예측 막음을 서버가 확인해 주길 기다리는 시간. 넉넉한 왕복 시간보다 길다 — 이 안에 확인이 안 오면
        /// 예측이 틀렸다(서버에선 막지 않았다)고 보고 방패를 다시 보인다.
        /// </summary>
        public const float UnconfirmedGraceSeconds = 1f;

        private const int ShardCount = 6;

        private readonly Dictionary<string, (bool confirmed, float since)> blocked = new Dictionary<string, (bool, float)>();

        public bool Shows(string id, KnockbackSkill skill, bool eliminated, float now)
        {
            if (skill != KnockbackSkill.Shield || eliminated) return false;
            if (!blocked.TryGetValue(id, out var b)) return true;
            return !b.confirmed && now >= b.since + UnconfirmedGraceSeconds;
        }

        public void OnBlocked(string id, bool confirmed, float now)
        {
            if (blocked.TryGetValue(id, out var b) && b.confirmed) return;
            blocked[id] = (confirmed, now);
        }

        public void OnShieldPicked(string id) => blocked.Remove(id);

        /// <summary>깨진 보호막 조각 여섯이 튀는 방향(위로 조금 들림). 탄이 날아가던 쪽으로 더 많이 튄다.</summary>
        public static Vector3[] ShardDirections(Vector2 shotDirection)
        {
            var forward = shotDirection.sqrMagnitude > 1e-6f ? shotDirection.normalized : Vector2.up;
            var dirs = new Vector3[ShardCount];
            for (int i = 0; i < ShardCount; i++)
            {
                //  앞쪽 반원에 넷, 뒤쪽에 둘.
                float angle = i < 4 ? Mathf.Lerp(-70f, 70f, i / 3f) : (i == 4 ? 140f : -140f);
                float rad = angle * Mathf.Deg2Rad;
                var flat = new Vector2(forward.x * Mathf.Cos(rad) - forward.y * Mathf.Sin(rad),
                                       forward.x * Mathf.Sin(rad) + forward.y * Mathf.Cos(rad));
                dirs[i] = new Vector3(flat.x, 0.6f, flat.y).normalized;
            }
            return dirs;
        }
    }
}
