using System;
using System.Collections.Generic;

namespace LOP.MapTools
{
    /// <summary>한 구간 검사 결과. <see cref="Passed"/>가 false면 <see cref="BlockedX"/>가 마지막으로 살아남은 x다.</summary>
    public readonly struct SectionReachResult
    {
        public readonly bool Passed;
        public readonly float BlockedX;
        public readonly int MaxStates;
        /// <summary>이 결과를 낸 높이 칸 크기(m).</summary>
        public readonly float Grid;

        public SectionReachResult(bool passed, float blockedX, int maxStates, float grid = 0f)
        {
            Passed = passed; BlockedX = blockedX; MaxStates = maxStates; Grid = grid;
        }
    }

    /// <summary>
    /// "이 구간을 한 번도 안 부딪히고 지나가는 날갯짓 순서가 있나"를 앞으로 퍼뜨려 찾는다(10-12 광산 맵 검사).
    ///
    /// <para>상태 = (발밑 높이, 마지막 날갯짓 뒤 틱 수 k). 날갯짓은 k ≥ <c>minFlapTicks</c>일 때만 —
    /// 사람이 칠 수 있는 빠르기의 상한이다(12틱 = 초당 4번, 15틱 = 초당 3.3번). 세로 속도는 k만으로 정해진다
    /// (날갯짓이 속도를 덮어쓰고 그 뒤는 중력·종단속도뿐 — <see cref="LOP.FlappyVerticalKernel"/>, 기류 없는 맵).</para>
    ///
    /// <para>한 틱 이동과 "닿았나"는 부르는 쪽이 <paramref name="step"/>으로 준다 — 에디터는 게임의 진짜 이동 커널
    /// (<see cref="LOP.KinematicMover"/>)을 맵 콜라이더에 대고 부른다. 그래서 이 검사는 판정 모양을 따로 적지 않는다
    /// (프로토타입은 바닥·천장을 몸 가운데 한 점에서만 봐서, 누운 몸의 앞코가 가파른 천장에 먼저 닿는 걸 놓쳤다).</para>
    ///
    /// <para>움직이는 장애물(10-13)은 틱 차원으로 — 상태에 틱을 따로 들지 않고, 모든 상태가 같은 틱을 지나므로 반복 한 번 = 한 틱이다.</para>
    /// </summary>
    public static class SectionReach
    {
        /// <summary>통로 [lo, hi] 안에서 5 cm마다 해 볼 출발 발밑 높이. 발밑부터 판정 꼭대기(<paramref name="topHeight"/>,
        /// 머리가 있으면 머리 원 꼭대기)까지 통로 안에 들어야 한다 — 머리가 천장에 묻힌 채 출발하면 쓸기가 첫 겹침을 못 봐
        /// 막힌 통로를 "통과"로 잰다.</summary>
        public static IEnumerable<float> StartFeetHeights(float lo, float hi, float topHeight)
        {
            for (float feet = lo + 0.01f; feet + topHeight < hi - 0.01f; feet += 0.05f)
            {
                yield return feet;
            }
        }

