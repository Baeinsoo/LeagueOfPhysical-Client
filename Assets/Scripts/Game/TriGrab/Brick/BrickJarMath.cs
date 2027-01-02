using System.Collections.Generic;
using LOP.TriGrab.Brick;
using UnityEngine;

namespace LOP
{
    /// <summary>한 번 휘두른 뒤 무엇이 언제 보이나(초). 시안 14 그대로.</summary>
    public static class BrickJarTiming
    {
        /// <summary>망치가 닿는 때.</summary>
        public const float Hit = 0.055f;
        /// <summary>틀림: 망치가 튕겨 오르는 때 / 내 머리를 치는 때 / 머리를 놓고 다시 쥐는 때.</summary>
        public const float Fly = 0.155f, Bonk = 0.36f, Grab = 0.74f;
        /// <summary>곧 또 틀렸을 때 머리를 두 번째로 치는 때.</summary>
        public const float SecondBonk = 0.66f;
        /// <summary>여러 층 깨기: 닿은 뒤 0.07초부터 0.035초마다 한 층, 0.255초에 쾅. 남의 것은 한 번에.</summary>
        public const float FirstPop = Hit + 0.07f, PopGap = 0.035f, Boom = 0.255f, OthersBoom = 0.15f;
        /// <summary>콤보를 이은 채 터뜨릴 때마다 연출이 커지는 마지막 단계.</summary>
        public const int TopTier = 3;
        /// <summary>큰 장독이 터질 때 뜨는 무지개의 가장 큰 단계.</summary>
        public const int TopRainbow = 4;
        /// <summary>무지개 단계(1~<see cref="TopRainbow"/>). 콤보를 이은 채 터뜨린 횟수만큼 오른다.</summary>
        public static int RainbowAt(int combo) => Mathf.Min(BrickConfig.FuseStage(combo) + 1, TopRainbow);
        /// <summary>한 번 이을 때마다 망치에 쇠테가 두 줄씩, 여기까지.</summary>
        public const int TopWeight = 2;
        /// <summary>둘째부터는 쾅 직전에 이만큼 숨을 멈춘다 — 조용했다 터져서 더 크게 느껴진다.</summary>
        public const float HoldPerTier = 0.04f;
        public static float BoomAt(int tier) => Boom + HoldPerTier * Mathf.Clamp(tier - 1, 0, TopTier - 1);
        /// <summary>큰 장독의 마지막 한 대가 닿고 터지기까지. 잠깐 조용했다가 터진다.</summary>
        public const float BigHush = 0.11f;
        /// <summary>콤보가 식기 직전이라고 치는 때(초). 이때부터 글자판이 달아오르고 똑딱거린다.</summary>
        public const float RushSeconds = 0.6f, ClockSeconds = 0.45f, ClockStep = 0.15f;
        /// <summary>보통 기절 길이(초). 긴 기절은 그만큼 더 바닥에 앉아 있는다.</summary>
        public const float Stun = BrickConfig.StunTicks * BrickConfig.TickSeconds;
        public const float LongStun = BrickConfig.LongStunTicks * BrickConfig.TickSeconds;
        /// <summary>망치가 다 찬 뒤 별·장독이 달아오르기 시작하는 때와 간격.</summary>
        public const float FullDelay = 0.15f, FullStep = 0.05f;
        /// <summary>큰 장독 앞에서 가만히 있을 때 "마구 누르세요!"가 뜨는 때.</summary>
        public const float BigHintIdle = 2.4f;
        /// <summary>쉬운 층에서 머뭇거린다고 치는 때, 그 도움을 주는 마지막 층.</summary>
        public const float HesitateSeconds = 1.5f;
        public const int HelpFloors = 5;
    }

    /// <summary>선수 상태를 그림이 읽기 좋은 말로 바꾼다.</summary>
    public static class BrickJarRead
    {
        /// <summary>식지 않은 충전(켜진 별 수). 식었으면 0.</summary>
        public static int Charge(BrickPlayer p, double tick) => Cooled(p, tick) ? 0 : p.Charge;

