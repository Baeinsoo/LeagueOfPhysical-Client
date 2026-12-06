using System.Collections.Generic;
using LOP.TriGrab.Brick;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 탑 한 개의 크기·높이 식(미터). 탑은 "탑 틀"에서 재는데, 틀의 +z가 바깥(내 몸 쪽), +y가 위다.
    /// 유니티는 왼손 좌표라 바깥에서 탑을 볼 때 화면 오른쪽이 -x다 — 좌우 식은 늘 <see cref="LateralX"/>를 거친다.
    /// </summary>
    public static class BrickWallLayout
    {
        public const float BrickW = 1.2f, BrickH = 0.45f, BrickD = 0.6f;
        public const float PedestalH = 1.6f;
        public static readonly Vector3 PedestalSize = new Vector3(1.35f, PedestalH, 0.75f);
        public const float Gap = 0.02f;
        public const int MaxVisible = 5;
        public const float DropSeconds = 0.11f;
        /// <summary>앞면 판(얇은 상자)의 가운데 z와 두께. 벽돌 몸 앞면에서 살짝 띄운다.</summary>
        public const float FrontZ = BrickD * 0.5f - 0.014f, FrontThickness = 0.01f;
        /// <summary>앞면 글자 패널의 z. 앞면 판 겉면보다 앞이어야 판에 가려지지 않는다.</summary>
        public const float FaceZ = BrickD * 0.5f + 0.015f;

        /// <summary>화면 오른쪽 방향으로 <paramref name="screenRight"/> 만큼을 탑 틀 x로.</summary>
        public static float LateralX(float screenRight) => -screenRight;

        public static int VisibleCount(int remaining) => Mathf.Clamp(remaining, 0, MaxVisible);

        /// <summary>아래서 i번째 벽돌의 가운데 높이.</summary>
        public static float BrickCenterY(int i) => PedestalH + BrickH * 0.5f + i * (BrickH + Gap);

        /// <summary>벽돌 <paramref name="visible"/>개를 쌓았을 때 맨 위 높이.</summary>
        public static float TowerTopY(int visible)
            => visible <= 0 ? PedestalH : PedestalH + visible * BrickH + (visible - 1) * Gap;

        /// <summary>벽돌 하나 깨진 뒤 탑이 한 칸 위에서 내려앉는 높이 차. 방금 깨졌으면 한 칸, 떨어지듯 빨라져 0.11초 뒤 0.</summary>
        public static float DropOffset(float secondsSince)
        {
            float k = Mathf.Clamp01(secondsSince / DropSeconds);
            return (BrickH + Gap) * (1f - k * k);
        }

        public static Vector3 RadialOf(int seat, int n) => BrickWallSeats.TowerPos(seat, n).normalized;

        /// <summary>탑 틀: 원점이 탑 바닥 가운데, +z가 바깥.</summary>
        public static Quaternion FrameRotation(int seat, int n) => Quaternion.LookRotation(RadialOf(seat, n), Vector3.up);

        /// <summary>맨 아래 벽돌 앞면 가운데(월드). 카메라·HUD가 겨눈다.</summary>
        public static Vector3 BottomBrickFront(int seat, int n)
            => BrickWallSeats.TowerPos(seat, n) + RadialOf(seat, n) * (BrickD * 0.5f) + Vector3.up * BrickCenterY(0);

        /// <summary>선수 탑 꼭대기 위(월드) — 이름표 자리.</summary>
        public static Vector3 TowerTopWorld(int seat, int n, int remaining)
            => BrickWallSeats.TowerPos(seat, n) + Vector3.up * TowerTopY(VisibleCount(remaining));
    }

    /// <summary>
    /// 망치 자세(탑 틀 기준, 시안 v5). 몸 쪽(+z)에서 벽돌 <b>옆면</b>을 친다 — 위쪽 답은 아래 옆을 올려 치고, 아래쪽 답은 위 옆을 내려 친다.
    /// 살짝 당겼다(0.012초) → 늘어나며 휘두르고(0.04초에 닿음) → 납작해지며 친다. 닿은 순간 망치 그림만 35 ms 멈춘다(히트스톱).
    /// 머리 긴 축은 늘 세로 쪽으로 세워 얼굴판 위로 뻗지 않게 한다.
    /// </summary>
    public static class BrickWallHammerPose
    {
        public const float HandleLength = 0.95f;
        public const float HandHeight = 1.1f;
        /// <summary>손잡이 뿌리(손)가 몸에서 탑 쪽으로 이만큼 나와 있다.</summary>
        public const float HandForward = 0.225f;
        /// <summary>휘둘러 닿기까지(초), 닿은 뒤 망치 그림만 멈추는 시간(초).</summary>
        public const float HitSeconds = 0.04f, HitStopSeconds = 0.035f;
        private const float PullSeconds = 0.012f;
        /// <summary>틀린 뒤 망치가 자기 머리에 닿는 때(초, 그림 시간).</summary>
        public const float BonkSeconds = 0.24f;
        /// <summary>벽돌 옆면에서 망치 머리 가운데까지(m).</summary>
        public const float SideGap = 0.33f;
        /// <summary>망치 머리(통+뚜껑)를 감싸는 크기 — 긴 축 반 길이, 굵기 반지름.</summary>
        public const float HeadHalfLength = 0.255f, HeadRadius = 0.165f;
        public static readonly Vector3 StretchScale = new Vector3(0.92f, 1.12f, 0.92f);
        public static readonly Vector3 SquashScale = new Vector3(1.16f, 0.9f, 1.16f);
        /// <summary>힘껏 칠 때 손을 이만큼 들고, 탑 쪽으로 이만큼 다가선다.</summary>
        private const float RaiseAtHit = 0.35f, StepAtHit = 0.2f;

        //  시안 방향(three.js +x = 화면 오른쪽)을 탑 틀로 옮겼다 — 화면 오른쪽은 틀 -x.
        public static readonly Vector3 IdleDirection = new Vector3(-0.12f, -0.62f, 0.32f).normalized;
        /// <summary>틀렸을 때 튕겨 자기 정수리로 가는 방향.</summary>
        public static readonly Vector3 BonkDirection = new Vector3(-0.05f, 0.5f, 0.86f).normalized;

        /// <summary>쓸기 방향 → 화면 오른쪽으로 쓸면 +1, 왼쪽이면 -1. (0=↖ 1=↙ 2=↗ 3=↘)</summary>
        public static int Side(int dir) => dir >= 2 ? 1 : -1;

        /// <summary>위쪽 답(↖↗)이면 true.</summary>
        public static bool IsUp(int dir) => dir % 2 == 0;

        /// <summary>
        /// 당기는 방향: 칠 옆면 쪽 아래로 뺀다. 시안은 몸 뒤로 당겨 머리 위로 넘기지만, 이 카메라에선 그 호가 얼굴판 앞을 지나서
        /// 옆에서 올려(내려) 치는 호로 바꿨다 — 머리가 처음부터 끝까지 옆면 바깥에 머문다.
        /// </summary>
        public static Vector3 BackDirection(int dir) => new Vector3(Mathf.Sign(HitPoint(dir).x) * 0.2f, -0.9f, 0.35f).normalized;

        /// <summary>친 뒤 빠지는 방향: 옆면 바로 아래로 떨군다(얼굴판 아래 모서리도, 바깥 판도 스치지 않게).</summary>
        public static Vector3 DropDirection(int dir) => new Vector3(Mathf.Sign(HitPoint(dir).x) * 0.2f, -0.98f, 0f).normalized;

        /// <summary>손(손잡이 뿌리) 자리 — 몸 위치(탑 틀 좌표)에서 손 높이, 탑 쪽으로 조금.</summary>
        public static Vector3 Pivot(Vector3 bodyInFrame) => new Vector3(bodyInFrame.x, HandHeight, bodyInFrame.z - HandForward);

        public static Vector3 DefaultBody => new Vector3(0f, 0f, BrickWallSeats.BodyOffset);
        public static Vector3 DefaultPivot => Pivot(DefaultBody);

        /// <summary>망치 머리 가운데가 닿을 자리: 쓴 쪽 반대편 벽돌 옆면 바깥(탑 틀).</summary>
        public static Vector3 HitPoint(int dir)
        {
            float x = BrickWallLayout.LateralX(-Side(dir) * (BrickWallLayout.BrickW * 0.5f + SideGap));
            float y = BrickWallLayout.PedestalH + (IsUp(dir) ? 0.11f : BrickWallLayout.BrickH - 0.1f);
            return new Vector3(x, y, 0.14f);
        }

        /// <summary>망치 그림의 시간: 닿은 순간(0.04초)에서 35 ms 멈췄다가 이어 간다. 입력·시뮬은 이 값을 모른다.</summary>
        public static float VisualTime(float since)
            => since < HitSeconds ? since : since < HitSeconds + HitStopSeconds ? HitSeconds : since - HitStopSeconds;

        /// <summary>치는 쪽으로 몸·손을 기울이는 몫(0~1).</summary>
        public static float Lean(bool swung, bool ok, float vt)
        {
            if (!swung) return 0f;
            if (vt < HitSeconds) return vt / HitSeconds;
            if (vt < 0.07f) return 1f;
            return Mathf.Max(0f, 1f - (vt - 0.07f) / (ok ? 0.2f : 0.13f));
        }

        /// <summary>
        /// 힘껏 기울였을 때 손 자리: 손을 들고 한 걸음 다가서, 맞는 순간 길이(납작해진 망치)로 머리가 옆면 자리에 꼭 닿을 만큼 옆으로.
        /// </summary>
        public static Vector3 ReachPivot(int dir, Vector3 bodyInFrame)
        {
            var start = Pivot(bodyInFrame);
            var hit = HitPoint(dir);
            float y = start.y + RaiseAtHit, z = start.z - StepAtHit;
            float reach = HandleLength * SquashScale.y;
            float r = reach * reach - (hit.y - y) * (hit.y - y) - (hit.z - z) * (hit.z - z);
            float x = hit.x - Mathf.Sign(hit.x) * Mathf.Sqrt(Mathf.Max(0f, r));
            return new Vector3(x, y, z);
        }

        public struct Pose
        {
            public Vector3 Pivot;
            public Quaternion Rotation;
            public Vector3 Scale;
            public float Lean;

            public Vector3 HeadCenter => Pivot + Rotation * new Vector3(0f, HandleLength * Scale.y, 0f);
            /// <summary>머리 긴 축(망치 머리의 x축).</summary>
            public Vector3 HeadAxis => Rotation * Vector3.right;
        }

        public struct SwingState
        {
            public int Dir;
            public bool Ok, Swung, Stunned, Done;
            /// <summary>휘두른 뒤(초, 실제 시간 — 히트스톱은 여기서 넣는다).</summary>
            public float Since;
            /// <summary>기절이 풀린 뒤(초). 기절 중이거나 모르면 큰 값.</summary>
            public float SinceStunEnd;
            /// <summary>흔들기용 시계(초).</summary>
            public float Now;
            public Vector3 Body;
        }

        public static Pose Solve(SwingState a)
        {
            float vt = VisualTime(a.Since);
            float lean = a.Done ? 0f : Lean(a.Swung, a.Ok, vt);
            var start = Pivot(a.Body);
            var reach = ReachPivot(a.Dir, a.Body);
            //  손이 옆으로 가는 건 늦게(제곱) — 휘두르는 호가 바깥 판 쪽으로 부풀지 않게.
            var pivot = Vector3.Lerp(start, reach, lean);
            pivot.x = Mathf.Lerp(start.x, reach.x, lean * lean);
            var idle = Quaternion.FromToRotation(Vector3.up, IdleDirection);
            var back = Quaternion.FromToRotation(Vector3.up, BackDirection(a.Dir));
            var bonk = Quaternion.FromToRotation(Vector3.up, BonkDirection);
            var drop = Quaternion.FromToRotation(Vector3.up, DropDirection(a.Dir));
            var hit = Quaternion.FromToRotation(Vector3.up, (HitPoint(a.Dir) - pivot).normalized);
            var scale = Vector3.one;
            Quaternion q;
            if (a.Done)
            {
                q = Quaternion.FromToRotation(Vector3.up, new Vector3(-Mathf.Sin(a.Now * 6f) * 0.35f, 1f, 0.25f).normalized);
            }
            else if (!a.Swung) q = idle;
            else if (vt < PullSeconds) q = Quaternion.Slerp(idle, back, vt / PullSeconds);
            else if (vt < HitSeconds)
            {
                float e = (vt - PullSeconds) / (HitSeconds - PullSeconds);
                q = Quaternion.Slerp(back, hit, e * e);
                //  휘두르기 시작에 길게 늘었다가 닿을 때 납작으로 — 끝에서 늘어난 채 옆으로 튀어나가 판에 닿지 않게.
                scale = Vector3.Lerp(StretchScale, SquashScale, e * e);
            }
            else if (a.Ok)
            {
                if (vt < 0.07f) q = hit;
                else
                {
                    //  옆면 아래로 떨궜다가 돌아온다 — 곧장 돌아오면 얼굴판 아래 모서리를 스친다.
                    float e = Mathf.Min(1f, (vt - 0.07f) / 0.2f);
                    e = 1f - (1f - e) * (1f - e);
                    q = e < 0.5f ? Quaternion.Slerp(hit, drop, e * 2f) : Quaternion.Slerp(drop, idle, (e - 0.5f) * 2f);
                }
                if (vt < HitSeconds + 0.06f) scale = SquashScale;
            }
            else if (vt < 0.07f)
            {
                q = hit;
                scale = SquashScale;
            }
            else if (a.Stunned)
            {
                //  튕겨서 아래로 돌아 나온 뒤 자기 머리로 — 얼굴판 앞을 가로지르지 않게.
                if (vt < 0.13f) q = Quaternion.Slerp(hit, drop, (vt - 0.07f) / 0.06f);
                else
                {
                    float b = Mathf.Min(1f, (vt - 0.13f) / (BonkSeconds - 0.13f));
                    q = Quaternion.Slerp(drop, bonk, 1f - (1f - b) * (1f - b));
                    //  머리에 닿는 순간 망치도 납작해진다.
                    if (vt >= BonkSeconds && vt < BonkSeconds + 0.06f) scale = SquashScale;
                }
            }
            else q = Quaternion.Slerp(bonk, idle, Mathf.Clamp01(a.SinceStunEnd / 0.15f));

            if (a.Swung && !a.Done)
            {
                //  머리가 칠 자리보다 더 바깥으로 돌아 나가지 않게 옆면 자리 줄에 붙잡는다(바깥에 판 넷이 있다).
                //  손잡이는 그 머리를 향하고 길이는 늘거나 준다 — 늘어남·납작이 여기서 자연스럽게 나온다.
                float limit = Mathf.Abs(HitPoint(a.Dir).x);
                var head = pivot + q * Vector3.up * (HandleLength * scale.y);
                if (Mathf.Abs(head.x) > limit)
                {
                    head.x = Mathf.Sign(head.x) * limit;
                    var arm = head - pivot;
                    q = Quaternion.FromToRotation(Vector3.up, arm.normalized);
                    scale.y = arm.magnitude / HandleLength;
                }
            }
            return new Pose { Pivot = pivot, Rotation = HeadUpright(q), Scale = scale, Lean = lean };
        }

        /// <summary>
        /// 망치를 손잡이 축으로 돌려 머리 긴 축을 세운다: 탑 틀 좌우(x) 성분이 없는, 위를 향한 쪽으로.
        /// 그래서 옆면을 칠 때 머리가 얼굴판 쪽으로 눕지 않는다. 손잡이가 좌우로 거의 누우면 그냥 위쪽으로 세운다.
        /// </summary>
        public static Quaternion HeadUpright(Quaternion q)
        {
            var d = q * Vector3.up;
            var u = Vector3.Cross(d, Vector3.right);
            if (u.sqrMagnitude < 0.04f) u = Vector3.up - d * d.y;
            if (u.sqrMagnitude <= 1e-4f) return q;
            u.Normalize();
            if (u.y < 0f) u = -u;
            var x = q * Vector3.right;
            float angle = Mathf.Atan2(Vector3.Dot(d, Vector3.Cross(x, u)), Vector3.Dot(x, u)) * Mathf.Rad2Deg;
            return Quaternion.AngleAxis(angle, d) * q;
        }

        /// <summary>몸을 휘두르는 쪽으로 비트는 몫(0~1~0). 그림 시간(<see cref="VisualTime"/>)으로 잰다.</summary>
        public static float Twist(float vt)
            => vt < 0.4f ? Mathf.Sin(Mathf.Min(1f, vt / HitSeconds) * Mathf.PI * 0.5f) * Mathf.Max(0f, 1f - Mathf.Max(0f, vt - HitSeconds) / 0.3f) : 0f;

        /// <summary>기절한 몸이 좌우로 비틀거리는 각도(라디안, 시안 v5): 처음 크게 흔들리다 잦아들고 작게 계속.</summary>
        public static float StunRoll(float sinceStunStart, float now)
            => Mathf.Sin(now * 13f) * 0.3f * Mathf.Exp(-Mathf.Max(0f, sinceStunStart) * 1.2f) + Mathf.Sin(now * 7f) * 0.08f;

        /// <summary>기절한 몸의 세로 배율: 자기 망치가 머리에 닿는 순간(<see cref="BonkSeconds"/>) 납작해졌다 출렁이며 돌아온다. 가로는 2 - 이 값.</summary>
        public static float StunSquash(float sinceSwing)
        {
            float k = VisualTime(sinceSwing) - BonkSeconds;
            return k < 0f ? 1f : 1f - 0.14f * Mathf.Exp(-k * 5f) * Mathf.Cos(k * 32f);
        }

        /// <summary>휘두를 때 몸이 살짝 뛰는 높이(m).</summary>
        public static float Bob(float since) => since < 0.15f ? Mathf.Sin(Mathf.Min(1f, since / 0.15f) * Mathf.PI) * 0.04f : 0f;

        /// <summary>완주 뒤 몸이 뛰는 높이(m): 2.5초 동안 크게, 그 뒤 작게 계속.</summary>
        public static float FinishJump(float sinceDone) => Mathf.Abs(Mathf.Sin(sinceDone * 6.5f)) * (sinceDone < 2.5f ? 0.275f : 0.09f);
    }

    /// <summary>
    /// 선수 입장(시안 v7 INTRO 2.6초): 판이 열리기 전 카운트다운 3초 앞에서 돈다. 카메라가 경기장을 크게 한 바퀴 돌아 내 자리로 내려오고,
    /// 탑이 자리 순서대로 하늘에서 떨어져 쿵 내려앉는다. 진행은 판 여는 틱(출발 틱 + 입장 길이)에서 거꾸로 잰다 —
    /// 늦게 들어오거나 다시 붙어도 처음부터 다시 돌지 않고, 이미 지났으면 건너뛴다. 그림만 바꾸고 위치·판정은 건드리지 않는다.
    /// 시안은 유니티의 두 배 크기라 거리·높이는 반으로 옮겼다(시간은 그대로).
    /// </summary>
    public static class BrickWallIntro
    {
        private const float ProtoScale = 0.5f;

        /// <summary>입장 길이(초) — 규칙의 <see cref="BrickConfig.IntroTicks"/>와 같은 값.</summary>
        public const float Seconds = BrickConfig.IntroTicks * BrickConfig.TickSeconds;
        /// <summary>입장 뒤 3·2·1 카운트다운 길이(틱). 카운트다운은 판 여는 틱에 끝난다.</summary>
        public static readonly int CountdownTicks = (int)System.Math.Round(LOP.UI.RaceCountdown.CountSeconds / BrickConfig.TickSeconds);

        /// <summary>탑 낙하: 자리 i는 0.55 + i × 0.16초에 떨어지기 시작해 0.38초 뒤 닿는다. 시작 높이는 시안 16의 반.</summary>
        public const float DropDelay = 0.55f, DropStagger = 0.16f, DropSeconds = 0.38f;
        public const float DropHeight = 16f * ProtoScale;

        /// <summary>카메라 궤도: 시작 반지름은 탑 반지름 + 시안 17의 반, 높이 시안 14의 반, 원 가운데(시안 높이 2.2의 반)를 본다. 내 자리에서 -1.15바퀴 반 돌아 있다.</summary>
        public const float OrbitExtraRadius = 17f * ProtoScale, OrbitHeight = 14f * ProtoScale, OrbitLookHeight = 2.2f * ProtoScale;
        public const float OrbitAngle = -1.15f * Mathf.PI;

        /// <summary>
        /// 입장 진행(0~1). 입장 구간 = [판 여는 틱 − 입장 − 카운트다운, 판 여는 틱 − 카운트다운]. 구간 전 0, 뒤 1.
        /// 판 여는 틱을 아직 모르면(long.MaxValue) 0 — 입장 전이다.
        /// </summary>
        public static float IntroProgress(long tick, long matchStartTick) => IntroProgress((double)tick, matchStartTick);

        /// <summary>소수 틱(그리는 틱)으로 잰 입장 진행 — 프레임마다 부드럽게.</summary>
        public static float IntroProgress(double tick, long matchStartTick)
        {
            if (matchStartTick == long.MaxValue) return 0f;
            double begin = (double)matchStartTick - BrickConfig.IntroTicks - CountdownTicks;
            return Mathf.Clamp01((float)((tick - begin) / BrickConfig.IntroTicks));
        }

        /// <summary>
        /// 그림이 쓰는 입장 진행. 판 상태가 없으면 1(그릴 것이 없다). 판 여는 틱이나 그리는 틱을 모르면 판이 아직 대기 중일 때만 0,
        /// 이미 열렸거나 끝났으면 1(다시 붙은 사람에게 입장을 보이지 않는다).
        /// </summary>
        public static float Progress(BrickWallClientState state, double tick)
        {
            if (state?.Match == null) return 1f;
            bool waiting = state.Match.Phase == BrickPhase.Waiting;
            long open = state.OpenTick;
            if (open == long.MaxValue || double.IsNaN(tick)) return waiting ? 0f : 1f;
            return IntroProgress(tick, open);
        }

        /// <summary>자리 <paramref name="seat"/> 탑이 지금 하늘에 떠 있는 높이(m). 떨어지듯 빨라져 닿으면 0.</summary>
        public static float DropOffset(int seat, float progress)
        {
            float t = progress * Seconds;
            float k = Mathf.Clamp01((t - (DropDelay + seat * DropStagger)) / DropSeconds);
            return (1f - k) * (1f - k) * DropHeight;
        }

        /// <summary>탑이 닿은 뒤 위쪽 벽돌 배율(가로, 세로). 납작해졌다 출렁이며 0.22초에 1. 늘어나는 쪽은 틈(2 cm)을 넘지 않게 묶는다 — 맨 아래 벽돌에 닿지 않게.</summary>
        public static Vector2 Squash(float since)
        {
            float s = 1f - Mathf.Max(0f, since) * 4.5f;
            if (s <= 0f || since < 0f) return Vector2.one;
            float sq = Mathf.Max(Mathf.Sin(s * Mathf.PI * 2.2f) * s, -0.25f);
            return new Vector2(1f + 0.1f * sq, 1f - 0.16f * sq);
        }

        /// <summary>위 제목("벽 허물기"·"선수 입장")의 투명도: 처음·끝 0.3초에 나타났다 사라진다.</summary>
        public static float TitleAlpha(float progress)
        {
            float k = progress * Seconds;
            return Mathf.Clamp01(Mathf.Min(1f, k / 0.3f) * Mathf.Min(1f, (Seconds - k) / 0.3f));
        }

        /// <summary>제목 크기: 0.25초 동안 0.6배에서 1배로.</summary>
        public static float TitleScale(float progress)
        {
            float k = progress * Seconds;
            return k < 0.25f ? 0.6f + k / 0.25f * 0.4f : 1f;
        }

        /// <summary>
        /// 아래 이름표 크기. 자리 i의 탑이 닿을 즈음(0.55 + i × 0.16 + 0.3초) 튀어나온다: 0.5배 → 1.15배(0.12초) → 1배(0.1초). 그 전엔 0(안 보임).
        /// </summary>
        public static float ChipScale(int seat, float progress)
        {
            float kk = progress * Seconds - (DropDelay + seat * DropStagger + 0.3f);
            if (kk < 0f) return 0f;
            if (kk < 0.12f) return 0.5f + kk / 0.12f * 0.65f;
            if (kk < 0.22f) return 1.15f - (kk - 0.12f) / 0.1f * 0.15f;
            return 1f;
        }
    }

    /// <summary>
    /// 생기 연출(시안 v6)의 순수 식 — 막판 긴장·추월·잔해·쳐다보기·끝 연출. 그림·소리만 바꾸고 위치·판정·기록은 건드리지 않는다.
    /// 거리·높이는 시안의 반(시안은 유니티의 두 배 크기), 시간은 그대로.
    /// </summary>
    public static class BrickWallAlive
    {
        // ---------------------------------------------------------------- 막판 긴장

        /// <summary>막판: 내 남은 벽돌이 이 수 이하.</summary>
        public const int TenseRemaining = 3;
        /// <summary>막판 카메라 다가감(m) — 시안 아래 0.45·앞 1.1의 반.</summary>
        public const float TenseCameraDown = 0.45f * 0.5f, TenseCameraIn = 1.1f * 0.5f;
        /// <summary>긴장 값이 따라가는 빠르기(1/초).</summary>
        public const float TensionRate = 4f;
        /// <summary>박수(관중 들썩) 길이(초)·높이(m, 시안 0.22의 반).</summary>
        public const float ClapSeconds = 0.15f, ClapLift = 0.22f * 0.5f;
        /// <summary>가장자리 어둠: 박자에서 이 초 동안 짙어졌다 돌아온다.</summary>
        public const float VignetteBeatSeconds = 0.35f;
        public static readonly Color VignetteColor = new Color(90f / 255f, 0f, 20f / 255f);
        /// <summary>가장자리 어둠이 덮는 띠 — 화면 가장자리에서 안쪽으로 이 몫(0~1)까지만. 그 안쪽(얼굴판·판 넷)은 늘 0.</summary>
        public const float VignetteBand = 0.1f;
        public const string LastThreeText = "마지막 3개!";
        public static readonly Color LastThreeColor = new Color(1f, 0.624f, 0.11f);

        /// <summary>막판인가: 판 중(Live)·내가 아직 못 끝냄·남은 벽돌 3개 이하.</summary>
        public static bool IsTense(BrickPlayer me, BrickPhase phase)
            => me != null && phase == BrickPhase.Live && !me.Done && me.Remaining > 0 && me.Remaining <= TenseRemaining;

        /// <summary>심장 박자 간격(초): 남은 3·2·1 → 0.6·0.5·0.42. 막판이 아니면 0.6.</summary>
        public static float HeartInterval(int remaining)
        {
            switch (remaining)
            {
                case 1: return 0.42f;
                case 2: return 0.5f;
                default: return 0.6f;
            }
        }

        /// <summary>"마지막 3개!"는 판당 한 번 — 판 중에 내가 깨서 남은 벽돌이 딱 3이 됐을 때.</summary>
        public static bool ShouldSayLastThree(bool said, int remainingAfter, bool live)
            => !said && live && remainingAfter == TenseRemaining;

        /// <summary>판이 되감겨 남은 수가 다시 4개 이상이 되면 "마지막 3개!"를 다시 말할 수 있게 푼다.</summary>
        public static bool ResetLastThree(bool said, int remaining) => said && remaining <= TenseRemaining;

        /// <summary>박수 들썩 높이(m): 박자 뒤 0.15초 동안 줄어든다. 긴장이 0.3 넘을 때만.</summary>
        public static float Clap(float sinceBeat, float tension)
            => tension > 0.3f && sinceBeat >= 0f && sinceBeat < ClapSeconds ? (1f - sinceBeat / ClapSeconds) * ClapLift : 0f;

        /// <summary>가장자리 어둠 진하기(0~1): (0.18 + 0.22 × 박자) × 긴장. 긴장이 거의 없으면 0.</summary>
        public static float VignetteAlpha(float tension, float sinceBeat)
        {
            if (tension <= 0.05f) return 0f;
            float beat = sinceBeat >= 0f ? Mathf.Max(0f, 1f - sinceBeat / VignetteBeatSeconds) : 0f;
            return (0.18f + 0.22f * beat) * tension;
        }

        /// <summary>
        /// 가장자리 어둠 무늬(0~1) — 화면 비율 자리 <paramref name="viewport"/>에서. 가장 가까운 가장자리에서 띠(<see cref="VignetteBand"/>) 안쪽만 칠하고,
        /// 띠 안쪽은 0이라 얼굴판·판 넷을 덮지 않는다.
        /// </summary>
        public static float VignetteWeight(Vector2 viewport)
        {
            float d = Mathf.Min(Mathf.Min(viewport.x, 1f - viewport.x), Mathf.Min(viewport.y, 1f - viewport.y));
            if (d >= VignetteBand) return 0f;
            float k = 1f - Mathf.Max(0f, d) / VignetteBand;
            return k * k;
        }

        // ---------------------------------------------------------------- 추월

        public const string OvertakeUpText = "추월!", OvertakeDownText = "추월당함";
        /// <summary>판 시작 뒤 이 초가 지나야 추월을 알린다(시작 직후 등수가 자리 잡는 것은 추월이 아니다).</summary>
        public const float OvertakeGraceSeconds = 1f;
        /// <summary>순위표 내 줄 번쩍임(초).</summary>
        public const float RankFlashSeconds = 0.8f;

        // ---------------------------------------------------------------- 잔해

        /// <summary>자리당 잔해 상한 — 넘치면 가장 오래된 조각을 다시 쓴다.</summary>
        public const int RubbleMax = 48;
        /// <summary>깨질 때마다 잔해 둘.</summary>
        public const int RubblePerBreak = 2;
        /// <summary>받침대 위에서 옆 바닥으로 떨어지는 시간(초).</summary>
        public const float RubbleFallSeconds = 0.38f;

        // ---------------------------------------------------------------- 캐릭터 반응

        /// <summary>콤보 5 이상 맞힘에 깡충(m, 시안 0.13·0.22의 반) — 0.3초.</summary>
        public static float ComboHop(int combo, bool ok, float since)
        {
            if (!ok || combo < 5 || since < 0f || since >= 0.3f) return 0f;
            return Mathf.Sin(since / 0.3f * Mathf.PI) * (combo >= 10 ? 0.22f : 0.13f) * 0.5f;
        }

        /// <summary>콤보 10 이상이면 깨질 때 망치에 불씨(20 이상은 보라).</summary>
        public const int EmberCombo = 10, EmberPurpleCombo = 20;

        /// <summary>쳐다보기 길이(초): 판 중 남 완주 1.2초, 끝 3초.</summary>
        public const float LookFinishSeconds = 1.2f, LookFinaleSeconds = 3f;
        /// <summary>고개를 돌리는 최대 각도(라디안).</summary>
        public const float LookMax = 1.3f;

        /// <summary>
        /// 자리 <paramref name="from"/>의 몸이 자리 <paramref name="to"/>의 탑을 보려면 돌릴 각도(라디안, 유니티 y축 — 양수가 위에서 봐 시계 방향).
        /// 몸은 원래 제 탑(원 안쪽)을 본다. ±1.3 안으로 묶는다.
        /// </summary>
        public static float LookYaw(int from, int to, int n)
        {
            if (from == to || n <= 0) return 0f;
            var frame = Quaternion.Inverse(BrickWallLayout.FrameRotation(from, n));
            var body = BrickWallSeats.BodyPos(from, n);
            var d = frame * (BrickWallSeats.TowerPos(to, n) - body);
            //  몸 앞은 틀 -z. 각도 θ만큼 y축으로 돌리면 앞이 (-sinθ, -cosθ)가 된다.
            float yaw = Mathf.Atan2(-d.x, -d.z);
            return Mathf.Clamp(yaw, -LookMax, LookMax);
        }

        /// <summary>쳐다보기 세기(0~1): 0.15초에 돌아보고, 끝나기 0.2초 전부터 되돌린다.</summary>
        public static float LookWeight(float since, float duration)
        {
            if (since <= 0f || since > duration) return 0f;
            return Mathf.Min(1f, since / 0.15f) * Mathf.Min(1f, (duration - since) / 0.2f);
        }

        // ---------------------------------------------------------------- 관중 파도·끝 연출

        /// <summary>파도 빠르기(라디안/초)·폭 지수·높이(m, 시안 0.75의 반)·끝나기 전 잦아드는 시간(초).</summary>
        public const float WaveSpeed = 2.6f, WavePower = 24f, WaveLiftMax = 0.75f * 0.5f, WaveFadeSeconds = 0.6f;
        /// <summary>파도 길이(초): 판 중 완주, 판 끝.</summary>
        public const float WaveFinishSeconds = 2.2f, WaveFinaleSeconds = 5f;

        /// <summary>
        /// 관중 한 자리(각도 <paramref name="spot"/>)의 파도 높이. 파도는 출발 각도 <paramref name="origin"/>에서 양쪽으로 퍼지며 돈다.
        /// </summary>
        public static float WaveLift(float spot, float origin, float since, float duration)
        {
            if (since < 0f || since >= duration) return 0f;
            float head = origin + since * WaveSpeed;
            float d1 = Mathf.Cos(spot - head), d2 = Mathf.Cos(spot - (2f * origin - head));
            float fade = Mathf.Min(1f, (duration - since) / WaveFadeSeconds);
            return WaveLiftMax * fade * (Mathf.Pow(Mathf.Max(0f, d1), WavePower) + Mathf.Pow(Mathf.Max(0f, d2), WavePower));
        }

        /// <summary>끝 카메라가 1등 탑 앞으로 가는 시간(초)·스포트라이트가 켜지는 시간(초). 결과 화면(<see cref="BrickConfig.EndGraceTicks"/>) 전에 끝난다.</summary>
        public const float FinaleCameraSeconds = 0.9f, SpotlightFadeSeconds = 0.35f;
        /// <summary>스포트라이트 원뿔이 위에서 내려오며 다 펼쳐지는 시간(초) — 시안 0.2 + k × 3.</summary>
        public static readonly float SpotlightGrowSeconds = 0.8f / 3f;
        /// <summary>스포트라이트 불투명도(시안 원뿔 0.3, 바닥 원 0.22) — 약하게.</summary>
        public const float SpotlightConeAlpha = 0.3f, SpotlightDiscAlpha = 0.22f;

        /// <summary>끝 연출이 다 끝나는 시간(초): 카메라·스포트라이트 중 늦은 쪽. 파도는 결과 화면에 잘려도 된다.</summary>
        public static float FinaleSettleSeconds => Mathf.Max(FinaleCameraSeconds, Mathf.Max(SpotlightFadeSeconds, SpotlightGrowSeconds));

        /// <summary>1등 자리(순위표와 같은 순서 — <see cref="UI.BrickWallHudViewModel.CompareRank"/>). 선수가 없으면 -1(끝 카메라 없음).</summary>
        public static int FinaleSeat(List<BrickPlayer> players)
        {
            if (players == null || players.Count == 0) return -1;
            BrickPlayer best = null;
            foreach (var p in players)
            {
                if (p == null) continue;
                if (best == null || UI.BrickWallHudViewModel.CompareRank(p, best) < 0) best = p;
            }
            return best != null && best.Seat >= 0 ? best.Seat : -1;
        }

        /// <summary>끝 카메라가 가는 자리 — 1등 탑 틀에서(시안 (3.4, 6.8, +11)의 반, 화면 오른쪽 위 앞). 1등 받침대 위를 본다.</summary>
        public static readonly Vector3 FinaleCameraOffset = new Vector3(BrickWallLayout.LateralX(1.7f), 3.4f, 5.5f);
        public static readonly Vector3 FinaleLookOffset = new Vector3(0f, BrickWallLayout.PedestalH + 0.3f, -0.2f);

        /// <summary>끝 카메라 진행(0~1, 빠르게 출발해 천천히 닿는다).</summary>
        public static float FinaleEase(float since)
        {
            float k = Mathf.Clamp01(since / FinaleCameraSeconds);
            return 1f - (1f - k) * (1f - k);
        }
    }

    /// <summary>
    /// 추월 감지: 내 등수가 실제로 바뀐 순간만 알린다. 처음 본 등수(0→n), 판 시작 1초 안, 판 밖, 내가 이미 끝낸 뒤에는 알리지 않는다.
    /// 등수는 순위표와 같은 순서(<see cref="UI.BrickWallHudViewModel.CompareRank"/>)로 잰 것을 받는다.
    /// </summary>
    public sealed class BrickOvertakeTracker
    {
        private int last;

        /// <summary>+1 추월(등수 오름), -1 추월당함, 0 없음.</summary>
        public int Update(int rank, bool live, double secondsSinceStart, bool meDone)
        {
            int r = 0;
            if (live && !meDone && last > 0 && rank > 0 && rank != last && secondsSinceStart > BrickWallAlive.OvertakeGraceSeconds)
                r = rank < last ? 1 : -1;
            last = rank;
            return r;
        }
    }

    /// <summary>
    /// 막판 긴장 값(0~1)과 심장 박자. 막판이면 1로, 아니면 0으로 부드럽게 따라가고, 막판 동안 남은 수에 맞는 간격으로 박자를 낸다.
    /// </summary>
    public sealed class BrickTension
    {
        private float next;

        public float Value { get; private set; }
        /// <summary>마지막 박자 시각. 없으면 음수 큰 값.</summary>
        public float LastBeat { get; private set; } = -100f;

        /// <summary>한 프레임. 이번에 박자가 났으면 true(심장 소리 자리).</summary>
        public bool Step(bool tense, int remaining, float now, float dt)
        {
            Value += ((tense ? 1f : 0f) - Value) * Mathf.Min(1f, dt * BrickWallAlive.TensionRate);
            if (!tense || now < next) return false;
            LastBeat = now;
            next = now + BrickWallAlive.HeartInterval(remaining);
            return true;
        }

        public float SinceBeat(float now) => now - LastBeat;
    }

    /// <summary>순위표 줄이 바뀐 자리로 미끄러져 간다(시안: 프레임마다 남은 거리의 0.22). 처음 본 줄은 제자리.</summary>
    public sealed class BrickRankSlide
    {
        private readonly Dictionary<string, float> at = new Dictionary<string, float>();

        /// <summary>줄 <paramref name="id"/>가 지금 그릴 자리 − 목표 자리(줄 단위). 0이면 제자리.</summary>
        public float Step(string id, int target, float dt)
        {
            if (!at.TryGetValue(id, out float y)) y = target;
            float k = 1f - Mathf.Pow(1f - 0.22f, Mathf.Max(0f, dt) * 60f);
            y += (target - y) * k;
            if (Mathf.Abs(target - y) < 0.3f / 22f) y = target;
            at[id] = y;
            return y - target;
        }
    }

    /// <summary>내 자리 뒤 위에서 원 가운데 쪽 아래를 보는 카메라 자리.</summary>
    public static class BrickWallCameraPose
    {
        public const float FieldOfView = 36f;
        public const float Back = 5.4f;
        public const float Height = 3.8f;
        public const float LookInward = 1.6f;
        public const float LookHeight = 0.9f;
        /// <summary>흔들림 길이(초): 내가 틀렸을 때(시안 v5). 맞혔을 때는 흔들지 않는다.</summary>
        public const float MissShakeSeconds = 0.35f;
        /// <summary>남은 흔들림 1초당 옆·위로 흔드는 폭(m) — 시안 값의 반(시안은 유니티의 두 배 크기). 약하게.</summary>
        public const float ShakeSide = 0.06f, ShakeUp = 0.03f;

        /// <summary>이 사건에 카메라를 몇 초 흔드나. 내 틀림만, 나머지는 0(입장 때 탑이 떨어지는 것도 흔들지 않는다 — 시안 v7).</summary>
        public static float ShakeFor(BrickWallFxEvent e)
            => e.Mine && e.Kind == BrickWallFxKind.Miss ? MissShakeSeconds : 0f;

        /// <summary>흔들림 자리(옆, 위 — m). <paramref name="remaining"/>은 남은 흔들림(초), 남은 만큼 작아진다.</summary>
        public static Vector2 ShakeOffset(float remaining, float now)
            => remaining <= 0f ? Vector2.zero : new Vector2(Mathf.Sin(now * 90f) * ShakeSide * remaining, Mathf.Cos(now * 77f) * ShakeUp * remaining);

        public static void Place(int seat, int n, float shakeSideways, out Vector3 position, out Quaternion rotation)
            => Place(seat, n, shakeSideways, 0f, out position, out rotation);

        public static void Place(int seat, int n, float shakeSideways, float shakeUp, out Vector3 position, out Quaternion rotation)
            => Place(seat, n, shakeSideways, shakeUp, 0f, out position, out rotation);

        /// <summary>
        /// 평소 자리. <paramref name="tension"/>(0~1, 막판 긴장)만큼 살짝 다가간다 — 아래로 <see cref="BrickWallAlive.TenseCameraDown"/>,
        /// 앞으로 <see cref="BrickWallAlive.TenseCameraIn"/>. 보는 곳은 그대로라 얼굴판·판 넷 배치는 거의 같다.
        /// </summary>
        public static void Place(int seat, int n, float shakeSideways, float shakeUp, float tension, out Vector3 position, out Quaternion rotation)
        {
            PlaceLook(seat, n, shakeSideways, shakeUp, tension, out position, out var look);
            rotation = Quaternion.LookRotation(look - position, Vector3.up);
        }

        private static void PlaceLook(int seat, int n, float shakeSideways, float shakeUp, float tension, out Vector3 position, out Vector3 look)
        {
            var radial = BrickWallLayout.RadialOf(seat, n);
            var tower = BrickWallSeats.TowerPos(seat, n);
            var right = Vector3.Cross(Vector3.up, -radial);
            float t = Mathf.Clamp01(tension);
            position = tower + radial * (Back - BrickWallAlive.TenseCameraIn * t)
                + Vector3.up * (Height - BrickWallAlive.TenseCameraDown * t + shakeUp) + right * shakeSideways;
            look = tower - radial * LookInward + Vector3.up * LookHeight;
        }

        /// <summary>
        /// 끝 카메라(시안 placeCam 끝 갈래): 평소 자리에서 1등 탑 앞 오른쪽 위로 0.9초에 옮겨 가며 1등 받침대 위를 본다.
        /// <paramref name="since"/>가 <see cref="BrickWallAlive.FinaleCameraSeconds"/>를 넘으면 그 자리에 머문다.
        /// </summary>
        public static void PlaceFinale(int mySeat, int firstSeat, int n, float since, out Vector3 position, out Quaternion rotation)
        {
            PlaceLook(mySeat, n, 0f, 0f, 0f, out var p0, out var l0);
            var tower = BrickWallSeats.TowerPos(firstSeat, n);
            var frame = BrickWallLayout.FrameRotation(firstSeat, n);
            var p1 = tower + frame * BrickWallAlive.FinaleCameraOffset;
            var l1 = tower + frame * BrickWallAlive.FinaleLookOffset;
            float e = BrickWallAlive.FinaleEase(since);
            //  곧게 옮기면 건너편 1등에게 갈 때 가운데 트로피 위를 지나며 바닥을 내려다본다 — 경기장 바깥을 돌아서 간다.
            float a0 = Mathf.Atan2(p0.x, p0.z), a1 = Mathf.Atan2(p1.x, p1.z);
            float a = a0 + Mathf.DeltaAngle(a0 * Mathf.Rad2Deg, a1 * Mathf.Rad2Deg) * Mathf.Deg2Rad * e;
            float r = Mathf.Lerp(new Vector2(p0.x, p0.z).magnitude, new Vector2(p1.x, p1.z).magnitude, e);
            position = new Vector3(Mathf.Sin(a) * r, Mathf.Lerp(p0.y, p1.y, e), Mathf.Cos(a) * r);
            rotation = Quaternion.LookRotation(Vector3.Lerp(l0, l1, e) - position, Vector3.up);
        }

        /// <summary>
        /// 입장 카메라(시안 placeCam 입장 갈래): 경기장을 넓게 돌다 천천히 시작해 천천히 멈추며(easeInOut) 내 자리 평소 자세로 내려온다.
        /// 진행 1이면 <see cref="Place"/>(흔들림 0)와 같다.
        /// </summary>
        public static void PlaceIntro(int seat, int n, float progress, out Vector3 position, out Quaternion rotation)
        {
            float k = Mathf.Clamp01(progress);
            float e = k < 0.5f ? 2f * k * k : 1f - (-2f * k + 2f) * (-2f * k + 2f) * 0.5f;
            var radial = BrickWallLayout.RadialOf(seat, n);
            float towerR = BrickWallSeats.TowerRadius(n);
            float a = Mathf.Atan2(radial.x, radial.z) + (1f - e) * BrickWallIntro.OrbitAngle;
            float r = Mathf.Lerp(towerR + BrickWallIntro.OrbitExtraRadius, towerR + Back, e);
            float h = Mathf.Lerp(BrickWallIntro.OrbitHeight, Height, e);
            position = new Vector3(Mathf.Sin(a) * r, h, Mathf.Cos(a) * r);
            var tower = BrickWallSeats.TowerPos(seat, n);
            var look = Vector3.Lerp(Vector3.up * BrickWallIntro.OrbitLookHeight, tower - radial * LookInward + Vector3.up * LookHeight, e);
            rotation = Quaternion.LookRotation(look - position, Vector3.up);
        }
    }

    /// <summary>
    /// 선수마다 마지막 쓸기 틱을 기억해 "새 쓸기가 생겼나"를 알려 준다. 처음 본 선수는 알리지 않는다(들어와 보니 이미 쓸어 둔 것).
    /// 틱이 지금까지 본 가장 큰 값을 넘을 때만 센다 — 서버 상태가 와서 내 예측을 되감았다 다시 얹어도 같은 쓸기를 두 번 알리지 않는다.
    /// </summary>
    public sealed class BrickSwingTracker
    {
        public struct Swing
        {
            public int Dir;
            public bool Ok;
            /// <summary>벽돌이 깨졌다(맨 아래가 한 칸 줄었다). 방해 벽돌 첫 방은 false.</summary>
            public bool Broke;
            public bool BrokenJunk;
            /// <summary>이번에 깨진 벽돌 수(맞힘일 때). 남 선수는 스냅 하나에 쓸기가 여럿 실려 올 수 있다.</summary>
            public int Broken;
            public int BrokenInk;
            public int BrokenEmoji;
            /// <summary>쓸기 전 맨 아래 벽돌의 판 배치 번호·순번(빠르기 판정이 "판 바뀐 첫 벽돌"을 가린다).</summary>
            public int CellLayout, CellIdx;
        }

        private struct Seen
        {
            public long Tick;
            public int Idx;
            public bool Junk;
            public int Ink, Emoji, Layout;
        }

        private readonly Dictionary<string, Seen> seen = new Dictionary<string, Seen>();

        public bool Detect(BrickPlayer p, out Swing swing)
        {
            swing = default;
            bool had = seen.TryGetValue(p.EntityId, out var prev);
            var cell = p.Current;
            seen[p.EntityId] = new Seen
            {
                Tick = had ? System.Math.Max(prev.Tick, p.LastTick) : p.LastTick, Idx = p.Idx,
                Junk = cell != null && cell.Junk, Ink = cell?.Ink ?? 0, Emoji = cell?.Emoji ?? 0, Layout = cell?.Layout ?? -1,
            };
            if (!had || p.LastTick < 0 || p.LastTick <= prev.Tick) return false;
            swing = new Swing
            {
                Dir = p.LastDir, Ok = p.LastOk, Broke = p.LastOk && p.Idx > prev.Idx, Broken = p.LastOk && p.Idx > prev.Idx ? p.Idx - prev.Idx : 0,
                BrokenJunk = prev.Junk, BrokenInk = prev.Ink, BrokenEmoji = prev.Emoji,
                CellLayout = prev.Layout, CellIdx = prev.Idx,
            };
            return true;
        }

        public void Forget(string entityId) => seen.Remove(entityId);
    }

    /// <summary>그림이 읽는 선수 목록: 내 선수는 예측(Me), 나머지는 서버 상태 그대로.</summary>
    public static class BrickWallViewPlayers
    {
        public static void Collect(BrickWallClientState state, List<BrickPlayer> into)
        {
            into.Clear();
            if (state?.Match == null) return;
            string me = state.MyEntityId;
            var all = state.Match.Players;
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                into.Add(p.EntityId == me && state.Me != null ? state.Me : p);
            }
        }
    }
}
