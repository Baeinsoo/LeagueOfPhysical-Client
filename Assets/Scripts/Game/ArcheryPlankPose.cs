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
        /// <summary>몸이 발판보다 늦게 따라가는 만큼(벌어진 정도로). 양수면 다리만 먼저 벌어졌다.</summary>
        public float BodyLag;
        public float Yaw;
        public float SinceStep, FallAge;
        /// <summary>이번에 더 벌어질 칸이 남았다.</summary>
        public bool Pending;
        public bool Danger;
        /// <summary>한 칸도 안 잃고 구경하는 중.</summary>
        public bool Safe;
        public bool Champion;
        /// <summary>모두의 발판이 벌어지기 직전의 정적 — 10점을 쏜 사람은 씩 웃고, 못 쏜 사람은 제 발판을 내려다본다.</summary>
        public bool Smug, Dread;
        /// <summary>합계가 드러나기 전.</summary>
        public bool Waiting;
        /// <summary>졌다는 것을 알고 축 처졌다. 곧 제 발판이 벌어진다.</summary>
        public bool Sad;
        /// <summary>카메라가 다가와 비추는 사람의 사연과, 그 장면이 시작된 뒤 지난 시간(초).</summary>
        public ArcherySetHero Hero;
        public float HeroAge;
        /// <summary>발판이 벌어지기 직전에 움찔하는 정도(0~1).</summary>
        public float Brace;
        /// <summary>많이 벌어질수록 가만히 있어도 불안해하나.</summary>
        public bool Uneasy;
        /// <summary>둘만 남아 상대를 노려본다.</summary>
        public bool Duel;
    }

    public static class ArcheryPlankPoses
    {
        private const float Scale = ArcheryCliff.Scale;
        /// <summary>처음 벌린 폭과 마지막 폭(한쪽 발까지, 시안 치수).</summary>
        private const float ClosedGap = 0.31f, OpenGap = 0.86f;
        private const float HipDrop = 0.56f;
        private const float RiseInAir = 0.45f;
        private const float UneasySpread = 0.28f, FlusteredSpread = 0.55f;
        /// <summary>아슬아슬하게 버틴 사람이 휘청이는 시간.</summary>
        public const float StaggerSeconds = 0.65f;
        private const float Gravity = 26f;
        private const float Rad = Mathf.Rad2Deg;

        public static ArcheryPlankPose At(in ArcheryPlankMoment m)
        {
            float k = Mathf.Max(-0.02f, m.Spread);
            float squash = Mathf.Clamp(m.SpreadSpeed * 0.035f, -0.18f, 0.18f);
            //  다리가 먼저 벌어지고 몸이 위에 남은 동안 길쭉해졌다가, 뒤늦게 뚝 내려앉는다.
            float lag = Mathf.Clamp(m.BodyLag * 1.4f, -0.12f, 0.2f);
            var pose = new ArcheryPlankPose
            {
                OnPlanks = true,
                HalfGap = (ClosedGap + (OpenGap - ClosedGap) * k) * Scale,
                Lift = LiftOf(k - m.BodyLag),
                Yaw = m.Yaw,
                Stretch = new Vector3(1f + (squash - lag) * 0.6f, 1f - squash + lag, 1f),
                Face = ChibiExpression.Normal,
            };
            if (m.Brace > 0f) { pose.Stretch = Vector3.Scale(pose.Stretch, new Vector3(1f + 0.12f * m.Brace, 1f - 0.16f * m.Brace, 1f)); }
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
            else if (m.Smug)
            {
                pose.Face = ChibiExpression.Grin;
                pose.Nod = -10f;
                pose.Roll = 5f;
                pose.Arms = 1f;
                pose.ArmLeft = 0.75f * Rad;   // 한 손은 허리에, 한 손은 번쩍
                pose.ArmRight = -1.25f * Rad;
            }
            else if (m.Waiting)
            {
                //  숨을 죽이고 안절부절. 몸은 과녁을 본 채다.
                Raise(ref pose, 0.35f + Mathf.Sin(m.Now * 9f + m.Phase) * 0.06f);
            }
            else if (m.Duel)
            {
                pose.Face = ChibiExpression.Grin;
                pose.Nod = 8f;
                pose.Roll = Mathf.Sin(m.Now * 6f + m.Phase) * 2f;
                Raise(ref pose, 0.55f);
            }
            else if (m.Hero == ArcherySetHero.Clutch)
            {
                //  다리는 찢어진 채로 만세.
                pose.Face = m.HeroAge < 0.4f ? ChibiExpression.Surprise : ChibiExpression.Cheer;
                pose.Lift += Mathf.Abs(Mathf.Sin(m.Now * 11f)) * 0.07f * Scale;
                Raise(ref pose, -1.25f + Mathf.Sin(m.Now * 15f) * 0.25f);
            }
            else if (m.Hero == ArcherySetHero.NearMiss && m.HeroAge < StaggerSeconds)
            {
                //  떨어질 듯 휘청휘청.
                pose.Face = ChibiExpression.Surprise;
                pose.Roll = Mathf.Sin(m.HeroAge * 19f) * 19f * Mathf.Exp(-1.6f * m.HeroAge);
                pose.Arms = 1f;
                float flap = Mathf.Sin(m.HeroAge * 38f) * 1.1f;
                pose.ArmLeft = (-0.1f + flap) * Rad;
                pose.ArmRight = (-0.1f - flap) * Rad;
            }
            else if (m.Hero == ArcherySetHero.NearMiss)
            {
                //  휴… 이마를 쓸어내린다.
                pose.Face = ChibiExpression.Joy;
                pose.Nod = 14f;
                pose.Arms = 1f;
                pose.ArmLeft = 0.9f * Rad;
                pose.ArmRight = -0.95f * Rad;
            }
            else if (m.Sad)
            {
                pose.Nod = 14f;
                Raise(ref pose, 0.9f);
            }
            else if (m.Brace > 0f)
            {
                pose.Face = ChibiExpression.Surprise;
                pose.Nod = 20f * m.Brace;
                Raise(ref pose, 0.3f);
            }
            else if (m.Dread)
            {
                pose.Face = ChibiExpression.Surprise;
                pose.Nod = 30f;
                pose.HalfGap += Mathf.Sin(m.Now * 38f + m.Phase) * 0.012f * Scale;
                Raise(ref pose, 0.55f);
            }
            else if (m.SinceStep < 0.55f || (m.Pending && m.SinceStep < 5f))
            {
                //  쭈욱! 팔을 파닥인다.
                pose.Face = ChibiExpression.Surprise;
                pose.Roll = Wobble(m);
                //  한 팔씩 번갈아 허우적댄다.
                pose.Arms = 1f;
                pose.ArmLeft = -(0.2f + Mathf.Sin(m.Now * 34f) * 0.9f) * Rad;
                pose.ArmRight = -(0.2f - Mathf.Sin(m.Now * 34f) * 0.9f) * Rad;
            }
            else if (m.Danger)
            {
                //  아래를 힐끔 보고 아무렇지 않은 척한다.
                float t = Mathf.Repeat(m.Now * 0.8f + m.Phase * 0.37f, 2f);
                pose.HalfGap += Mathf.Sin(m.Now * 16f + m.Phase) * Mathf.Lerp(0.01f, 0.035f, k) * Scale;   // 많이 벌어질수록 후들거린다
                pose.Nod = t < 0.7f ? 26f : 0f;
                pose.Face = t < 0.7f ? ChibiExpression.Surprise : ChibiExpression.Grin;
                pose.Roll = Mathf.Sin(m.Now * 5f + m.Phase) * 0.045f * Rad + Wobble(m);
                Raise(ref pose, 0.05f + Mathf.Sin(m.Now * 7f + m.Phase) * 0.16f);
            }
            else if (m.Safe)
            {
                //  안 잃은 사람은 엉덩이춤.
                pose.Face = ChibiExpression.Joy;
                pose.Roll = Mathf.Sin(m.Now * 9f) * 0.09f * Rad;
                Raise(ref pose, -1.1f + Mathf.Sin(m.Now * 9f) * 0.35f);
            }
            else if (m.Uneasy && k > FlusteredSpread)
            {
                pose.Face = ChibiExpression.Surprise;
                pose.Roll = Mathf.Sin(m.Now * 4.2f + m.Phase) * 1.7f;
                Raise(ref pose, 0.15f + Mathf.Sin(m.Now * 8f + m.Phase) * 0.22f);
            }
            else if (m.Uneasy && k > UneasySpread)
            {
                Raise(ref pose, 0.5f);
            }
            return pose;
        }

        /// <summary>벌어진 직후 좌우로 휘청이다 잦아드는 기울기(도). 많이 벌어졌을수록 크다.</summary>
        private static float Wobble(in ArcheryPlankMoment m)
            => m.SinceStep > 2f ? 0f
               : Mathf.Sin(m.SinceStep * 17f + m.Phase) * Mathf.Exp(-3.2f * m.SinceStep) * Mathf.Lerp(5f, 15f, m.Spread);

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