        /// <summary>지금 다 모아야 하는 별 수. 콤보를 이은 채 터뜨릴수록 는다.</summary>
        public static int Stars(BrickPlayer p, double tick) => BrickConfig.StarsAt(Combo(p, tick));

        /// <summary>별을 다 모았나.</summary>
        public static bool IsFull(BrickPlayer p, double tick) => Charge(p, tick) >= Stars(p, tick);

        /// <summary>망치가 얼마나 묵직한가(0~2) = 콤보를 이은 채 터뜨린 횟수.</summary>
        public static int HammerWeight(BrickPlayer p, double tick) =>
            Mathf.Min(BrickJarTiming.TopWeight, BrickConfig.FuseStage(Combo(p, tick)));

        /// <summary>식지 않은 콤보. 식었으면 0.</summary>
        public static int Combo(BrickPlayer p, double tick) => Cooled(p, tick) ? 0 : p.Combo;

        private static bool Cooled(BrickPlayer p, double tick) =>
            !double.IsNaN(tick) && BrickMatch.IsCooled(p, (long)System.Math.Floor(tick));

        /// <summary>식기까지 남은 비율(1 방금, 0 식음). 안 식는 때(큰 장독 앞·맨 처음)는 1.</summary>
        public static float FuseLeft(BrickPlayer p, double tick)
        {
            if (p.FuseUntilTick < 0 || double.IsNaN(tick)) return 1f;
            return Mathf.Clamp01((float)((p.FuseUntilTick - tick) / System.Math.Max(1L, p.FuseUntilTick - p.LastTick)));
        }

        /// <summary>식기까지 남은 초. 안 식는 때(콤보 없음·큰 장독 앞)와 이미 식은 뒤는 무한대.</summary>
        public static float FuseSeconds(BrickPlayer p, double tick)
        {
            if (p.Combo <= 0 || p.Done || p.FuseUntilTick < 0 || double.IsNaN(tick) || Cooled(p, tick)) return float.PositiveInfinity;
            return Mathf.Max(0f, (float)(p.FuseUntilTick - tick) * BrickConfig.TickSeconds);
        }

        /// <summary>촉박한 정도(0 넉넉함, 1 곧 식음).</summary>
        public static float Rush(float secondsLeft) => Mathf.Clamp01(1f - secondsLeft / BrickJarTiming.RushSeconds);

        /// <summary>남은 시간으로 몇 번째 똑딱인가(0 아직, 1~3).</summary>
        public static int Clock(float secondsLeft) => secondsLeft >= BrickJarTiming.ClockSeconds ? 0
            : Mathf.Min(3, 1 + Mathf.FloorToInt((BrickJarTiming.ClockSeconds - secondsLeft) / BrickJarTiming.ClockStep));

        /// <summary>곧 또 틀려 길게 기절한 것인가.</summary>
        public static bool IsLongStun(BrickPlayer p) => p.StunUntilTick - p.LastTick > BrickConfig.StunTicks;

        /// <summary>
        /// 지금 보여 줄 문제. 기절한 동안은 방금 틀린 문제(정답 보기), 풀리면 새 문제. 꼭대기를 넘었으면 null.
        /// </summary>
        public static BrickCell Shown(BrickSequence sequence, BrickPlayer p, bool stunned) =>
            stunned ? sequence?.Missed(p) : sequence?.At(p);
    }

    /// <summary>
    /// 선수마다 마지막으로 본 상태를 기억해 "새로 쳤나, 무엇이 깨졌나"를 알려 준다. 처음 본 선수는 알리지 않는다(들어와 보니 이미 친 것).
    /// 친 틱이 지금까지 본 가장 큰 값을 넘을 때만 센다 — 서버 상태로 되감았다 다시 얹어도 같은 타격을 두 번 알리지 않는다.
    /// </summary>
    public sealed class BrickSwingTracker
    {
        public struct Swing
        {
            public int Dir;
            public bool Ok;
            /// <summary>치기 전 층과 이번에 사라진 층 수. 남의 선수는 상태 하나에 타격이 여럿 실려 올 수 있다.</summary>
            public int From, Broken;
            /// <summary>다 찬 망치로 여러 층을 깼다.</summary>
            public bool Mega;
            /// <summary>콤보를 이은 채 몇 번째로 터뜨렸나(1~<see cref="BrickJarTiming.TopTier"/>). 터뜨린 게 아니면 0.</summary>
            public int Tier;
            /// <summary>큰 장독을 두드렸다 / 깼다.</summary>
            public bool BigHit, BigBroke;
            public bool LongStun;
            public int LostCombo;
        }

