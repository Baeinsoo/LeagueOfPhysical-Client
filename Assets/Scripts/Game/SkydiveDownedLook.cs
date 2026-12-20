using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 쓰러진 몸의 만화 장면 시간표. 시간은 0~1 진행률(<see cref="Progress"/>)로만 말한다 — 쓰러짐 길이가 바뀌어도 박자가 유지된다.
    /// 웃음은 "쾅 → 정적 → 뒤늦은 작은 사건 → 펑" 박자에서 나온다. 카메라가 위에서 보므로 변형은 위에서 보이는 축(가로)에 싣는다.
    /// </summary>
    public static class SkydiveDownedLook
    {
        /// <summary>이 진행률에 흰 연기가 터지기 시작한다.</summary>
        public const float PoofAt = 0.82f;

        /// <summary>연기가 몸을 다 덮은 순간 — 여기서 몸을 숨긴다(연기보다 먼저 사라지면 몸이 지워진 것처럼 보인다).</summary>
        public const float HideAt = 0.865f;

        /// <summary>예측이 취소돼 장면 도중에 풀리면 이만큼(초) 녹여 원래 몸으로 돌아온다 — 한 번에 튀면 "쓰러졌다 벌떡"이 거슬린다.</summary>
        public const float CancelBlendSeconds = 0.2f;

        /// <summary>처음 본 장면이 이보다 덜 진행돼 있으면 처음부터 빨리 감아 따라잡는다. 더 늦으면(재접속 등) 그 자리부터.</summary>
        private const float CatchUpMaxLate = 0.3f;

        /// <summary>
        /// 처음 본 진행률로 따라잡기 시작점을 정한다. 0이면 따라잡지 않는다.
        /// 서버 확정이 왕복 시간만큼 늦게 와도 앞부분(쾅)을 잘라 내지 않으려는 것 — 롤백 격투 게임의 애니메이션 보간과 같다.
        /// </summary>
        public static float CatchUpFrom(float firstSeen) => firstSeen > 0f && firstSeen <= CatchUpMaxLate ? firstSeen : 0f;

        /// <summary>보여 줄 진행률. 처음 본 순간 0(쾅)에서 시작해 두 배로 감기다가 실제 진행률을 따라잡으면 그대로 간다.</summary>
        public static float CatchUp(float t, float from)
        {
            if (from <= 0f)
            {
                return t;
            }
            return Mathf.Clamp(2f * (t - from), 0f, t);
        }

        /// <summary>쓰러지기 전 그대로인 자세(덧셈·회전·배율 없음).</summary>
        public static Pose RestPose => new Pose { Offset = Vector3.zero, Rotation = Quaternion.identity, Scale = Vector3.one };

        /// <summary>취소된 장면의 자세를 원래 몸 쪽으로 k(0~1)만큼 되돌린다.</summary>
        public static Pose FadePose(Pose pose, float k) => new Pose
        {
            Offset = Vector3.Lerp(pose.Offset, Vector3.zero, k),
            Rotation = Quaternion.Slerp(pose.Rotation, Quaternion.identity, k),
            Scale = Vector3.Lerp(pose.Scale, Vector3.one, k),
        };

        /// <summary>취소된 장면의 팔다리를 원래 몸 쪽으로 k(0~1)만큼 되돌린다(꺾는 세기와 늘인 길이를 함께 줄인다).</summary>
        public static Limbs FadeLimbs(Limbs limbs, float k) => new Limbs(limbs.Weight * (1f - k),
            limbs.UpperArm, limbs.LowerArm, limbs.UpperLeg, limbs.LowerLeg, Mathf.Lerp(limbs.Stretch, 1f, k));

        /// <summary>그을린 몸 — 순검정이면 옷·머리·얼굴 구분이 사라져서 보랏빛 숯색.</summary>
        public static readonly Color ScorchColor = new Color(0.153f, 0.137f, 0.2f);
        private static readonly Color FlashCream = new Color(1f, 0.988f, 0.882f);
        private static readonly Color FlashBlue = new Color(0.847f, 0.973f, 1f);

        /// <summary>몸 높이(m) — 위치 흔들림의 기준.</summary>
        private const float BodyHeight = 1.8f;
        private const float StuckDepth = 0.4f;    //  셔터에 낀 선 영수증이 판 속에 꽂혀 있는 몸 비율
        private const float DoorRiseEnd = 0.09f;  //  셔터에 눌려 납작해지는 동안(쾅 컷 포함) 묻힌 영수증이 올라온다

        public struct Pose
        {
            /// <summary>Model 위치 덧셈(부모 공간).</summary>
            public Vector3 Offset;
            /// <summary>Model 회전(부모 공간에서 쉬는 회전 앞에 곱한다). 발밑이 축이다.</summary>
            public Quaternion Rotation;
            /// <summary>Model 크기 곱(Model 로컬 축).</summary>
            public Vector3 Scale;
        }

        public readonly struct Cue
        {
            public readonly float At;
            public readonly FlappySfx Sfx;
            public Cue(float at, FlappySfx sfx) { At = at; Sfx = sfx; }
        }

        private static readonly Cue[] LandingCues = { new Cue(0f, FlappySfx.Splat), new Cue(0.65f, FlappySfx.Tap), new Cue(PoofAt, FlappySfx.Poof) };
        private static readonly Cue[] DoorCues = { new Cue(0f, FlappySfx.Clack), new Cue(0.32f, FlappySfx.Flutter), new Cue(0.55f, FlappySfx.Tap), new Cue(PoofAt, FlappySfx.Poof) };
        private static readonly Cue[] LaserCues = { new Cue(0f, FlappySfx.Zap), new Cue(0.43f, FlappySfx.Hiss), new Cue(0.65f, FlappySfx.Tap), new Cue(PoofAt, FlappySfx.Poof) };

        // 땅: 쾅 순간 옆으로 과하게 퍼졌다가 조금 돌아와 멈춘다.
        private static readonly Vector3 LandingHit = new Vector3(1.95f, 0.065f, 1.75f);
        private static readonly Vector3 LandingOver = new Vector3(2.1f, 0.055f, 1.9f);
        private static readonly Vector3 LandingRest = new Vector3(1.73f, 0.105f, 1.58f);
        private static readonly Vector3 LandingLift = new Vector3(1.73f * 0.96f, 0.24f, 1.58f * 0.96f);
        private const float LandingLiftRoll = 9f;

        // 문: 닫히는 축(로컬 Z)으로 종잇장, 대신 옆·위로 조금 밀려난다.
        private static readonly Vector3 DoorHit = new Vector3(1.48f, 1.12f, 0.045f);
        private static readonly Vector3 DoorRest = new Vector3(1.32f, 1.03f, 0.045f);

        // 레이저: 감전에 늘었다 줄었다, 굳었다가 뒤늦게 내려앉는다.
        private static readonly Vector3 LaserJolt = new Vector3(0.88f, 1.16f, 0.88f);
        private static readonly Vector3 LaserCramp = new Vector3(1.08f, 0.92f, 1.08f);
        private static readonly Vector3 LaserSlump = new Vector3(1.07f, 0.87f, 1.07f);

        public static float Progress(float renderTick, long startTick, long endTick)
        {
            if (endTick <= startTick)
            {
                return 1f;
            }
            return Mathf.Clamp01((renderTick - startTick) / (endTick - startTick));
        }

        /// <param name="paperYaw">문: 몸 뿌리 공간에서 문이 닫히는 축의 방향(도) — 로컬 Z가 그 축으로 돈다.</param>
        /// <param name="paperLift">문: 누울 때 문짝 위로 올라설 높이(m) — 문 아래로 누우면 위에서 안 보인다.</param>
        /// <param name="size">몸 크기 배율(기준 키 대비) — 위치 흔들림을 몸에 맞춘다.</param>
        public static Pose ModelPose(SkydiveRespawnCause cause, float t, float paperYaw, float paperLift, float size = 1f)
        {
            var pose = new Pose { Offset = Vector3.zero, Rotation = Quaternion.identity, Scale = Vector3.one };
            switch (cause)
            {
                case SkydiveRespawnCause.Landing:
                    Landing(t, ref pose);
                    break;
                case SkydiveRespawnCause.Door:
                    Door(t, paperYaw, paperLift, size, ref pose);
                    break;
                case SkydiveRespawnCause.Laser:
                    Laser(t, size, ref pose);
                    break;
            }
            if (Hidden(t))
            {
                pose.Scale = Vector3.zero;
            }
            return pose;
        }

        private static void Landing(float t, ref Pose pose)
        {
            if (t < 0.035f)
            {
                pose.Scale = Vector3.LerpUnclamped(Vector3.one, LandingHit, OutCubic(Phase(t, 0f, 0.035f)));
            }
            else if (t < 0.1f)
            {
                pose.Scale = Vector3.LerpUnclamped(LandingHit, LandingOver, OutCubic(Phase(t, 0.035f, 0.1f)));
            }
            else if (t < 0.18f)
            {
                pose.Scale = Vector3.LerpUnclamped(LandingOver, LandingRest, OutBack(Phase(t, 0.1f, 0.18f)));
            }
            else if (t >= 0.56f && t < 0.64f)
            {
                float k = OutCubic(Phase(t, 0.56f, 0.64f));
                pose.Scale = Vector3.LerpUnclamped(LandingRest, LandingLift, k);
                pose.Rotation = Quaternion.Euler(0f, 0f, LandingLiftRoll * k);
            }
            else if (t >= 0.64f && t < 0.69f)
            {
                float k = InQuad(Phase(t, 0.64f, 0.69f));
                pose.Scale = Vector3.LerpUnclamped(LandingLift, LandingRest, k);
                pose.Rotation = Quaternion.Euler(0f, 0f, LandingLiftRoll * (1f - k));
            }
            else
            {
                pose.Scale = LandingRest;
            }
        }

        private static void Door(float t, float paperYaw, float paperLift, float size, ref Pose pose)
        {
            pose.Scale = t < 0.045f ? Vector3.LerpUnclamped(Vector3.one, DoorHit, OutCubic(Phase(t, 0f, 0.045f)))
                : Vector3.LerpUnclamped(DoorHit, DoorRest, OutCubic(Phase(t, 0.045f, 0.09f)));

            float fall;
            if (t < 0.27f) fall = 0f;
            else if (t < 0.36f) fall = 12f * InQuad(Phase(t, 0.27f, 0.36f));
            else if (t < 0.54f) fall = Mathf.Lerp(12f, 90f, InCubic(Phase(t, 0.36f, 0.54f)));
            else if (t < 0.6f) fall = Mathf.Lerp(90f, 79f, OutCubic(Phase(t, 0.54f, 0.6f)));
            else if (t < 0.67f) fall = Mathf.Lerp(79f, 90f, InQuad(Phase(t, 0.6f, 0.67f)));
            else fall = 90f;

            //  넘어지는 동안 종이가 살짝 비틀린다(+7° → -5° → 0°) — 한쪽 모서리가 먼저 닿는 느낌.
            float twist = 0f;
            if (t >= 0.36f && t < 0.48f) twist = Mathf.Lerp(0f, 7f, Phase(t, 0.36f, 0.48f));
            else if (t >= 0.48f && t < 0.56f) twist = Mathf.Lerp(7f, -5f, Phase(t, 0.48f, 0.56f));
            else if (t >= 0.56f && t < 0.64f) twist = Mathf.Lerp(-5f, 0f, Phase(t, 0.56f, 0.64f));

            var yaw = Quaternion.Euler(0f, paperYaw, 0f);
            //  뒤로(-X축 회전) 넘어져 앞면이 하늘을 본다 — 위에서 보는 카메라에 몸 전체가 드러난다.
            pose.Rotation = yaw * Quaternion.Euler(0f, twist, 0f) * Quaternion.Euler(-fall, 0f, 0f);

            float falling = Phase(t, 0.27f, 0.54f);
            float drift = 0.12f * BodyHeight * size * Mathf.Sin(falling * Mathf.PI) * 0.5f;
            //  셔터 판이 두꺼워 끼는 순간 몸 전체가 판 속일 수 있다 — 위에서 보는 카메라에 선 영수증이 안 보인다.
            //  선 동안은 몸 아래 StuckDepth만 판 속에 남기고 올린다. 한 프레임에 튀지 않게 눌리는 동안 올라온다.
            float standLift = Mathf.Max(0f, paperLift - StuckDepth * BodyHeight * size) * OutCubic(Phase(t, 0f, DoorRiseEnd));
            pose.Offset = yaw * new Vector3(drift, 0f, 0f) + Vector3.up * Mathf.Lerp(standLift, paperLift, Mathf.SmoothStep(0f, 1f, falling));
        }

        private static void Laser(float t, float size, ref Pose pose)
        {
            if (t < 0.045f)
            {
                pose.Scale = Vector3.LerpUnclamped(Vector3.one, LaserJolt, OutCubic(Phase(t, 0f, 0.045f)));
            }
            else if (t < 0.085f)
            {
                pose.Scale = Vector3.LerpUnclamped(LaserJolt, LaserCramp, OutCubic(Phase(t, 0.045f, 0.085f)));
            }
            else if (t < 0.13f)
            {
                float k = Phase(t, 0.085f, 0.13f);
                pose.Scale = Vector3.LerpUnclamped(LaserCramp, Vector3.one, OutCubic(k));
                pose.Offset = Vector3.up * (0.06f * BodyHeight * size * Mathf.Sin(k * Mathf.PI));
            }
            else if (t < 0.19f)
            {
                float k = Phase(t, 0.13f, 0.19f);
                float roll = k < 0.5f ? Mathf.Lerp(9f, -7f, k * 2f) : Mathf.Lerp(-7f, 0f, (k - 0.5f) * 2f);
                pose.Rotation = Quaternion.Euler(0f, 0f, roll);
            }
            else if (t >= 0.63f)
            {
                pose.Scale = Vector3.LerpUnclamped(Vector3.one, LaserSlump, OutCubic(Phase(t, 0.63f, 0.69f)));
            }
        }

        /// <summary>레이저에 맞은 몸의 색: 크림 번쩍 → 숯 → 청백 번쩍 → 숯.</summary>
        public static Color LaserTint(float t)
        {
            if (t < 0.045f) return FlashCream;
            if (t >= 0.085f && t < 0.13f) return FlashBlue;
            return ScorchColor;
        }

        /// <summary>그 원인의 소리 시간표(진행률 순). 마지막은 늘 펑.</summary>
        public static Cue[] Cues(SkydiveRespawnCause cause)
        {
            switch (cause)
            {
                case SkydiveRespawnCause.Door: return DoorCues;
                case SkydiveRespawnCause.Laser: return LaserCues;
                default: return LandingCues;
            }
        }

        /// <summary>내 몸이 쓰러질 때만 쓰는 카메라 흔들림(카메라 공간 m). 쾅 순간에만 짧게 — 앞뒤로 다가가지는 않는다.</summary>
        public static Vector3 CameraKick(SkydiveRespawnCause cause, float t)
        {
            switch (cause)
            {
                case SkydiveRespawnCause.Landing:
                    return Vector3.up * -Damped(t, 0f, 0.14f, 1f, 0.25f);
                case SkydiveRespawnCause.Door:
                    return Vector3.right * Damped(t, 0f, 0.12f, 1f, 0.15f);
                case SkydiveRespawnCause.Laser:
                    return Vector3.right * (Damped(t, 0f, 0.05f, 2f, 0.07f) + Damped(t, 0.085f, 0.135f, 2f, 0.07f));
                default:
                    return Vector3.zero;
            }
        }

        /// <summary>쾅 순간을 붙잡는 길이(진행률). 1초 쓰러짐이면 약 4프레임 — 만화의 "멈춘 한 컷".</summary>
        public const float HitStop = 0.06f;

        /// <summary>멈춘 동안 놓친 만큼을 이 진행률까지 따라잡는다 — 뒤 박자(정적·작은 사건·펑)는 그대로.</summary>
        private const float CatchUpBy = 0.25f;

        /// <summary>붙잡는 컷: 땅은 가장 넓게 퍼진 때, 문은 가장 눌린 때, 레이저는 첫 번쩍임.</summary>
        public static float HitStopAt(SkydiveRespawnCause cause)
        {
            switch (cause)
            {
                case SkydiveRespawnCause.Door: return 0.045f;
                case SkydiveRespawnCause.Laser: return 0.02f;
                default: return 0.1f;
            }
        }

        /// <summary>
        /// 쓰러진 몸이 이 그림 시간부터 천천히 일어선다 — 셔터는 쾅 컷이 일러 기운 채 멈추는데, 풀리자마자 2프레임에 서면 "벌떡"으로 보인다.
        /// 땅은 컷 전에 다 서고, 레이저는 감전 연출(~0.085)을 선 몸으로 보여야 해서 끝까지 빠르게 선다.
        /// </summary>
        public static float SlowRiseFrom(SkydiveRespawnCause cause)
            => cause == SkydiveRespawnCause.Door ? HitStopAt(cause) : float.PositiveInfinity;

        /// <summary>
        /// 그림에 쓰는 시간 — 쾅 컷에서 잠깐 멈췄다가 빨리 감아 따라잡는다. 소리·카메라 흔들림은 실제 시간을 쓴다
        /// (멈춘 컷 위로 쾅이 울리고 화면이 떨려야 "멈췄다"가 보인다). 판정·시뮬과는 무관한 그림 시간이다.
        /// </summary>
        public static float SceneTime(SkydiveRespawnCause cause, float t)
        {
            float at = HitStopAt(cause);
            if (t < at) return t;
            if (t < at + HitStop) return at;
            if (t < CatchUpBy) return at + (t - at - HitStop) * (CatchUpBy - at) / (CatchUpBy - at - HitStop);
            return t;
        }

        /// <summary>
        /// 팔다리 자세 — 몸(Model) 공간의 방향, 오른쪽 팔다리 기준(왼쪽은 X를 뒤집는다). 위=+Y, 앞=+Z.
        /// 위팔→아래팔, 아래팔→손, 허벅지→종아리, 종아리→발 방향이다. Weight 0이면 쓰러지기 직전 자세 그대로.
        /// </summary>
        public readonly struct Limbs
        {
            public readonly float Weight;
            public readonly Vector3 UpperArm, LowerArm, UpperLeg, LowerLeg;
            /// <summary>팔다리를 뼈 방향으로 늘이는 배율 — 치비는 팔다리가 짧아 큰 머리에 가려진다. 만화처럼 쭉 늘인다.</summary>
            public readonly float Stretch;

            public Limbs(float weight, Vector3 upperArm, Vector3 lowerArm, Vector3 upperLeg, Vector3 lowerLeg, float stretch = 1f)
            {
                Weight = weight;
                Stretch = stretch;
                UpperArm = upperArm.normalized;
                LowerArm = lowerArm.normalized;
                UpperLeg = upperLeg.normalized;
                LowerLeg = lowerLeg.normalized;
            }

            public static Limbs Lerp(Limbs a, Limbs b, float k) => new Limbs(Mathf.Lerp(a.Weight, b.Weight, k),
                Vector3.Slerp(a.UpperArm, b.UpperArm, k), Vector3.Slerp(a.LowerArm, b.LowerArm, k),
                Vector3.Slerp(a.UpperLeg, b.UpperLeg, k), Vector3.Slerp(a.LowerLeg, b.LowerLeg, k), Mathf.Lerp(a.Stretch, b.Stretch, k));
        }

        //  땅: 위에서 보면 X자 — 팔은 옆·살짝 앞, 다리는 뒤로 벌어진다(바닥에 붙어 납작해져도 길이가 남는 축).
        private static readonly Limbs Splat = new Limbs(1f, new Vector3(0.92f, 0.05f, 0.38f), new Vector3(0.72f, 0f, 0.69f),
                                                         new Vector3(0.48f, -0.25f, -0.84f), new Vector3(0.36f, -0.1f, -0.93f), 1.6f);
        //  문: 유리에 붙은 대자 — 종잇장 축(Z)으로는 뻗지 않는다.
        private static readonly Limbs Stuck = new Limbs(1f, new Vector3(0.9f, 0.43f, 0f), new Vector3(0.7f, 0.71f, 0f),
                                                         new Vector3(0.5f, -0.87f, 0f), new Vector3(0.4f, -0.92f, 0f), 1.45f);
        //  레이저: 감전에 옆으로 뻣뻣하게 뻗친 팔(번쩍일 때마다 높이가 튄다) → 뒤늦게 축 처짐.
        private static readonly Limbs Zapped = new Limbs(1f, new Vector3(0.94f, 0.34f, 0f), new Vector3(0.9f, 0.44f, 0f),
                                                          new Vector3(0.45f, -0.89f, 0f), new Vector3(0.38f, -0.92f, 0f), 1.75f);
        private static readonly Limbs ZappedLow = new Limbs(1f, new Vector3(0.99f, -0.05f, 0.05f), new Vector3(0.98f, 0.1f, 0f),
                                                             new Vector3(0.5f, -0.87f, 0f), new Vector3(0.38f, -0.92f, 0f), 1.75f);
        private static readonly Limbs Limp = new Limbs(1f, new Vector3(0.3f, -0.94f, 0.15f), new Vector3(0.2f, -0.96f, 0.2f),
                                                        new Vector3(0.4f, -0.9f, 0.1f), new Vector3(0.32f, -0.93f, 0.15f), 1.5f);

        public static Limbs LimbPose(SkydiveRespawnCause cause, float t)
        {
            Limbs target;
            float settle;
            switch (cause)
            {
                case SkydiveRespawnCause.Door:
                    target = Stuck;
                    settle = 0.045f;
                    break;
                case SkydiveRespawnCause.Laser:
                    settle = 0.02f;
                    if (t < 0.13f) target = Mathf.FloorToInt(t / 0.03f) % 2 == 0 ? Zapped : ZappedLow;
                    else target = Limbs.Lerp(Zapped, Limp, OutCubic(Phase(t, 0.63f, 0.69f)));
                    break;
                default:
                    target = Splat;
                    settle = 0.035f;
                    break;
            }
            float weight = OutCubic(Phase(t, 0f, settle));
            return new Limbs(weight, target.UpperArm, target.LowerArm, target.UpperLeg, target.LowerLeg, Mathf.Lerp(1f, target.Stretch, weight));
        }

        public static bool Hidden(float t) => t >= HideAt;

        /// <summary>벗겨진 모자가 바닥에 닿는 진행률.</summary>
        private const float HatLandAt = 0.34f;

        /// <summary>
        /// 쾅에 벗겨진 모자의 위치 변화(시작 자리 기준, 몸 뿌리 공간)와 뒤집힘 각(도).
        /// 튀어 올랐다가 몸 옆으로 비켜 떨어져 뒤집힌 채 가만히 있는다 — 납작한 몸을 가리지 않고, 그것대로 우습다.
        /// </summary>
        public static Vector3 HatOffset(float t, float startHeight, out float spin)
        {
            float k = Mathf.Clamp01(t / HatLandAt);
            float y = (0.12f - startHeight) * k + 4f * 1.1f * k * (1f - k);
            float bounce = (t - HatLandAt) / 0.08f;
            if (bounce > 0f && bounce < 1f)
            {
                y += 0.12f * Mathf.Sin(bounce * Mathf.PI);
            }
            spin = 540f * k;
            return new Vector3(1.2f * k, y, 0.3f * k);
        }

        private static float Damped(float t, float from, float to, float trips, float amplitude)
        {
            if (t < from || t >= to)
            {
                return 0f;
            }
            float k = (t - from) / (to - from);
            return amplitude * Mathf.Sin(k * trips * 2f * Mathf.PI) * (1f - k);
        }

        private static float Phase(float t, float from, float to) => Mathf.Clamp01((t - from) / (to - from));
        private static float OutCubic(float k) => 1f - (1f - k) * (1f - k) * (1f - k);
        private static float InQuad(float k) => k * k;
        private static float InCubic(float k) => k * k * k;

        private static float OutBack(float k)
        {
            const float s = 0.8f;
            float u = k - 1f;
            return 1f + u * u * ((s + 1f) * u + s);
        }
    }

    /// <summary>머리 위에서 도는 별 셋 — 폭풍 기절이 쓴다.</summary>
    public static class SkydiveStarsDraw
    {
        private const float StarSize = 1.2f;
        private static Mesh starMesh;

        /// <summary>머리 위를 도는 기절 별 셋. 카드러시 몸개그 별과 같은 다섯 뿔 별이다 — 평면이라 매 프레임 <see cref="Face"/>로 카메라를 보게 한다.</summary>
        public static GameObject Make(Transform parent, Material starMaterial, string name = "StunStars")
        {
            if (starMesh == null)
            {
                starMesh = CardRushGagFxMaterials.MakeStar(0.5f, 0.22f);
            }
            var node = CardRushDraw.Node(name, parent);
            for (int k = 0; k < 3; k++)
            {
                float a = k * Mathf.PI * 2f / 3f;
                var star = new GameObject("Star");
                star.transform.SetParent(node.transform, false);
                star.transform.localPosition = new Vector3(Mathf.Cos(a) * 1.3f, 0f, Mathf.Sin(a) * 1.3f);
                star.transform.localScale = Vector3.one * StarSize;
                star.AddComponent<MeshFilter>().sharedMesh = starMesh;
                var r = star.AddComponent<MeshRenderer>();
                r.sharedMaterial = starMaterial;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return node;
        }

        /// <summary>별 셋이 카메라 쪽을 보게 돌린다(무리 자체는 머리 위에서 계속 돈다).</summary>
        public static void Face(GameObject node, Vector3 cameraForward)
        {
            if (node == null || cameraForward.sqrMagnitude < 1e-8f)
            {
                return;
            }
            var face = Quaternion.LookRotation(cameraForward, Mathf.Abs(Vector3.Dot(cameraForward.normalized, Vector3.up)) > 0.99f ? Vector3.forward : Vector3.up);
            foreach (Transform star in node.transform)
            {
                star.rotation = face;
            }
        }
    }
}
