namespace LOP
{
    /// <summary>새를 탄 기수의 자세 계산. 그림만 돌린다 — 위치는 건드리지 않는다. 기울기 식은 시뮬과 같다.</summary>
    public static class FlappyRiderPose
    {
        /// <summary>고개를 드는/숙이는 최대 각도(도) — 시뮬 기울기와 같은 값.</summary>
        public const float MaxTiltDegrees = FlappyTilt.MaxDegrees;

        /// <summary>세로 속도로 정한 기울기 — 시뮬과 같은 식(<see cref="FlappyTilt.Target"/>).</summary>
        public static float TiltDegrees(float verticalSpeed, float flapImpulse, float maxFallSpeed)
            => FlappyTilt.Target(verticalSpeed, flapImpulse, maxFallSpeed);

        /// <summary>출발 전·결승 뒤에는 허리를 펴고 앉는다 — 코스튬이 잘 보이게.</summary>
        public static bool Upright(bool beforeStart, bool finished) => beforeStart || finished;
    }
}