        private struct Seen
        {
            public long Tick;
            public int Idx, Megas, BigHp, Combo;
        }

        private readonly Dictionary<string, Seen> seen = new Dictionary<string, Seen>();

        public bool Detect(BrickPlayer p, out Swing swing)
        {
            swing = default;
            bool known = seen.TryGetValue(p.EntityId, out var was);
            seen[p.EntityId] = new Seen
            {
                Tick = known ? System.Math.Max(was.Tick, p.LastTick) : p.LastTick,
                Idx = p.Idx, Megas = p.Megas, BigHp = p.BigHp, Combo = p.Combo,
            };
            if (!known || p.LastTick < 0 || p.LastTick <= was.Tick) return false;
            swing.Dir = p.LastDir == 0 ? 0 : 1;
            swing.Ok = p.LastOk;
            swing.From = was.Idx;
            swing.LostCombo = p.LastOk ? 0 : was.Combo;
            swing.LongStun = !p.LastOk && BrickJarRead.IsLongStun(p);
            if (!p.LastOk) return true;
            swing.Broken = Mathf.Max(0, p.Idx - was.Idx);
            swing.Mega = swing.Broken > 0 && p.Megas > was.Megas;
            swing.Tier = swing.Mega ? Mathf.Clamp(BrickConfig.FuseStage(p.Combo), 1, BrickJarTiming.TopTier) : 0;
            for (int i = was.Idx; i < p.Idx; i++) swing.BigBroke |= BrickConfig.IsBigFloor(i);
            swing.BigHit = swing.Broken == 0 && BrickConfig.IsBigFloor(p.Idx);
            return true;
        }

        public void Forget(string entityId) => seen.Remove(entityId);
    }

    /// <summary>탑 둘레의 자리 식(월드). 그림·이름표·카메라가 함께 쓴다.</summary>
    public static class BrickJarLayout
    {
        /// <summary>탑 뿌리의 방향: 선수가 -z, 화면 오른쪽이 +x.</summary>
        public static Quaternion StageRotation(int seat, int n) =>
            BrickWallLayout.FrameRotation(seat, n) * Quaternion.Euler(0f, 180f, 0f);

        /// <summary>남은 층으로 쌓이는 탑의 꼭대기 높이(받침 포함). 큰 장독은 제 키만큼.</summary>
        public static float TopHeight(int idx, int height)
        {
            float y = BrickJarShape.Pedestal;
            for (int i = idx; i < height && i < idx + BrickJarShape.VisibleJars; i++) y += FloorHeight(i);
            return y;
        }

        public static float FloorHeight(int floor) =>
            BrickConfig.IsBigFloor(floor) ? BrickJarShape.BigHeight + 0.02f : BrickJarShape.JarHeight;
    }

    /// <summary>망치 머리가 지나는 길(탑 뿌리 좌표)과 몸이 서는 자리.</summary>
    public static class BrickJarPath
    {
        /// <summary>몸이 서는 자리(z)와 정수리 높이.</summary>
        public const float StandZ = -1.62f, Tall = 1.58f;
        /// <summary>망치 머리의 반 길이.</summary>
        public const float HammerHalf = 0.62f;
        private const float HeadPress = 0.42f * Tall * 0.8f;

        /// <summary>쉬는 자리 — 치던 쪽 바닥에 짚는다.</summary>
        public static Vector3 Rest(int side) => new Vector3(side * 1.02f, 0.56f, StandZ - 0.02f);

        public static Vector3 HitPoint(int side, bool big, float scale)
        {
            float edge = big ? BrickJarShape.BigRadius - 0.12f : BrickJarShape.SmallX + BrickJarShape.SmallRadius - 0.05f;
            float y = BrickJarShape.Pedestal + (big ? 0.8f : BrickJarShape.JarHeight * 0.5f);
            return new Vector3(side * (edge + HammerHalf * scale), y, -0.2f);
        }

