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
        public const float PedestalH = 0.95f;
        public static readonly Vector3 PedestalSize = new Vector3(1.35f, PedestalH, 0.75f);
        public const float Gap = 0.02f;
        public const int MaxVisible = 5;
        public const float DropSeconds = 0.12f;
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

        /// <summary>벽돌 하나 깨진 뒤 탑이 한 칸 위에서 내려앉는 높이 차. 방금 깨졌으면 한 칸, 0.12초 뒤 0.</summary>
        public static float DropOffset(float secondsSince)
        {
            float k = Mathf.Clamp01(secondsSince / DropSeconds);
            return (BrickH + Gap) * (1f - k * (2f - k));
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

    /// <summary>망치 자세(탑 틀 기준). 몸 쪽(+z)에서 탑을 향해 휘두른다.</summary>
    public static class BrickWallHammerPose
    {
        public const float HandleLength = 0.75f;
        public const float HandHeight = 0.7f;
        /// <summary>손잡이 뿌리(손)가 몸에서 탑 쪽으로 이만큼 나와 있다.</summary>
        public const float HandForward = 0.225f;
        public const float SwingHitSeconds = 0.07f;

        /// <summary>쓸기 방향 → 화면 오른쪽으로 쓸면 +1, 왼쪽이면 -1. (0=↖ 1=↙ 2=↗ 3=↘)</summary>
        public static int Side(int dir) => dir >= 2 ? 1 : -1;

        /// <summary>위쪽 답(↖↗)이면 true.</summary>
        public static bool IsUp(int dir) => dir % 2 == 0;

        /// <summary>손(손잡이 뿌리) 자리 — 몸 위치(탑 틀 좌표)에서 손 높이, 탑 쪽으로 조금.</summary>
        public static Vector3 Pivot(Vector3 bodyInFrame) => new Vector3(bodyInFrame.x, HandHeight, bodyInFrame.z - HandForward);

        public static Vector3 DefaultPivot => Pivot(new Vector3(0f, 0f, BrickWallSeats.BodyOffset));

        /// <summary>맞힐 자리: 답이 위쪽이면 벽돌 반대편 아래 모서리, 아래쪽이면 반대편 위 모서리(탑 틀).</summary>
        public static Vector3 HitPoint(int dir)
        {
            float x = BrickWallLayout.LateralX(-Side(dir) * BrickWallLayout.BrickW * 0.42f);
            float y = BrickWallLayout.PedestalH + (IsUp(dir) ? 0.09f : BrickWallLayout.BrickH - 0.05f);
            return new Vector3(x, y, BrickWallLayout.BrickD * 0.5f + 0.05f);
        }

        public static Vector3 HitDirection(int dir, Vector3 pivot) => (HitPoint(dir) - pivot).normalized;

        public static Vector3 WindDirection(int dir)
            => new Vector3(BrickWallLayout.LateralX(-Side(dir)), IsUp(dir) ? -0.55f : 1.4f, IsUp(dir) ? 0.2f : 0.9f).normalized;

        /// <summary>틀렸을 때 튕겨 자기 정수리로 가는 방향.</summary>
        public static Vector3 BonkDirection(int dir) => new Vector3(BrickWallLayout.LateralX(-Side(dir) * 0.15f), 0.55f, 1f).normalized;

        /// <summary>
        /// 망치 방향(손잡이 위쪽 축을 어디로 돌리나). 휘두른 적 없으면 들어 올림과 맞힐 자리 사이 대기 자세.
        /// 들어 올림 → 0.07초 맞힐 자리, 맞았으면 0.3초 뒤 반쯤 복귀, 틀렸으면 0.09~0.23초에 정수리로 튕김.
        /// </summary>
        public static Quaternion Rotation(int dir, bool ok, bool swung, float since, Vector3 pivot)
        {
            var wind = Quaternion.FromToRotation(Vector3.up, WindDirection(dir));
            var hit = Quaternion.FromToRotation(Vector3.up, HitDirection(dir, pivot));
            if (!swung) return Quaternion.Slerp(wind, hit, 0.35f);
            float e = Mathf.Clamp01((since - 0.02f) / SwingHitSeconds);
            var q = Quaternion.Slerp(wind, hit, e * e);
            if (!ok && since > 0.09f)
            {
                var bonk = Quaternion.FromToRotation(Vector3.up, BonkDirection(dir));
                return Quaternion.Slerp(hit, bonk, Mathf.Clamp01((since - 0.09f) / 0.14f));
            }
            if (ok && since > 0.3f)
            {
                return Quaternion.Slerp(hit, wind, Mathf.Clamp01((since - 0.3f) / 0.25f) * 0.6f);
            }
            return q;
        }

        /// <summary>몸을 휘두르는 쪽으로 비트는 몫(0~1~0).</summary>
        public static float Twist(float since)
            => since < 0.35f ? Mathf.Sin(Mathf.Min(1f, since / 0.1f) * Mathf.PI * 0.5f) * (1f - Mathf.Max(0f, since - 0.1f) / 0.25f) : 0f;

        /// <summary>휘두를 때 몸이 살짝 뛰는 높이(m).</summary>
        public static float Bob(float since) => Mathf.Max(0f, Mathf.Sin(Mathf.Min(1f, since / 0.12f) * Mathf.PI)) * 0.04f;
    }

    /// <summary>내 자리 뒤 위에서 원 가운데 쪽 아래를 보는 카메라 자리.</summary>
    public static class BrickWallCameraPose
    {
        public const float FieldOfView = 36f;
        public const float Back = 4.9f;
        public const float Height = 3.6f;
        public const float LookInward = 1.6f;
        public const float LookHeight = 0.6f;
        public const float ShakeSeconds = 0.35f;
        public const float ShakeAmplitude = 0.09f;

        /// <summary>흔들림 세기(0~1): 틀린 쓸기 직후 1에서 0.35초에 걸쳐 0.</summary>
        public static float Shake(float secondsSince) => Mathf.Clamp01(1f - secondsSince / ShakeSeconds);

        public static void Place(int seat, int n, float shakeSideways, out Vector3 position, out Quaternion rotation)
        {
            var radial = BrickWallLayout.RadialOf(seat, n);
            var tower = BrickWallSeats.TowerPos(seat, n);
            var right = Vector3.Cross(Vector3.up, -radial);
            position = tower + radial * Back + Vector3.up * Height + right * shakeSideways;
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

namespace LOP
{
    /// <summary>깨진 벽돌 조각 상자 풀. 상자·재질은 하나를 같이 쓰고 색만 몸마다 바꾼다.</summary>
    public sealed class BrickWallShardPool
    {
        private readonly Transform parent;
        private readonly Material material;
        private readonly Stack<Transform> free = new Stack<Transform>();
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();

        public BrickWallShardPool(Transform parent, Material material)
        {
            this.parent = parent;
            this.material = material;
        }

        public int Made { get; private set; }
        public int Free => free.Count;

        public Transform Take(Vector3 at, Color color)
        {
            Transform t;
            if (free.Count > 0)
            {
                t = free.Pop();
                t.gameObject.SetActive(true);
            }
            else
            {
                t = CardRushDraw.Box("Debris", parent, Vector3.zero, Vector3.one * 0.08f, material).transform;
                Made++;
            }
            t.position = at;
            CardRushDraw.Tint(t.GetComponent<Renderer>(), block, color, 1f);
            return t;
        }

        public void Release(Transform t)
        {
            t.gameObject.SetActive(false);
            free.Push(t);
        }
    }
}
