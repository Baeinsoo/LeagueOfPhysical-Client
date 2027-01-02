using System;
using System.Collections.Generic;

namespace LOP.MapTools
{
    /// <summary>새의 몸과 움직임 수치.</summary>
    public readonly struct FlightBody
    {
        public readonly float Speed, Flap, Gravity, MaxFall, Dt, Radius, HeadRadius, HeadUp, HeadBack;
        public FlightBody(float speed, float flap, float gravity, float maxFall, float dt, float radius, float headRadius, float headUp, float headBack)
        {
            Speed = speed; Flap = flap; Gravity = gravity; MaxFall = maxFall; Dt = dt; Radius = radius; HeadRadius = headRadius; HeadUp = headUp; HeadBack = headBack;
        }
    }

    /// <summary>x마다의 높이표(일정한 간격). 탐색이 수억 번 읽으므로 배열 하나로 둔다.</summary>
    public sealed class HeightTable
    {
        private readonly float from, step;
        private readonly float[] ys;
        /// <summary>곧게 선 턱의 모서리들(x, y) — 높이 표본 사이로 빠지는 자리라 따로 잰다.</summary>
        public readonly (float x, float y)[] Corners;

        public HeightTable(Func<float, float> heightAt, float from, float to, float step = 0.05f)
        {
            this.from = from; this.step = step;
            ys = new float[(int)Math.Ceiling((to - from) / step) + 2];
            for (int i = 0; i < ys.Length; i++) { ys[i] = heightAt(from + i * step); }
            var corners = new List<(float, float)>();
            for (int i = 1; i < ys.Length; i++)
            {
                if (Math.Abs(ys[i] - ys[i - 1]) < step * 6f) { continue; }
                corners.Add((from + (i - 1) * step, ys[i - 1]));
                corners.Add((from + i * step, ys[i]));
            }
            Corners = corners.ToArray();
        }

        public float At(float x)
        {
            float u = (x - from) / step;
            int i = Math.Max(0, Math.Min(ys.Length - 2, (int)u));
            return ys[i] + (ys[i + 1] - ys[i]) * (u - i);
        }
    }

    public readonly struct FlightResult
    {
        public readonly bool Passed;
        public readonly float LastX, StartY;
        /// <summary>찾은 길의 틱마다 날갯짓을 하나. 막혔으면 null.</summary>
        public readonly bool[] Flaps;
        public FlightResult(bool passed, float lastX, float startY, bool[] flaps) { Passed = passed; LastX = lastX; StartY = startY; Flaps = flaps; }
    }

    /// <summary>
    /// "한 번도 안 부딪히고 지나가는 날갯짓 순서"를 유니티 없이 도형 계산만으로 찾는다 — 여러 스레드에서 돌릴 수 있어 빠르다.
    /// <see cref="SectionReach"/>와 같은 탐색(높이 × 날갯짓 나이 × 기울기)이고, 찾은 순서를 돌려준다는 점이 다르다.
    /// 도형은 게임이 세운 자세에서 뽑으므로 여기서 틀릴 수 있는 것은 충돌 계산뿐이다. 그래서 <b>통과라는 결론은 부르는 쪽이 진짜 이동 커널로 다시 날려 확인한다</b>.
    /// </summary>
    public static class FlightSearch
    {
        private struct Node { public float X, Y, Tilt; public int Age, Parent; public bool Flap; }

