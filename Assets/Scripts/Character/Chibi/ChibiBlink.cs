namespace LOP
{
    /// <summary>눈 깜박임 때 — 시각과 사람 번호만으로 정한다. 토막 시간마다 한 번, 토막 안의 다른 자리에서 감는다.</summary>
    public static class ChibiBlink
    {
        private const float SlotSeconds = 3.2f;
        private const float ClosedSeconds = 0.12f;
        private const float EarliestInSlot = 0.2f;
        private const float LatestInSlot = 2.6f;

        /// <summary>눈을 뜨고 있고 눈·입이 떨어져 있는 표정만 깜박인다.</summary>
        public static bool CanBlink(ChibiExpression expression) => expression == ChibiExpression.Normal || expression == ChibiExpression.Grin;

        public static bool EyesClosed(float seconds, int seed)
        {
            int slot = (int)System.Math.Floor(seconds / SlotSeconds);
            float start = EarliestInSlot + (LatestInSlot - EarliestInSlot) * Random01(slot, seed);
            float inSlot = seconds - slot * SlotSeconds;
            return inSlot >= start && inSlot < start + ClosedSeconds;
        }

        private static float Random01(int slot, int seed)
        {
            unchecked
            {
                uint h = (uint)slot * 0x9E3779B1u ^ (uint)seed * 0x85EBCA77u;
                h = (h ^ (h >> 15)) * 0x2C1B3C6Du;
                h = (h ^ (h >> 12)) * 0x297A2D39u;
                return (h ^ (h >> 15)) / 4294967296f;
            }
        }
    }
}
