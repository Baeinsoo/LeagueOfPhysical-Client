using UnityEngine;

namespace LOP
{
    /// <summary>무엇에 부딪혔나 — 당하는 모습만 다르고 기절 시간은 모두 같다.</summary>
    public enum FlappyCrashKind { Wall, Drill, Rock, Cart, Lift }

    /// <summary>몸의 어느 쪽이 닿았나. 벽과 바위는 닿은 쪽으로 눌린다 — 앞이면 좌우로, 위아래면 위아래로.</summary>
    public enum FlappyCrashSide { Ahead, Above, Below }

    /// <summary>
    /// 부딪힌 새와 기수의 한 순간 모습(2027-01-01 시안). 그림만 바꾼다 — 위치·판정은 그대로다.
    /// 거리는 m, 각은 도. 자리 값은 몸통 중심 기준 진행 방향 +x, 위 +y.
    /// </summary>
    public struct FlappyCrashPose
    {
        /// <summary>시안을 만든 기절 길이. 마스터데이터 값이 달라도 같은 모양이 그 길이에 맞춰 늘거나 준다.</summary>
        public const float DesignStun = 1.2f;
        /// <summary>기절이 풀린 뒤 몸을 터는 시간(시안 기준).</summary>
        public const float Tail = 0.2f;

        public Vector2 BirdShift, BirdStretch, RiderShift, RiderStretch;
        public float BirdSpin, RiderSpin;
        /// <summary>기수가 도는·늘어나는 중심.</summary>
        public Vector2 RiderPivot;
        public Vector2 SeatShift;
        /// <summary>등을 세우는 각, 머리를 카메라로 돌림·치켜듦·갸웃에 더하는 각.</summary>
        public float Spine, HeadYaw, HeadPitch, HeadRoll;
        public Vector3 NearHand, FarHand;
        public Vector2 NearFoot, FarFoot;
        /// <summary>다리가 뒤로 날리는 중 — 발끝도 뒤로 뻗는다.</summary>
        public bool LegsTrailing;
        /// <summary>머리 혹 크기(0 = 없음).</summary>
        public float Bump;

        public static FlappyCrashPose Rest => new FlappyCrashPose
        {
            BirdStretch = Vector2.one,
            RiderStretch = Vector2.one,
            RiderPivot = FlappyRoundMountPose.HipPivot,
        };

        /// <param name="elapsed">부딪힌 뒤 지난 시간(초).</param>
        public static FlappyCrashPose At(FlappyCrashKind kind, FlappyCrashSide side, float elapsed, float stunTime)
        {
            float s = stunTime > 0f ? elapsed * DesignStun / stunTime : DesignStun + Tail;
            if (s < 0f || s >= DesignStun + Tail)
            {
                return Rest;
            }
            if (s >= DesignStun)
            {
                return ShakeOff((s - DesignStun) / Tail);
            }
            // 기절이 끝나기 직전에 제자세로 돌아온다.
            float back = 1f - Smooth((s - 1.02f) / 0.18f);
            switch (kind)
            {
                case FlappyCrashKind.Drill: return Spin(s, back);
                case FlappyCrashKind.Cart: return Flutter(s, back);
                case FlappyCrashKind.Lift: return Bounce(s, back);
                default: return side == FlappyCrashSide.Ahead ? Splat(s, back) : Squash(s, back, side == FlappyCrashSide.Above);
            }
        }

        // 앞이 막힘: 새는 벽에 납작, 기수는 앞으로 쏠려 발이 번쩍 들렸다가 털썩.
        private static FlappyCrashPose Splat(float s, float back)
        {
            var p = Rest;
            float flat = Smooth(s / 0.07f + 0.35f) * (1f - Smooth((s - 0.36f) / 0.1f));
            float after = Mathf.Max(0f, s - 0.38f);
            float wobble = Mathf.Exp(-after * 5.5f) * Mathf.Sin(after * 24f);
            p.BirdStretch = new Vector2(1f - 0.48f * flat + 0.2f * wobble, 1f + 0.24f * flat - 0.16f * wobble);
            p.BirdShift = new Vector2(0.17f * flat, 0f);
            p.RiderPivot = FlappyRoundMountPose.HandPivot;
            p.RiderSpin = -62f * flat + 20f * wobble;
            p.RiderShift = new Vector2(0.13f * flat - 0.05f * wobble, 0.10f * flat);
            p.RiderStretch = new Vector2(1f - 0.18f * flat, 1f + 0.1f * flat);
            p.NearFoot = new Vector2(-0.17f, 0.17f) * flat;
            p.FarFoot = new Vector2(-0.15f, 0.22f) * flat;
            p.LegsTrailing = flat > 0.3f;
            p.HeadPitch = -10f * flat;
            p.HeadRoll = s > 0.45f ? 22f * Mathf.Sin(after * 7f) * back : 0f;
            return p;
        }

        // 드릴: 둘이 같이 팽이처럼 세 바퀴, 멈춘 뒤 고개가 비틀비틀.
        private static FlappyCrashPose Spin(float s, float back)
        {
            const float spinSeconds = 0.8f;
            var p = Rest;
            float left = 1f - Mathf.Clamp01(s / spinSeconds);
            float speed = left * left;
            bool stopped = s > spinSeconds;
            float sway = (s - spinSeconds) * 13f;
            p.BirdSpin = stopped ? 14f * Mathf.Sin(sway) * back : 360f * 3f * (1f - left * left * left);
            p.RiderSpin = p.BirdSpin;
            p.RiderPivot = Vector2.zero;
            p.NearFoot = new Vector2(-0.12f, 0.20f) * speed;
            p.FarFoot = new Vector2(-0.14f, 0.22f) * speed;
            p.Spine = -18f * speed;
            p.SeatShift = new Vector2(-0.06f, 0.08f) * speed;
            p.HeadRoll = stopped ? 26f * Mathf.Sin(sway + 0.9f) * back : -18f * speed;
            return p;
        }