        /// <param name="startHeights">구간 시작 x에서 해 볼 발밑 높이들.</param>
        /// <param name="step">(x, 발밑 y, 세로 속도, 새 기울기) → (안 닿았나, 한 틱 뒤 발밑 y). 기울기는 그 상태의 직전 기울기에서
        /// 시뮬과 같은 식(<see cref="LOP.FlappyTilt"/>)으로 한 걸음 간 값 — 머리 판정 원이 그만큼 돈다(spec 2026-12-10 §1.1).</param>
        /// <param name="keep">(한 틱 뒤 x, 발밑 y) → 이 상태를 계속 볼까(예: 고수 굴 안에서는 굴 칸만). null이면 다 본다.</param>
        /// <param name="startFlapAge">시작 상태의 k — 15면 날갯짓 뒤 꼭대기 근처(세로 속도 ≈ 0)로 시작한다.</param>
        /// <param name="beginTick">틱마다 상태를 굴리기 전에 한 번 — 부르는 쪽이 움직이는 장애물을 그 틱 자세로 세운다(모든 상태가 같은 틱).</param>
        /// <param name="startTick">구간 시작 x에 있을 때의 틱 — 출발 박자. 움직이는 장애물이 없으면 상관없다.</param>
        public static SectionReachResult Run(float x0, float x1, IEnumerable<float> startHeights,
                                             float forwardSpeed, float flapImpulse, float gravity, float maxFallSpeed, float dt,
                                             int minFlapTicks, Func<float, float, float, float, (bool clean, float y)> step,
                                             Func<float, float, bool> keep = null, int startFlapAge = 15,
                                             float heightGrid = 0.02f, Action<long> beginTick = null, long startTick = 0)
        {
            //  기울기는 상태마다 들고 다닌다 — 날갯짓 직전 기울기가 박자(k)마다 달라 k만으로는 못 정한다(12-13 리뷰 I-1:
            //  다이브 뒤 날갯짓이 빠른 박자 날갯짓보다 20° 넘게 숙여 있다). 출발 기울기만 표에서 꺼낸다.
            float[] tiltByAge = TiltByFlapAge(flapImpulse, gravity, maxFallSpeed, dt, minFlapTicks);
            float tiltGrid = heightGrid * TiltCellPerHeightCell;
            var cur = new Dictionary<long, (float y, int k, float tilt)>();
            int k0 = Math.Min(MaxAge - 1, startFlapAge);
            foreach (float y in startHeights)
            {
                cur[Key(y, k0, tiltByAge[k0], heightGrid, tiltGrid)] = (y, k0, tiltByAge[k0]);
            }
            float x = x0, lastAlive = x0;
            int maxStates = cur.Count;
            float dx = forwardSpeed * dt;
            long tick = startTick;
            //  x는 더해 쌓지 않고 틱 수에서 다시 낸다 — 0.09를 열 번 더하면 0.9에 살짝 못 미쳐 한 틱을 더 돈다.
            //  틱 수가 곧 장애물 박자라, 한 틱 어긋나면 출발 박자 결과가 바뀐다.
            int steps = 0;
            while (x < x1 - 1e-5f && cur.Count > 0)
            {
                beginTick?.Invoke(tick);
                var next = new Dictionary<long, (float y, int k, float tilt)>();
                foreach ((float y, int k, float tilt) in cur.Values)
                {
                    for (int a = 0; a < 2; a++)
                    {
                        bool flap = a == 1;
                        if (flap && k < minFlapTicks) { continue; }
                        int k2 = flap ? 0 : Math.Min(MaxAge - 1, k + 1);
                        float vy = VerticalSpeed(k2, flapImpulse, gravity, maxFallSpeed, dt);
                        float tilt2 = LOP.FlappyTilt.Step(tilt, LOP.FlappyTilt.Target(vy, flapImpulse, maxFallSpeed), dt);
                        (bool clean, float ny) = step(x, y, vy, tilt2);
                        if (clean == false) { continue; }
                        if (keep != null && keep(x + dx, ny) == false) { continue; }
                        long key = Key(ny, k2, tilt2, heightGrid, tiltGrid);
                        if (next.ContainsKey(key) == false) { next[key] = (ny, k2, tilt2); }
                    }
                }
                cur = next;
                steps++;
                x = x0 + steps * dx;
                tick++;
                if (cur.Count > 0) { lastAlive = x; }
                maxStates = Math.Max(maxStates, cur.Count);
            }
            return new SectionReachResult(cur.Count > 0, lastAlive, maxStates, heightGrid);
        }

        /// <summary><see cref="RunRefining"/>이 차례로 써 보는 높이 칸(m) — 거친 것부터.</summary>
        public static readonly float[] RefineGrids = { 0.02f, 0.005f, 0.002f };

