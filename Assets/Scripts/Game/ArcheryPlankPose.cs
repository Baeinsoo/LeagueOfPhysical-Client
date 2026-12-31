using UnityEngine;

namespace LOP
{
    /// <summary>발판 사이에 다리를 벌리고 선 사람의 지금 자세. 바다에서 보는 카메라 앞에서 웃겨야 한다.</summary>
    public struct ArcheryPlankPose
    {
        /// <summary>발이 발판을 딛고 있나. 아니면 다리를 곧게 편다(허공·바다).</summary>
        public bool OnPlanks;
        /// <summary>가운데에서 한쪽 발까지(m).</summary>
        public float HalfGap;
        /// <summary>몸이 제자리에서 오르내린 높이(m).</summary>
        public float Lift;
        /// <summary>과녁 쪽이 0, 바다(카메라) 쪽이 180.</summary>
        public float Yaw;
        public float Roll;
        /// <summary>몸이 말랑하게 늘고 눌린 배율.</summary>
        public Vector3 Stretch;
        /// <summary>허공에서 달리는 다리가 앞뒤로 벌어진 각(도).</summary>
        public float Run;
        /// <summary>팔이 수평에서 아래로 처진 각(도, 음수면 위로 든 것). <see cref="Arms"/>가 0이면 원래 동작 그대로 둔다.</summary>
        public float ArmLeft, ArmRight;
        public float Arms;
        /// <summary>고개를 숙인 각(도).</summary>
        public float Nod;
        public ChibiExpression Face;
        /// <summary>발판이 아래로 꺾인 정도(0~1).</summary>
        public float Open;
        /// <summary>오리 튜브를 타고 떠 있나.</summary>
        public bool Floating;
    }

    /// <summary>자세를 정하는 재료 — 무슨 일이 있었고 몇 초가 지났나.</summary>
    public struct ArcheryPlankMoment
    {
        public float Now;
        /// <summary>사람마다 다른 박자.</summary>
        public float Phase;
        /// <summary>발판이 벌어진 정도(0 = 처음, 1 = 마지막 칸까지)와 그 빠르기.</summary>
        public float Spread, SpreadSpeed;
        public float Yaw;
        public float SinceStep, FallAge;
        public bool Danger;
        /// <summary>한 칸도 안 잃고 구경하는 중.</summary>
        public bool Safe;
        public bool Champion;
    }

    public static class ArcheryPlankPoses
    {
        private const float Scale = ArcheryCliff.Scale;
        /// <summary>처음 벌린 폭과 마지막 폭(한쪽 발까지, 시안 치수).</summary>
        private const float ClosedGap = 0.31f, OpenGap = 0.86f;
        private const float HipDrop = 0.56f;
        private const float RiseInAir = 0.45f;
        private const float Gravity = 26f;
        private const float Rad = Mathf.Rad2Deg;

        public static ArcheryPlankPose At(in ArcheryPlankMoment m)
        {
            float k = Mathf.Max(-0.02f, m.Spread);
            float squash = Mathf.Clamp(m.SpreadSpeed * 0.035f, -0.18f, 0.18f);
            var pose = new ArcheryPlankPose
            {
                OnPlanks = true,
                HalfGap = (ClosedGap + (OpenGap - ClosedGap) * k) * Scale,
                Lift = LiftOf(k),
                Yaw = m.Yaw,
                Stretch = new Vector3(1f + squash * 0.6f, 1f - squash, 1f),
                Face = ChibiExpression.Normal,
            };
            if (m.Champion)
            {
                pose.OnPlanks = false;
                pose.Lift += Mathf.Abs(Mathf.Sin(m.Now * 7f)) * 0.55f * Scale;
                pose.Yaw = m.Now * 5f * Rad % 360f;
                pose.Face = ChibiExpression.Cheer;
                Raise(ref pose, -1.2f);
            }
            else if (m.FallAge >= 0f)
            {
                Fall(ref pose, m);
            }
            else if (m.SinceStep < 0.55f)
            {
                //  쭈욱! 팔을 파닥인다.
                pose.Face = ChibiExpression.Surprise;
                Raise(ref pose, -(0.2f + Mathf.Sin(m.Now * 34f) * 0.9f));
            }
            else if (m.Danger)
            {
                //  아래를 힐끔 보고 아무렇지 않은 척한다.
                float t = Mathf.Repeat(m.Now * 0.8f + m.Phase * 0.37f, 2f);
                pose.HalfGap += Mathf.Sin(m.Now * 16f + m.Phase) * 0.015f * Scale;
                pose.Nod = t < 0.7f ? 26f : 0f;
                pose.Face = t < 0.7f ? ChibiExpression.Surprise : ChibiExpression.Grin;
                pose.Roll = Mathf.Sin(m.Now * 5f + m.Phase) * 0.045f * Rad;
                Raise(ref pose, 0.05f + Mathf.Sin(m.Now * 7f + m.Phase) * 0.16f);
            }
            else if (m.Safe)
            {
                //  안 잃은 사람은 엉덩이춤.
                pose.Face = ChibiExpression.Joy;
                pose.Roll = Mathf.Sin(m.Now * 9f) * 0.09f * Rad;
                Raise(ref pose, -1.1f + Mathf.Sin(m.Now * 9f) * 0.35f);
            }
            return pose;
        }