        // 위아래가 막힘: 둘 다 빈대떡처럼 눌렸다가 펴진다. 위에서 맞았으면 기수 머리에 혹이 뿅.
        private static FlappyCrashPose Squash(float s, float back, bool onHead)
        {
            var p = Rest;
            float flat = Smooth(s / 0.07f + 0.35f) * (1f - Smooth((s - 0.34f) / 0.09f));
            float after = Mathf.Max(0f, s - 0.38f);
            float wobble = Mathf.Exp(-after * 6f) * Mathf.Sin(after * 22f);
            p.BirdStretch = new Vector2(1f + 0.34f * flat - 0.12f * wobble, 1f - 0.5f * flat + 0.22f * wobble);
            //  밑에서 눌렸으면 납작해진 몸이 바닥에 붙어 있게 더 내린다.
            float drop = onHead ? 0f : 0.1f * flat;
            p.BirdShift = new Vector2(0f, -0.13f * flat - drop);
            p.RiderShift = new Vector2(0f, -0.20f * flat + 0.10f * wobble - drop);
            p.RiderStretch = new Vector2(1f + 0.25f * flat - 0.1f * wobble, 1f - 0.45f * flat + 0.18f * wobble);
            p.HeadYaw = 12f * flat;
            float sitUp = Smooth((s - 0.42f) / 0.16f) * back;
            p.Spine = 22f * sitUp;
            p.HeadRoll = (8f + 6f * Mathf.Sin(s * 11f)) * sitUp;
            p.NearHand = new Vector3(-0.03f, 0.26f, -0.02f) * sitUp;
            p.FarHand = new Vector3(-0.08f, 0.18f, 0f) * sitUp;
            p.Bump = onHead == false ? 0f : Smooth((s - 0.46f) / 0.1f) * (1f + 0.35f * Mathf.Sin(Mathf.Clamp01((s - 0.46f) / 0.3f) * Mathf.PI)) * back;
            return p;
        }

        // 광차·열차: 새는 덜덜, 기수는 손만 붙든 채 깃발처럼 펄럭.
        private static FlappyCrashPose Flutter(float s, float back)
        {
            var p = Rest;
            float fade = Mathf.Exp(-s * 0.9f) * back;
            float shake = Mathf.Sin(s * 97f);
            float wave = Mathf.Sin(s * 23f);
            p.BirdShift = new Vector2(0.045f * shake * fade - 0.05f * Mathf.Exp(-s * 4f) * back, 0.03f * Mathf.Sin(s * 71f) * fade);
            p.BirdSpin = 14f * Mathf.Exp(-s * 3f) * back + 5f * Mathf.Sin(s * 83f) * fade;
            p.RiderPivot = FlappyRoundMountPose.HandPivot;
            p.RiderShift = new Vector2(-0.05f * shake - 0.10f, 0.07f + 0.04f * wave) * fade;
            p.RiderSpin = (-30f + 17f * Mathf.Sin(s * 23f + 0.8f)) * fade;
            p.NearFoot = new Vector2(-0.22f, 0.23f + 0.12f * wave) * fade;
            p.FarFoot = new Vector2(-0.22f, 0.24f - 0.12f * wave) * fade;
            p.LegsTrailing = fade > 0.25f;
            p.Spine = -12f * fade;
            p.HeadPitch = 14f * fade;
            p.HeadRoll = 10f * Mathf.Sin(s * 44f) * fade;
            return p;
        }

        // 승강기: 새는 아코디언처럼 출렁, 기수는 등 위에서 통통.
        private static FlappyCrashPose Bounce(float s, float back)
        {
            var p = Rest;
            float stretch = 0.42f * Mathf.Exp(-s * 2.4f) * back * Mathf.Cos(s * 15.7f + Mathf.PI);
            p.BirdStretch = new Vector2(1f - 0.5f * stretch, 1f + stretch);
            p.BirdShift = new Vector2(0f, 0.45f * stretch);
            float beat = Mathf.Sin(s * 7.85f);
            float hop = Mathf.Abs(beat);
            float strength = Mathf.Exp(-s * 1.5f) * back;
            p.RiderShift = new Vector2(0f, 0.36f * hop * strength);
            p.RiderSpin = 10f * beat * strength;
            p.RiderStretch = new Vector2(1f - 0.1f * (hop - 0.35f) * strength, 1f + 0.18f * (hop - 0.35f) * strength);
            float airborne = Smooth(hop * 1.6f) * Smooth(0.36f * strength / 0.14f);
            p.Spine = 34f * airborne;
            p.NearHand = new Vector3(-0.12f, 0.30f, -0.05f) * airborne;
            p.FarHand = new Vector3(0.06f, 0.24f, 0f) * airborne;
            p.NearFoot = new Vector2(-0.02f, -0.02f) * airborne;
            return p;
        }

        // 깨어나며 부르르.
        private static FlappyCrashPose ShakeOff(float u)
        {
            var p = Rest;
            float swell = Mathf.Sin(u * Mathf.PI);
            p.BirdStretch = Vector2.one * (1f + 0.1f * swell);
            p.RiderShift = new Vector2(0f, 0.05f * swell);
            p.HeadRoll = 16f * Mathf.Sin(u * 14f) * (1f - u);
            return p;
        }

        private static float Smooth(float u)
        {
            u = Mathf.Clamp01(u);
            return u * u * (3f - 2f * u);
        }
    }
}
