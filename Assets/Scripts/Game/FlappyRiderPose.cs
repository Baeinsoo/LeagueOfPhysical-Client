namespace LOP
{
    /// <summary>새를 탄 기수의 자세 계산. 그림만 돌린다 — 위치는 건드리지 않는다.</summary>
    public static class FlappyRiderPose
    {
        /// <summary>고개를 드는/숙이는 최대 각도(도). 원조 플래피처럼 날갯짓하면 들고 떨어지면 숙인다.</summary>
        public const float MaxTiltDegrees = 25f;

        /// <summary>세로 속도로 정한 기울기. 날갯짓 속도면 +최대, 최대 낙하면 −최대, 그 사이는 비례.</summary>
        public static float TiltDegrees(float verticalSpeed, float flapImpulse, float maxFallSpeed)
        {
            float t = verticalSpeed >= 0f
                ? (flapImpulse > 0f ? verticalSpeed / flapImpulse : 0f)
                : (maxFallSpeed > 0f ? verticalSpeed / maxFallSpeed : 0f);
            if (t > 1f) t = 1f;
            if (t < -1f) t = -1f;
            return t * MaxTiltDegrees;
        }

        /// <summary>출발 전·결승 뒤에는 허리를 펴고 앉는다 — 코스튬이 잘 보이게.</summary>
        public static bool Upright(bool beforeStart, bool finished) => beforeStart || finished;
    }
}