        /// <param name="shapesAt">출발부터 몇 틱째 → 그 틱에 구간 근처에 있는 도형.</param>
        /// <param name="speedAt">(틱, x, 몸 가운데 y) → 그 자리에서의 전진 속도(열차 꼬리 바람). null이면 늘 같은 속도.</param>
        /// <param name="margin">도형을 이만큼 부풀려 잰다(m) — 여유 있는 길만 통과로 친다.</param>
        /// <param name="maxNodes">틱마다 들고 갈 상태 수의 상한. 넘으면 고르게 솎는다 — "길이 있다"는 그대로 믿을 수 있고, "없다"만 못 믿게 된다.</param>
        /// <param name="startYs">출발 때 몸 가운데 높이들.</param>
        public static FlightResult Run(FlightBody b, float x0, float x1, IEnumerable<float> startYs, int minFlapTicks,
                                       Func<int, FlightShape[]> shapesAt, HeightTable floor, HeightTable ceiling,
                                       Func<int, float, float, float> speedAt, float margin, float grid, int maxNodes = int.MaxValue)
        {
            var layers = new List<Node[]>();
            var first = new List<Node>();
            const int startAge = 15;
            foreach (float y in startYs) { first.Add(new Node { X = x0, Y = y, Age = startAge, Parent = -1, Tilt = 0f }); }
            layers.Add(first.ToArray());
            float r = b.Radius + margin, head = b.HeadRadius > 0f ? b.HeadRadius + margin : 0f;
            float reach = Math.Max(r, b.HeadBack + b.HeadUp * 0.45f + head) + 0.1f;
            //  바닥·천장은 몸 폭만큼의 표본으로 잰다(원 가장자리 높이와 비교).
            const int samples = 9;
            var offsets = new float[samples];
            var heights = new float[samples];
            for (int i = 0; i < samples; i++) { offsets[i] = -1f + i * 2f / (samples - 1); heights[i] = (float)Math.Sqrt(Math.Max(0f, 1f - offsets[i] * offsets[i])); }
            var seen = new HashSet<long>();
            var near = new List<FlightShape>();
            int done = -1;
            for (int s = 0; done < 0; s++)
            {
                //  바람을 타면 앞서 가므로 상태마다 x가 다르다. 바람이 없으면 모두 같은 x다.
                Node[] cur = layers[s];
                float lo = float.MaxValue, hi = float.MinValue;
                for (int i = 0; i < cur.Length; i++) { lo = Math.Min(lo, cur[i].X); hi = Math.Max(hi, cur[i].X); }
                float nominal = x0 + (s + 1) * b.Speed * b.Dt;
                float ahead = b.Speed * b.Dt * 2f;
                FlightShape[] nearby = null;
                near.Clear();
                //  게임 순서: 이 틱 자세를 세운 뒤 움직인다 → 옮긴 자리가 이 틱 도형과도, 다음 틱 도형과도 안 닿아야 한다.
                foreach (int t in new[] { s, s + 1 })
                {
                    foreach (FlightShape q in shapesAt(t)) { if (q.MaxX > lo - reach && q.MinX < hi + ahead + reach) { near.Add(q); } }
                }
                nearby = near.ToArray();
                var lowCorners = Array.FindAll(floor.Corners, c => c.x > lo - reach && c.x < hi + ahead + reach);
                var highCorners = Array.FindAll(ceiling.Corners, c => c.x > lo - reach && c.x < hi + ahead + reach);
                var next = new List<Node>(cur.Length);
                seen.Clear();
                for (int i = 0; i < cur.Length; i++)
                {
                    float speed = speedAt == null ? b.Speed : speedAt(s, cur[i].X, cur[i].Y);
                    float x = speedAt == null ? nominal : cur[i].X + speed * b.Dt;
                    int column = (int)Math.Round((x - nominal) / Math.Max(0.1f, grid * 2f));
                    for (int a = 0; a < 2; a++)
                    {
                        bool flap = a == 1;
                        if (flap && cur[i].Age < minFlapTicks) { continue; }
                        int age = flap ? 0 : Math.Min(SectionReach.MaxAge - 1, cur[i].Age + 1);
                        float vy = age == 0 ? b.Flap : Math.Max(-b.MaxFall, b.Flap - b.Gravity * b.Dt * age);
                        float y = cur[i].Y + vy * b.Dt;
                        float tilt = LOP.FlappyTilt.Step(cur[i].Tilt, LOP.FlappyTilt.Target(vy, b.Flap, b.MaxFall), b.Dt);
                        long key = ((long)Math.Round(y / grid) * 64 + age) * 1024 + (long)Math.Round(tilt / Math.Max(1f, grid * 50f)) + 512;
                        key = key * 512 + column;
                        if (seen.Contains(key)) { continue; }
                        //  게임 커널은 가로로 먼저, 그다음 세로로 옮긴다 — 꺾이는 자리(새 x, 옛 y)도 비어 있어야 한다.
                        if (Blocked(x, y, tilt) || Blocked(x, cur[i].Y, tilt)) { continue; }
                        seen.Add(key);
                        next.Add(new Node { X = x, Y = y, Tilt = tilt, Age = age, Parent = i, Flap = flap });
                    }
                }
                if (next.Count == 0) { return new FlightResult(false, hi, 0f, null); }
                if (next.Count > maxNodes)
                {
                    var thin = new List<Node>(maxNodes);
                    for (int i = 0; i < maxNodes; i++) { thin.Add(next[(int)((long)i * next.Count / maxNodes)]); }
                    next = thin;
                }
                layers.Add(next.ToArray());
                foreach (Node node in next) { if (node.X >= x1 - 1e-4f) { done = s + 1; break; } }

                bool Blocked(float px, float py, float tilt)
                {
                    if (Hits(px, py, r)) { return true; }
                    if (head <= 0f) { return false; }
                    double rad = tilt * Math.PI / 180.0;
                    float cos = (float)Math.Cos(rad), sin = (float)Math.Sin(rad);
                    return Hits(px - b.HeadBack * cos - b.HeadUp * sin, py - b.HeadBack * sin + b.HeadUp * cos, head);
                }

                bool Hits(float px, float py, float radius)
                {
                    for (int i = 0; i < samples; i++)
                    {
                        float o = offsets[i] * radius, h = heights[i] * radius;
                        if (py - h < floor.At(px + o) || py + h > ceiling.At(px + o)) { return true; }
                    }
                    foreach (var (x, y) in lowCorners) { if (Math.Abs(x - px) < radius && py - Math.Sqrt(radius * radius - (x - px) * (x - px)) < y) { return true; } }
                    foreach (var (x, y) in highCorners) { if (Math.Abs(x - px) < radius && py + Math.Sqrt(radius * radius - (x - px) * (x - px)) > y) { return true; } }
                    for (int i = 0; i < nearby.Length; i++) { if (nearby[i].Touches(px, py, radius)) { return true; } }
                    return false;
                }
            }
            //  끝에 닿은 상태 가운데 높이의 한가운데 것 — 가장자리를 스치는 길보다 다시 날려 보기에 낫다.
            var last = layers[done];
            var arrived = new List<int>();
            for (int i = 0; i < last.Length; i++) { if (last[i].X >= x1 - 1e-4f) { arrived.Add(i); } }
            int[] order = arrived.ToArray();
            Array.Sort(order, (p, q) => last[p].Y.CompareTo(last[q].Y));
            int n = order[order.Length / 2];
            var flaps = new bool[done];
            for (int s = done; s > 0; s--) { Node node = layers[s][n]; flaps[s - 1] = node.Flap; n = node.Parent; }
            return new FlightResult(true, x1, layers[0][n].Y, flaps);
        }
    }
}
