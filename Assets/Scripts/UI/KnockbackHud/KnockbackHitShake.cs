namespace LOP.UI
{
    /// <summary>
    /// 내 위험도가 "맞아서" 올랐는지 가린다 — 맞았을 때만 숫자를 흔든다.
    /// 몸이 새로 생기거나(되살아남·재접속) 사라졌다 돌아오면 처음 잠깐은 흔들지 않는다:
    /// 몸은 위험도 0으로 먼저 생기고 다음 프레임 첫 스냅이 진짜 값을 넣는데, 그 차이는 맞은 게 아니다.
    /// </summary>
    public sealed class KnockbackHitShake
    {
        /// <summary>몸이 생긴 뒤 이만큼은 오르는 것을 맞음으로 보지 않는다(첫 스냅이 들어오는 시간보다 넉넉히).</summary>
        public const float SettleSeconds = 0.5f;

        private string entityId;
        private int previous = -1;
        private float settledAt;

        /// <summary>이번 프레임 값을 넣고, 흔들어야 하면 true.</summary>
        public bool Observe(string entityId, int percent, float time)
        {
            if (string.IsNullOrEmpty(entityId) || percent < 0)
            {
                this.entityId = null;
                previous = -1;
                return false;
            }
            if (entityId != this.entityId || previous < 0)
            {
                this.entityId = entityId;
                previous = percent;
                settledAt = time + SettleSeconds;
                return false;
            }
            bool hit = time >= settledAt && KnockbackHudViewModel.IsHit(previous, percent);
            previous = percent;
            return hit;
        }
    }
}
