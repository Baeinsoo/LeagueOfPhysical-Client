namespace LOP.UI
{
    /// <summary>
    /// 내 위험도가 "맞아서" 올랐는지 가린다 — 맞았을 때만 숫자를 흔든다.
    /// 맞음 = 위험도가 한 번에 크게 오르면서 날아가는 중. 위험 지대의 +1, 남의 몸에 부딪혀 날아감(위험도 그대로),
    /// 재접속·새 몸의 첫 스냅(0 → 실제 값, 날아가지 않음)은 맞음이 아니다. 시간으로 가리지 않아 스냅이 늦게 와도 같다.
    /// </summary>
    public sealed class KnockbackHitShake
    {
        private string entityId;
        private int previous = -1;

        /// <summary>이번 프레임 값을 넣고, 흔들어야 하면 true. 몸이 없으면 entityId null·percent -1.</summary>
        public bool Observe(string entityId, int percent, bool flying)
        {
            if (string.IsNullOrEmpty(entityId) || percent < 0)
            {
                this.entityId = null;
                previous = -1;
                return false;
            }
            bool hit = entityId == this.entityId && flying && KnockbackHudViewModel.IsHit(previous, percent);
            this.entityId = entityId;
            previous = percent;
            return hit;
        }
    }
}
