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
        public const float FrontZ = BrickD * 0.5f + 0.002f, FrontThickness = 0.01f;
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
    /// 방해 상자 비행(시안 v5 fxLaunchJunk): 보낸 탑 위에서 받는 탑 둘째 벽돌 자리까지 포물선. 진행은 착지 틱에서 거꾸로 잰다(규칙의 비행 시간 그대로).
    /// 상자는 둘째 칸 자리에 떨어지고 맨 아래 벽돌은 건드리지 않는다 — 위쪽 벽돌만 납작해졌다 돌아온다.
    /// </summary>
    public static class BrickWallJunkFlight
    {
        /// <summary>
        /// 날아가는 상자 크기(벽돌 대비), 보낸 탑 받침대 위 높이, 포물선 꼭대기 높이(m).
        /// 시안의 3.5 m는 이 카메라(탑 가까이)에선 비행 내내 화면 위로 나가 상자가 안 보여서, 화면 안에 머무는 낮은 포물선으로 줄였다.
        /// </summary>
        public const float CrateScale = 0.72f, LaunchLift = 0.8f, Arc = 0.45f;

        public static Vector3 LaunchPoint(int seat, int n) => BrickWallSeats.TowerPos(seat, n) + Vector3.up * (BrickWallLayout.PedestalH + LaunchLift);

        /// <summary>받는 탑의 둘째 벽돌 가운데 — 방해 벽돌이 끼는 자리(지금 칸 바로 다음).</summary>
        public static Vector3 LandPoint(int seat, int n) => BrickWallSeats.TowerPos(seat, n) + Vector3.up * BrickWallLayout.BrickCenterY(1);

        /// <summary>비행 진행(0~1): 착지 틱 기준. 틱을 모르면 null.</summary>
        public static float? Progress(long landTick, double tick)
        {
            if (double.IsNaN(tick)) return null;
            return Mathf.Clamp01((float)((tick - (landTick - BrickConfig.JunkFlightTicks)) / BrickConfig.JunkFlightTicks));
        }

        public static float Seconds => BrickConfig.JunkFlightTicks * BrickConfig.TickSeconds;

        /// <summary>
        /// 옆으로는 먼저 다 와 있고 끝에 위에서 내려앉는다 — 포물선이 낮아도 옆에서 비스듬히 들어와 얼굴판을 스치지 않게.
        /// </summary>
        public static Vector3 Position(Vector3 from, Vector3 to, float k)
        {
            float side = 1f - (1f - k) * (1f - k);
            var p = Vector3.Lerp(from, to, side);
            p.y = Mathf.Lerp(from.y, to.y, k) + Mathf.Sin(k * Mathf.PI) * Arc;
            return p;
        }

        /// <summary>
        /// 상자 자세: 날아가는 중간엔 빙글빙글 돌고(<paramref name="spin"/> 라디안/초), 떨어질 땐 받는 탑 틀에 맞춰 반듯이 앉는다 —
        /// 비스듬히 내려앉으면 모서리가 맨 아래 얼굴판에 걸친다. 포물선이 낮아 처음(내 탑에서 뜰 때)과 끝(내 탑에 앉을 때) 모두
        /// 얼굴판 바로 위를 지나므로, 도는 것은 비행 가운데에만 몰고 두 끝 무렵엔 반듯하다.
        /// </summary>
        public static Quaternion Rotation(Quaternion landFrame, Vector3 spin, float k)
            => landFrame * Quaternion.Euler(spin * (Mathf.Rad2Deg * Seconds * 14f * k * k * (1f - k) * (1f - k) * (1f - k)));

        /// <summary>착지 뒤 위쪽 벽돌 배율(가로, 세로). 납작해졌다 출렁이며 0.22초에 1. 늘어나는 쪽은 틈(2 cm)을 넘지 않게 묶는다 — 맨 아래 벽돌에 닿지 않게.</summary>
        public static Vector2 Squash(float since)
        {
            float s = 1f - Mathf.Max(0f, since) * 4.5f;
            if (s <= 0f || since < 0f) return Vector2.one;
            float sq = Mathf.Max(Mathf.Sin(s * Mathf.PI * 2.2f) * s, -0.25f);
            return new Vector2(1f + 0.1f * sq, 1f - 0.16f * sq);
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
        /// <summary>흔들림 길이(초): 내가 틀렸을 때, 방해 상자가 내 탑에 떨어졌을 때(시안 v5). 맞혔을 때는 흔들지 않는다.</summary>
        public const float MissShakeSeconds = 0.35f, LandShakeSeconds = 0.25f;
        /// <summary>남은 흔들림 1초당 옆·위로 흔드는 폭(m) — 시안 값의 반(시안은 유니티의 두 배 크기). 약하게.</summary>
        public const float ShakeSide = 0.06f, ShakeUp = 0.03f;

        /// <summary>이 사건에 카메라를 몇 초 흔드나. 내 틀림·내 탑 방해 착지만, 나머지는 0.</summary>
        public static float ShakeFor(BrickWallFxEvent e)
        {
            if (!e.Mine) return 0f;
            return e.Kind == BrickWallFxKind.Miss ? MissShakeSeconds : e.Kind == BrickWallFxKind.JunkLand ? LandShakeSeconds : 0f;
        }

        /// <summary>흔들림 자리(옆, 위 — m). <paramref name="remaining"/>은 남은 흔들림(초), 남은 만큼 작아진다.</summary>
        public static Vector2 ShakeOffset(float remaining, float now)
            => remaining <= 0f ? Vector2.zero : new Vector2(Mathf.Sin(now * 90f) * ShakeSide * remaining, Mathf.Cos(now * 77f) * ShakeUp * remaining);

        public static void Place(int seat, int n, float shakeSideways, out Vector3 position, out Quaternion rotation)
            => Place(seat, n, shakeSideways, 0f, out position, out rotation);

        public static void Place(int seat, int n, float shakeSideways, float shakeUp, out Vector3 position, out Quaternion rotation)
        {
            var radial = BrickWallLayout.RadialOf(seat, n);
            var tower = BrickWallSeats.TowerPos(seat, n);
            var right = Vector3.Cross(Vector3.up, -radial);
            position = tower + radial * Back + Vector3.up * (Height + shakeUp) + right * shakeSideways;
            var look = tower - radial * LookInward + Vector3.up * LookHeight;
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
            public int BrokenInk;
            public int BrokenEmoji;
        }

        private struct Seen
        {
            public long Tick;
            public int Idx;
            public bool Junk;
            public int Ink, Emoji;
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
                Junk = cell != null && cell.Junk, Ink = cell?.Ink ?? 0, Emoji = cell?.Emoji ?? 0,
            };
            if (!had || p.LastTick < 0 || p.LastTick <= prev.Tick) return false;
            swing = new Swing
            {
                Dir = p.LastDir, Ok = p.LastOk, Broke = p.LastOk && p.Idx > prev.Idx,
                BrokenJunk = prev.Junk, BrokenInk = prev.Ink, BrokenEmoji = prev.Emoji,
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