        /// <summary>다리가 벌어진 만큼 엉덩이가 내려간 높이(m, 음수).</summary>
        private static float LiftOf(float spread)
            => -HipDrop * Mathf.Pow(Mathf.Clamp(spread, 0f, 1.12f), 1.2f) * Scale;

        private static void Fall(ref ArcheryPlankPose pose, in ArcheryPlankMoment m)
        {
            float f = m.FallAge;
            pose.Open = Mathf.Clamp01((f - ArcheryPlankShow.SnapAt) / 0.13f);
            if (f < ArcheryPlankShow.SnapAt)
            {
                pose.Face = ChibiExpression.Surprise;
                pose.Nod = 28f;
                Raise(ref pose, 0f);
                return;
            }
            pose.OnPlanks = false;
            float hung = LiftOf(1f);
            if (f < ArcheryPlankShow.WaveAt)
            {
                //  허공에서 다다다.
                pose.Lift = hung + Mathf.Min(RiseInAir, (f - ArcheryPlankShow.SnapAt) * 2f) * Scale;
                pose.Run = Mathf.Sin(m.Now * 42f) * 1.05f * Rad;
                pose.Face = ChibiExpression.Surprise;
                Raise(ref pose, -0.2f + Mathf.Sin(m.Now * 40f) * 0.8f);
                return;
            }
            pose.Lift = hung + RiseInAir * Scale;
            pose.Stretch = Vector3.one;
            if (f < ArcheryPlankShow.DropAt)
            {
                pose.Face = ChibiExpression.Grin;   // 멈춰서 손을 흔든다
                pose.Arms = 1f;
                pose.ArmLeft = 0.9f * Rad;
                pose.ArmRight = -(1.15f + Mathf.Sin(m.Now * 24f) * 0.35f) * Rad;
                return;
            }
            float u = f - ArcheryPlankShow.SplashAt;
            if (u < 0f)
            {
                float q = f - ArcheryPlankShow.DropAt;
                pose.Lift -= 0.5f * Gravity * q * q * Scale;
                pose.Stretch = new Vector3(0.9f, 1.18f, 0.9f);
                pose.Face = ChibiExpression.Surprise;
                Raise(ref pose, -1.45f);
                return;
            }
            //  풍덩 했다가 오리 튜브를 타고 뿅 솟는다.
            float up = u < 0.35f ? -2.4f
                : -2.4f + 2.1f * Mathf.Clamp01((u - 0.35f) / 0.16f) + Mathf.Max(0f, Mathf.Sin(Mathf.Clamp01((u - 0.4f) / 0.5f) * Mathf.PI)) * 0.9f;
            float bob = Mathf.Sin(m.Now * 2.4f + m.Phase) * 0.1f;
            pose.Floating = u >= 0.35f;
            pose.Lift = ArcheryCliff.SeaLevel + (up - 0.35f + bob) * Scale;
            pose.Yaw = 180f;
            pose.Roll = Mathf.Sin(m.Now * 1.9f + m.Phase) * 0.1f * Rad;
            pose.Face = ChibiExpression.Joy;
            Raise(ref pose, -1f + Mathf.Sin(m.Now * 6f + m.Phase) * 0.3f);
        }

        private static void Raise(ref ArcheryPlankPose pose, float down)
        {
            pose.Arms = 1f;
            pose.ArmLeft = pose.ArmRight = down * Rad;
        }
    }
}