        /// <summary>
        /// 거친 칸으로 재고, 막히면 더 촘촘한 칸으로 다시 잰다. 가장 촘촘한 칸까지 막혀야 막힘이다.
        /// 칸마다 먼저 온 상태 하나만 남기므로, mm 차이로 갈리는 통로에서는 지나갈 상태를 버리고 "막힘"으로 잘못 잰다
        /// (12-13 고수 굴 출구). 통과하는 구간은 첫 칸에서 끝나 느려지지 않는다. 결과의 <see cref="SectionReachResult.Grid"/>가 쓴 칸이다.
        /// </summary>
        public static SectionReachResult RunRefining(float x0, float x1, IReadOnlyList<float> startHeights,
                                                     float forwardSpeed, float flapImpulse, float gravity, float maxFallSpeed, float dt,
                                                     int minFlapTicks, Func<float, float, float, float, (bool clean, float y)> step,
                                                     Func<float, float, bool> keep = null, int startFlapAge = 15,
                                                     Action<long> beginTick = null, long startTick = 0)
        {
            SectionReachResult r = default;
            foreach (float grid in RefineGrids)
            {
                r = Run(x0, x1, startHeights, forwardSpeed, flapImpulse, gravity, maxFallSpeed, dt, minFlapTicks, step,
                        keep, startFlapAge, grid, beginTick, startTick);
                if (r.Passed) { break; }
            }
            return r;
        }

        /// <summary>(x, 발밑 y, 세로 속도)만 보는 한 틱 — 기울기를 안 쓰는(머리 없는) 검사용.</summary>
        public static SectionReachResult Run(float x0, float x1, IEnumerable<float> startHeights,
                                             float forwardSpeed, float flapImpulse, float gravity, float maxFallSpeed, float dt,
                                             int minFlapTicks, Func<float, float, float, (bool clean, float y)> step,
                                             Func<float, float, bool> keep = null, int startFlapAge = 15,
                                             float heightGrid = 0.02f, Action<long> beginTick = null, long startTick = 0)
            => Run(x0, x1, startHeights, forwardSpeed, flapImpulse, gravity, maxFallSpeed, dt, minFlapTicks,
                   (x, y, vy, tilt) => step(x, y, vy), keep, startFlapAge, heightGrid, beginTick, startTick);

        /// <summary>종단속도에 닿고도 남는 틱 수 — 이 위는 같은 세로 속도라 하나로 묶는다.</summary>
        public const int MaxAge = 40;

        private static float VerticalSpeed(int k, float flapImpulse, float gravity, float maxFallSpeed, float dt)
            => k == 0 ? flapImpulse : Math.Max(-maxFallSpeed, flapImpulse - gravity * dt * k);

        /// <summary>
        /// 날갯짓 뒤 틱 수 k마다의 새 기울기 — 시뮬과 같은 식(<see cref="LOP.FlappyTilt"/>)으로 세로 속도를 따라간다.
        /// 날갯짓 앞 기울기는 가장 빠른 박자(<paramref name="minFlapTicks"/>)로 한 바퀴 돈 값으로 둔다 — 출발 상태의 기울기로만 쓴다.
        /// 탐색 중에는 박자마다 날갯짓 앞 기울기가 달라(다이브 뒤면 20° 넘게 숙임) 상태가 기울기를 직접 들고 다닌다.
        /// </summary>
        public static float[] TiltByFlapAge(float flapImpulse, float gravity, float maxFallSpeed, float dt, int minFlapTicks)
        {
            int last = Math.Min(MaxAge - 1, minFlapTicks);
            float tilt = LOP.FlappyTilt.Target(VerticalSpeed(last, flapImpulse, gravity, maxFallSpeed, dt), flapImpulse, maxFallSpeed);
            for (int k = 0; k <= last; k++)
            {
                tilt = LOP.FlappyTilt.Step(tilt, LOP.FlappyTilt.Target(VerticalSpeed(k, flapImpulse, gravity, maxFallSpeed, dt), flapImpulse, maxFallSpeed), dt);
            }
            var table = new float[MaxAge];
            for (int k = 0; k < MaxAge; k++)
            {
                tilt = LOP.FlappyTilt.Step(tilt, LOP.FlappyTilt.Target(VerticalSpeed(k, flapImpulse, gravity, maxFallSpeed, dt), flapImpulse, maxFallSpeed), dt);
                table[k] = tilt;
            }
            return table;
        }

        /// <summary>높이 칸 1 m당 기울기 칸(°) — 2 cm 칸이면 1°. 머리 중심이 몸 중심에서 약 0.7 m라 1°는 머리 1.2 cm쯤이다.</summary>
        private const float TiltCellPerHeightCell = 50f;

        private static long Key(float y, int k, float tilt, float grid, float tiltGrid)
            => ((long)Math.Round(y / grid) * 64 + k) * 1024 + (long)Math.Round(tilt / tiltGrid) + 512;
    }
}