        /// <summary>번쩍임이 터지는 자리(장독 바깥 면).</summary>
        public static Vector3 FlashPoint(int side, bool big) => big
            ? new Vector3(side * (BrickJarShape.BigRadius - 0.05f), BrickJarShape.Pedestal + 0.85f, -0.6f)
            : new Vector3(side * (BrickJarShape.SmallX + BrickJarShape.SmallRadius - 0.05f), BrickJarShape.Pedestal + BrickJarShape.JarHeight * 0.5f, -0.45f);

        /// <summary>휘두르는 동안 바깥으로 살짝 휜 길.</summary>
        public static Vector3 SwingPath(Vector3 from, Vector3 to, int side, float k) =>
            Vector3.Lerp(from, to, k) + new Vector3(side * 0.42f, -0.12f, 0f) * Mathf.Sin(k * Mathf.PI);

        /// <summary>
        /// 틀렸을 때: 무쇠에 막혀 부르르 → 바깥 위로 튕김 → 내 정수리 → 옆에 툭. 길게 기절하면 정수리를 한 번 더 친다.
        /// </summary>
        public static Vector3 Miss(float e, int side, Vector3 hit, float scale, bool twice, out float roll)
        {
            const float Hit = BrickJarTiming.Hit, Fly = BrickJarTiming.Fly, Bonk = BrickJarTiming.Bonk;
            var apex = new Vector3(side, Tall + 1.08f, StandZ + 0.15f);
            var head = new Vector3(0f, Tall + 0.28f * scale - 0.10f, StandZ);
            var pressed = head + Vector3.down * HeadPress;
            roll = 0f;
            if (e < Fly)
            {
                float fade = 1f - (e - Hit) / (Fly - Hit);
                roll = Mathf.Sin(e * 210f) * 7f * fade;
                return hit + Vector3.right * (side * (0.03f + 0.05f * Mathf.Abs(Mathf.Sin(e * 150f))) * fade);
            }
            if (e < Bonk)
            {
                float k = (e - Fly) / (Bonk - Fly);
                k = k < 0.5f ? 0.5f * (1f - Mathf.Pow(1f - k * 2f, 1.6f)) : 0.5f + 0.5f * Mathf.Pow(k * 2f - 1f, 1.9f);
                roll = -side * 50f * Mathf.Sin(k * Mathf.PI);
                float u = 1f - k;
                return u * u * hit + 2f * u * k * (2f * apex - (hit + head) * 0.5f) + k * k * head;
            }
            if (twice && e >= Bonk + 0.05f)
            {
                if (e < BrickJarTiming.SecondBonk)
                {
                    float k = (e - Bonk - 0.05f) / (BrickJarTiming.SecondBonk - Bonk - 0.05f);
                    roll = -side * 22f * Mathf.Sin(k * Mathf.PI);
                    return Vector3.Lerp(pressed, head, k) + Vector3.up * (4f * k * (1f - k) * 0.95f);
                }
                e -= BrickJarTiming.SecondBonk - Bonk;
            }
            float since = e - Bonk;
            if (since < 0.05f) return Vector3.Lerp(head, pressed, since / 0.05f);
            float fall = Mathf.Clamp01((since - 0.05f) / 0.25f);
            roll = side * (-200f * fall * (1f - fall) + 14f * fall);
            var floor = new Vector3(side * 1.02f, 0.32f, StandZ - 0.02f);
            return Vector3.Lerp(pressed, floor, fall) + Vector3.up * (4f * fall * (1f - fall) * 0.75f);
        }

        /// <summary>큰 장독 시범: 0.07초에 닿고 0.12초에 떨어지는 "톡" 하나(0~1).</summary>
        public static float Tap(float since)
        {
            if (since < -0.07f || since > 0.12f) return 0f;
            if (since < 0f) return (since + 0.07f) / 0.07f * ((since + 0.07f) / 0.07f);
            return 1f - Mathf.SmoothStep(0f, 1f, since / 0.12f);
        }
    }
}
