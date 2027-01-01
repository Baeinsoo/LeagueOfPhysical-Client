namespace LOP
{
    /// <summary>둥근 새의 얼굴 묶음 — 모델의 <c>Face&lt;이름&gt;_</c> 부품과 이름이 같다(Tools/Blender/round_mount_faces.py).</summary>
    public enum MountFace { Normal, Blink, Strain, Panic, Focus, Boost, Shock, Dizzy }

    /// <summary>표정 고르기에 넣는 새 한 마리의 지금 상황.</summary>
    public struct MountFaceInput
    {
        public bool Stunned, Dashing, BeforeStart, Finished, DiveOn;
        public float ExtraShock;   // 놀란 얼굴을 기본보다 더 끄는 시간(초)
        public int Placement, Racers;   // 등수(0 = 모름), 판의 인원
        public float Vy, Dt, MaxFallSpeed, FlapImpulse, DiveMinFallRatio;
    }

    /// <summary>고른 결과: 새 얼굴, 아래 부리 벌림·비틂 각(도), 기수 치비 표정.</summary>
    public readonly struct MountFaceLook
    {
        public readonly MountFace Face;
        public readonly float JawDeg, JawTwistDeg;
        public readonly ChibiExpression Chibi;

        public MountFaceLook(MountFace face, float jawDeg, float jawTwistDeg, ChibiExpression chibi)
        {
            Face = face;
            JawDeg = jawDeg;
            JawTwistDeg = jawTwistDeg;
            Chibi = chibi;
        }
    }

    /// <summary>새 한 마리의 표정 기억(기절 경과·당황 중·날갯짓·깜빡임).</summary>
    public sealed class MountFaceState
    {
        internal bool Seen;
        internal bool WasStunned;
        internal float StunElapsed;
        internal bool Panicking;
        internal float FallTime;
        internal float TroughVy;
        internal float PrevVy;
        internal bool Armed = true;   // 날갯짓으로 센 오름이 끝나(속도가 다시 줄기 시작해)야 다음 날갯짓을 센다
        internal float SinceFlap = float.MaxValue;
        internal float StrainLeft;
        internal MountFace Held = MountFace.Normal;
        internal float HeldFor;
        internal uint Rng;
        internal float NextBlink;
        internal float BlinkLeft;

        public MountFaceState(int blinkSeed)
        {
            Rng = (uint)blinkSeed * 2654435761u + 1u;
            NextBlink = FlappyMountFaceRules.BlinkInterval(this);
        }
    }

    /// <summary>
    /// 상황에 맞는 탈것 표정을 고른다(spec 2026-12-18 §4.1). 기절 &gt; 결승 &gt; 부스트 &gt; 다이브 &gt; 빠른 낙하 &gt; 연속 날갯짓 &gt; 평상시.
    /// 낙하 표정은 날갯짓을 0.7초 넘게 멈추고 떨어질 때만 — 높이를 지키는 평범한 비행에서도 주기 끝엔 빠르게 떨어지기 때문이다.
    /// 그림만 바꾸는 규칙이라 판정·시뮬과 무관하다.
    /// </summary>
    public static class FlappyMountFaceRules
    {
        internal const float ShockSeconds = 0.28f;
        internal const float PanicEnter = 0.55f;
        internal const float PanicExit = 0.40f;
        internal const float FlapRise = 0.5f;          // 최근 가장 낮던 세로 속도에서 날갯짓 힘의 이만큼 오르고
        internal const float FlapPeak = 0.8f;          // 날갯짓 힘의 이만큼까지 올라야 날갯짓(상승 기류는 천천히 덜 올린다)
        internal const float FallAfterFlap = 0.7f;     // 마지막 날갯짓 뒤 이만큼 지나야 낙하 표정 — 높이를 지키는 날갯짓 주기(0.6초)보다 길게
        internal const float PanicLead = 0.4f;         // 다이브 속도여도 처음 이만큼은 당황, 그 뒤 "계획대로"
        internal const float RapidWindow = 0.4f;       // 이 안에 또 날갯짓하면 연타
        internal const float StrainSeconds = 0.25f;
        internal const float MinHold = 0.2f;           // 당황·집중·힘주기는 켜지면 최소 이만큼
        internal const float BlinkSeconds = 0.12f;

        public const float ShockJaw = 38f, DizzyJaw = 24f, DizzyTwist = -16f, BoostJaw = 40f, PanicJaw = 16f;

        public static MountFaceLook Step(MountFaceState s, in MountFaceInput input)
        {
            float dt = input.Dt;
            bool firstLook = s.Seen == false;
            s.Seen = true;
            TrackFlaps(s, input, firstLook);

            if (input.Stunned)
            {
                if (s.WasStunned == false)
                {
                    // 처음 본 새가 이미 기절 중이면(늦은 로드·재접속) 지난 충돌을 다시 연기하지 않는다.
                    s.StunElapsed = firstLook ? float.MaxValue : 0f;
                }
                s.WasStunned = true;
                var face = s.StunElapsed < ShockSeconds + input.ExtraShock ? MountFace.Shock : MountFace.Dizzy;
                s.StunElapsed += dt;
                return Settle(s, face, dt, ChibiFor(face, input));
            }
            s.WasStunned = false;

            if (input.BeforeStart)
            {
                s.Panicking = false;
                return Settle(s, RestFace(s, dt), dt, ChibiExpression.Normal);
            }
            if (input.Finished)
            {
                s.Panicking = false;
                return Settle(s, RestFace(s, dt), dt, FinishChibi(input));
            }

            float fall = -input.Vy;
            float max = input.MaxFallSpeed;
            // 원조 물리로 높이를 지키며 날면 한 주기 끝에 최고 낙하의 0.9배까지 떨어진다 — 날갯짓을 멈추고 떨어질 때만 낙하 표정.
            bool letGo = s.SinceFlap >= FallAfterFlap;
            s.Panicking = letGo && (s.Panicking ? fall >= PanicExit * max : fall >= PanicEnter * max);
            s.FallTime = s.Panicking ? s.FallTime + dt : 0f;

            MountFace pick;
            if (input.Dashing) pick = MountFace.Boost;
            else if (s.Panicking && input.DiveOn && max > 0f && fall >= input.DiveMinFallRatio * max && s.FallTime > PanicLead) pick = MountFace.Focus;
            else if (s.Panicking) pick = MountFace.Panic;
            else if (s.StrainLeft > 0f) pick = MountFace.Strain;
            else pick = MountFace.Normal;

            // 낙하·날갯짓 표정은 켜진 뒤 잠깐 유지 — 문턱에서 깜빡이며 오가지 않게. 사건(부스트)은 바로 바꾼다.
            if (pick != s.Held && Holds(s.Held) && s.HeldFor < MinHold && pick != MountFace.Boost)
            {
                pick = s.Held;
            }
            if (pick == MountFace.Normal)
            {
                pick = RestFace(s, dt);
            }
            return Settle(s, pick, dt, ChibiFor(pick, input));
        }

        private static void TrackFlaps(MountFaceState s, in MountFaceInput input, bool firstLook)
        {
            s.SinceFlap += input.Dt;
            s.StrainLeft -= input.Dt;
            float prev = s.PrevVy;
            s.PrevVy = input.Vy;
            if (firstLook)
            {
                s.TroughVy = input.Vy;
                if (input.Vy >= FlapPeak * input.FlapImpulse)
                {
                    s.SinceFlap = 0f;   // 처음 볼 때 크게 오르는 중이면 방금 날갯짓한 것으로 본다
                    s.Armed = false;
                }
                return;
            }
            if (s.Armed == false)
            {
                if (input.Vy >= prev)
                {
                    return;   // 아직 같은 날갯짓으로 오르는 중
                }
                s.Armed = true;
                s.TroughVy = input.Vy;
            }
            if (input.Vy < s.TroughVy)
            {
                s.TroughVy = input.Vy;
            }
            // 그린 움직임은 부드럽게 해 오름이 몇 프레임에 퍼진다 — 한 프레임 차이가 아니라 최근 바닥에서 오른 만큼으로 센다.
            if (input.Vy - s.TroughVy > FlapRise * input.FlapImpulse && input.Vy >= FlapPeak * input.FlapImpulse)
            {
                if (s.SinceFlap <= RapidWindow)
                {
                    s.StrainLeft = StrainSeconds;
                }
                s.SinceFlap = 0f;
                s.Armed = false;
            }
        }

        private static bool Holds(MountFace face) => face == MountFace.Panic || face == MountFace.Focus || face == MountFace.Strain;

        // 평상시 — 가끔 깜빡인다.
        private static MountFace RestFace(MountFaceState s, float dt)
        {
            if (s.BlinkLeft > 0f)
            {
                s.BlinkLeft -= dt;
                return MountFace.Blink;
            }
            s.NextBlink -= dt;
            if (s.NextBlink <= 0f)
            {
                s.BlinkLeft = BlinkSeconds - dt;
                s.NextBlink = BlinkInterval(s);
                return MountFace.Blink;
            }
            return MountFace.Normal;
        }

        internal static float BlinkInterval(MountFaceState s)
        {
            s.Rng = s.Rng * 1664525u + 1013904223u;
            return 2.5f + 2f * ((s.Rng >> 8) / 16777216f);
        }

        private static MountFaceLook Settle(MountFaceState s, MountFace face, float dt, ChibiExpression chibi)
        {
            bool same = face == s.Held || (face == MountFace.Blink && s.Held == MountFace.Normal) || (face == MountFace.Normal && s.Held == MountFace.Blink);
            s.HeldFor = same ? s.HeldFor + dt : 0f;
            s.Held = face;
            float jaw = 0f, twist = 0f;
            switch (face)
            {
                case MountFace.Shock: jaw = ShockJaw; break;
                case MountFace.Dizzy: jaw = DizzyJaw; twist = DizzyTwist; break;
                case MountFace.Boost: jaw = BoostJaw; break;
                case MountFace.Panic: jaw = PanicJaw; break;
            }
            return new MountFaceLook(face, jaw, twist, chibi);
        }

        private static ChibiExpression ChibiFor(MountFace face, in MountFaceInput input)
        {
            switch (face)
            {
                case MountFace.Dizzy: return ChibiExpression.Dizzy;
                case MountFace.Shock:
                case MountFace.Boost:
                case MountFace.Focus:
                case MountFace.Panic: return ChibiExpression.Surprise;
                default: return ChibiExpression.Normal;
            }
        }

        private static ChibiExpression FinishChibi(in MountFaceInput input)
        {
            if (input.Placement == 1) return ChibiExpression.Cheer;
            if (input.Placement > 0 && input.Racers > 0 && input.Placement > (input.Racers + 1) / 2) return ChibiExpression.Despair;   // 아래 절반(가운데 등수는 보통)
            return ChibiExpression.Normal;
        }
    }
}
