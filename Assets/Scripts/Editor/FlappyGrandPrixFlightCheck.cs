using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using LOP.MapTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using GP = LOP.MapTools.GrandPrixCourse;

namespace LOP.EditorTools
{
    /// <summary>
    /// 광산 그랑프리 통과 검사. 구간마다 <b>언제 도착하든</b>(출발 박자를 한 바퀴 전부 훑어) 안 부딪히고 지나가는 날갯짓 순서가 있는지 본다.
    /// <list type="number">
    /// <item>게임이 틱마다 하는 것과 똑같이 장애물을 세워(<see cref="FlappySceneMovers"/>) 콜라이더를 평면 도형으로 옮긴다.</item>
    /// <item>여러 스레드가 <see cref="FlightSearch"/>로 길을 찾는다.</item>
    /// <item>찾은 순서를 <b>게임의 진짜 이동 커널</b>로 다시 날린다. 하나라도 닿으면 통과로 치지 않는다.</item>
    /// </list>
    /// <see cref="FlappyMineSectionCheck"/>는 탐색까지 진짜 커널로 하는 대신 구간·박자 하나에 수십 초가 걸려, 박자가 많은 이 코스에는 쓸 수 없다.
    /// </summary>
    public static class FlappyGrandPrixFlightCheck
    {
        private const string LogPath = "Logs/grand-prix-flight-check.txt", PartLogPath = "Logs/grand-prix-flight-check-part.txt", WholeLogPath = "Logs/grand-prix-whole-check.txt";
        private const float Dt = 0.02f, LeadIn = 2.5f;
        private static readonly float[] Grids = { 0.15f, 0.05f, 0.015f };

        [MenuItem("LOP/Debug/Flappy 광산 그랑프리 통과 검사")]
        public static void RunFromMenu() => Debug.Log(Run(out _));

        /// <param name="failures">길이 없거나 진짜 커널에서 부딪힌 (구간, 출발 박자) 수. 검사를 못 했으면 -1.</param>
        /// <param name="minFlapTicks">날갯짓 사이 최소 틱 — 15면 초당 3.3번.</param>
        /// <param name="margin">도형을 부풀리는 여유(m).</param>
        public static string Run(out int failures, string only = null, int phaseStep = 5, int minFlapTicks = 15, float margin = 0.04f)
        {
            failures = -1;
            if (FlappyClassicCourseBuilder.TryReadConfig(out LOP.MasterData.FlappyConfig cfg) == false) { return "[그랑프리 통과 검사] FlappyConfig를 못 읽었다."; }
            if (cfg.BodyLength > cfg.BodyRadius * 2f) { return "[그랑프리 통과 검사] 누운 캡슐 몸은 이 검사가 모른다 — FlightSearch를 먼저 늘려라."; }
            string[] unknown = only == null ? new string[0] : only.Split(',').Where(n => GP.Sections.Any(q => q.Name == n) == false).ToArray();
            if (unknown.Length > 0) { return $"[그랑프리 통과 검사] 그런 구간이 없다: {string.Join(", ", unknown)} — 있는 것: {string.Join(", ", GP.Sections.Select(q => q.Name))}"; }
            string log = only == null ? LogPath : PartLogPath;
            Physics.SyncTransforms();
            FlappySceneMovers movers = FlappySceneMovers.Collect();
            if (movers.Paths == 0) { return "[그랑프리 통과 검사] 열린 씬에 광산 그랑프리가 없다 — 맵 씬을 열고 구워라."; }

            var body = new FlightBody(cfg.ForwardSpeed, cfg.FlapImpulse, cfg.Gravity, cfg.MaxFallSpeed, Dt, cfg.BodyRadius, cfg.HeadRadius, cfg.HeadUp, cfg.HeadBack);
            LOP.FlappyHead head = cfg.HeadRadius > 0f ? new LOP.FlappyHead(cfg.HeadRadius, cfg.HeadUp, cfg.HeadBack) : LOP.FlappyHead.None;
            System.Func<float, float> floor = Line(FlappyGrandPrixCourseBuilder.FloorLine()), ceiling = Line(FlappyGrandPrixCourseBuilder.CeilingLine());
            Collider[] solids = Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Where(c => c is MeshCollider == false && c.gameObject.scene.IsValid()).ToArray();
            var moving = new HashSet<Collider>(movers.Colliders);
            var sb = new StringBuilder();
            sb.AppendLine($"[그랑프리 통과 검사] 초당 {1f / (minFlapTicks * Dt):F1}번 · 여유 {margin * 100f:F0} cm · 출발 박자 {phaseStep * Dt:F1}초 간격 · 박자 {movers.Cycles}·길 {movers.Paths}·낙석 {movers.Rockfalls}");
            failures = 0;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int mask = LayerMask.GetMask("Default", FlappyHologram.LayerName);
            try
            {
                for (int i = 0; i < GP.Sections.Length; i++)
                {
                    if (only != null && ("," + only + ",").Contains("," + GP.Sections[i].Name + ",") == false) { continue; }
                    float x0 = GP.Sections[i].X - LeadIn, x1 = i + 1 < GP.Sections.Length ? GP.Sections[i + 1].X : GP.Length;
                    int cycle = Mathf.Max(1, movers.CycleTicksNear(x0, x1, Dt));
                    if (cycle * Dt > 30f) { failures++; sb.AppendLine($"{GP.Sections[i].Name}: 한 바퀴 {cycle * Dt:F1}초 — 30초를 넘어 훑을 수 없다 ✘"); continue; }

                    FlightShape[] still = solids.Where(c => moving.Contains(c) == false && Near(c, x0, x1)).Select(Shape).ToArray();
                    var shapes = new FlightShape[cycle][];
                    var winds = new List<(float rear, float speed)>[cycle];
                    LOP.FlappyPathMover[] tails = Object.FindObjectsByType<LOP.FlappyPathMover>(FindObjectsSortMode.None).Where(m => m.TailWind).ToArray();
                    for (int t = 0; t < cycle; t++)
                    {
                        movers.PoseForTick(t, Dt);
                        shapes[t] = still.Concat(movers.Colliders.Where(c => Near(c, x0, x1)).Select(Shape)).ToArray();
                        winds[t] = tails.Select(m => (rear: m.transform.position.x - m.RearOffset, m)).Where(w => w.rear >= w.m.WindFromX && w.rear <= w.m.WindToX).Select(w => (w.rear, w.m.Speed)).ToList();
                    }
                    float windFrom = tails.Length > 0 ? tails[0].WindFromX : 0f;
                    //  스레드에서 유니티 오브젝트를 안 만지게 길 높이를 5 cm 표로 옮겨 둔다.
                    const float railStep = 0.05f;
                    float railFrom = x0 - 1f;
                    float[] heights = Enumerable.Range(0, Mathf.CeilToInt((x1 - x0 + 4f) / railStep)).Select(k => tails.Length > 0 ? tails[0].Path.HeightAt(railFrom + (k + 0.5f) * railStep) : 0f).ToArray();
                    float SpeedAt(int t, float x, float y)
                        => WindSpeed(winds[t % cycle], x, y, heights[Mathf.Clamp((int)((x - railFrom) / railStep), 0, heights.Length - 1)], windFrom, cfg.ForwardSpeed);
                    bool windy = winds.Any(w => w.Count > 0) && x1 > windFrom && x0 < (tails.Length > 0 ? tails[0].WindToX : 0f);

                    var floorTable = new HeightTable(floor, x0 - 2f, x1 + 2f);
                    var ceilingTable = new HeightTable(ceiling, x0 - 2f, x1 + 2f);
                    int[] starts = Enumerable.Range(0, Mathf.CeilToInt(cycle / (float)phaseStep)).Select(k => k * phaseStep).ToArray();
                    var startYs = new List<float>();
                    for (float y = floor(x0) + cfg.BodyRadius + 0.05f; y + cfg.HeadUp + cfg.HeadRadius < ceiling(x0) - 0.05f; y += 0.1f) { startYs.Add(y); }
                    var results = new FlightResult[starts.Length];
                    int[] used = new int[starts.Length];
                    //  에디터·다른 작업 몫으로 스레드를 조금 남긴다.
                    Parallel.For(0, starts.Length, new ParallelOptions { MaxDegreeOfParallelism = Mathf.Max(1, System.Environment.ProcessorCount / 2) }, k =>
                    {
                        for (int g = 0; g < Grids.Length; g++)
                        {
                            results[k] = FlightSearch.Run(body, x0, x1, startYs, minFlapTicks, s => shapes[(starts[k] + s) % cycle], floorTable, ceilingTable,
                                windy ? (s, x, y) => SpeedAt(starts[k] + s, x, y) : (System.Func<int, float, float, float>)null, margin, Grids[g]);
                            used[k] = g;
                            if (results[k].Passed) { return; }
                        }
                    });

                    string why = null;
                    int blocked = 0, struck = 0;
                    float earliest = float.MaxValue, struckAt = float.MaxValue;
                    var blockedStarts = new List<string>();
                    for (int k = 0; k < starts.Length; k++)
                    {
                        if (results[k].Passed == false) { blocked++; earliest = Mathf.Min(earliest, results[k].LastX); blockedStarts.Add($"{starts[k] * Dt:F1}s→{results[k].LastX:F0}"); continue; }
                        if (Replay(results[k], starts[k], x0, movers, cfg, head, mask, out float hitX, out why) == false) { struck++; struckAt = Mathf.Min(struckAt, hitX); }
                    }
                    failures += blocked + struck;
                    sb.AppendLine($"{GP.Sections[i].Name} x {x0:F0}→{x1:F0} (박자 {starts.Length}개, 한 바퀴 {cycle * Dt:F1}초): "
                        + (blocked + struck == 0 ? "✔" : $"✘ 길 없음 {blocked}{(blocked > 0 ? $"(가장 이른 x {earliest:F1})" : "")} · 진짜 커널에서 닿음 {struck}{(struck > 0 ? $"(x {struckAt:F1})" : "")}")
                        + $" · {watch.ElapsedMilliseconds / 1000f:F0}초 · 촘촘히 잰 박자 {used.Count(g => g > 0)}/{used.Count(g => g > 1)}" + (blocked > 0 ? " · " + string.Join(" ", blockedStarts.Take(12)) : ""));

                    //  긴 작업이라 구간마다 남긴다 — 도중에 봐도 어디까지 됐는지 보인다.
                    Directory.CreateDirectory("Logs");
                    File.WriteAllText(log, sb.ToString());

                    if (struck > 0) { sb.AppendLine("    " + why); }
                }
            }
            finally
            {
                movers.Restore();
            }
            int leaked = movers.PoseMismatches();
            if (leaked > 0) { failures++; }
            sb.AppendLine($"막힘 {failures}건 · {watch.ElapsedMilliseconds / 1000f:F0}초 · 자세 복원 {(leaked == 0 ? "✔" : $"✘ {leaked}개")}");
            Directory.CreateDirectory("Logs");
            File.WriteAllText(log, sb.ToString());
            return sb.ToString();
        }

        //  찾은 날갯짓을 게임의 진짜 이동 커널로 다시 날린다. 한 번이라도 닿으면 false.
        private static bool Replay(FlightResult r, int start, float x0, FlappySceneMovers movers, LOP.MasterData.FlappyConfig cfg, LOP.FlappyHead head, int mask,
                                   out float hitX, out string why)
        {
            var inner = new GameFramework.Physics.UnityCollisionQuery();
            var query = new LOP.FlappyTwoCircleQuery();
            why = null;
            float x = x0, y = r.StartY - cfg.BodyRadius, tilt = 0f;
            int age = 15;
            for (int s = 0; s < r.Flaps.Length; s++)
            {
                hitX = x;
                movers.PoseForTick(start + s, Dt);
                age = r.Flaps[s] ? 0 : Mathf.Min(SectionReach.MaxAge - 1, age + 1);
                float vy = age == 0 ? cfg.FlapImpulse : Mathf.Max(-cfg.MaxFallSpeed, cfg.FlapImpulse - cfg.Gravity * Dt * age);
                var foot = new Vector3(x, y, 0f);
                //  게임 순서(FlappyWorld.Mutation): 이 틱 자세 → 장애물이 쳤나 → 이동.
                if (LOP.FlappyMoverOverlap.StruckBy(foot, cfg.BodyRadius, cfg.BodyHeight, mask, 0f, head.Exists ? head.Tilted(tilt) : head)) { why = $"침 틱{s} x{x:F2} 몸 {y + cfg.BodyRadius:F2}"; return false; }
                tilt = LOP.FlappyTilt.Step(tilt, LOP.FlappyTilt.Target(vy, cfg.FlapImpulse, cfg.MaxFallSpeed), Dt);
                float speed = cfg.ForwardSpeed;
                if (movers.TailWind(x, y + cfg.BodyHeight * 0.5f, start + s, Dt, out float strength, out float cap))
                {
                    speed = Mathf.Max(speed, Mathf.Min(speed + (LOP.FlappyTailWind.Speed - speed) * strength, cap));
                }
                query.Reset(inner, head.Exists ? head.Tilted(tilt) : head);
                var moved = KinematicMover.Move(new KinematicMoveInput(foot, new Vector3(speed, vy, 0f), cfg.BodyRadius, cfg.BodyHeight, Dt, mask,
                    stepOffset: 0f, groundProbe: 0f, lyingLength: 0f), query);
                float wantX = x + speed * Dt, wantY = y + vy * Dt;
                if (Mathf.Abs(moved.position.x - wantX) > 1e-3f || Mathf.Abs(moved.position.y - wantY) > 1e-3f) { why = $"막힘 틱{s} x{x:F2} 몸 {y + cfg.BodyRadius:F2} 원함 ({wantX - x:F3},{wantY - y:F3}) 실제 ({moved.position.x - x:F3},{moved.position.y - y:F3}) 바닥 {GP.Floor(x):F2} 천장 {GP.Ceil(x):F2}"; return false; }
                x = wantX;
                y = wantY;
            }
            hitX = x;
            return true;
        }

        [MenuItem("LOP/Debug/Flappy 광산 그랑프리 이어 날기 검사")]
        public static void RunWholeFromMenu() => Debug.Log(RunWhole(out _));

        /// <summary>
        /// 출발 자리에서 결승까지 <b>한 번에 이어서</b> 난다. 구간 검사는 구간마다 아무 높이에서나 새로 출발하므로, 앞 구간을 빠져나온 새가
        /// 실제로 가질 수 있는 높이·속도로는 못 들어가는 이음매를 못 본다. 상태를 솎아 가며 찾으므로 ✘는 "못 찾았다"는 뜻이다.
        /// </summary>
        public static string RunWhole(out int failures, int beats = 6, int minFlapTicks = 15, float margin = 0.04f, int maxNodes = 3000)
        {
            failures = -1;
            if (FlappyClassicCourseBuilder.TryReadConfig(out LOP.MasterData.FlappyConfig cfg) == false) { return "[그랑프리 이어 날기] FlappyConfig를 못 읽었다."; }
            Physics.SyncTransforms();
            FlappySceneMovers movers = FlappySceneMovers.Collect();
            if (movers.Paths == 0) { return "[그랑프리 이어 날기] 열린 씬에 광산 그랑프리가 없다 — 맵 씬을 열고 구워라."; }
            float[] spawns = Object.FindObjectsByType<LOP.SpawnPoint>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(p => p.transform.position.y + cfg.BodyRadius).ToArray();
            if (spawns.Length == 0) { return "[그랑프리 이어 날기] 출발 자리가 없다."; }

            var body = new FlightBody(cfg.ForwardSpeed, cfg.FlapImpulse, cfg.Gravity, cfg.MaxFallSpeed, Dt, cfg.BodyRadius, cfg.HeadRadius, cfg.HeadUp, cfg.HeadBack);
            LOP.FlappyHead head = cfg.HeadRadius > 0f ? new LOP.FlappyHead(cfg.HeadRadius, cfg.HeadUp, cfg.HeadBack) : LOP.FlappyHead.None;
            int mask = LayerMask.GetMask("Default", FlappyHologram.LayerName);
            var floor = new HeightTable(Line(FlappyGrandPrixCourseBuilder.FloorLine()), -5f, GP.Length + 5f);
            var ceiling = new HeightTable(Line(FlappyGrandPrixCourseBuilder.CeilingLine()), -5f, GP.Length + 5f);
            var moving = new HashSet<Collider>(movers.Colliders);
            FlightShape[] still = Object.FindObjectsByType<Collider>(FindObjectsSortMode.None)
                .Where(c => c is MeshCollider == false && c.gameObject.scene.IsValid() && moving.Contains(c) == false && Near(c, 0f, GP.Length)).Select(Shape).ToArray();
            Collider[] movingColliders = movers.Colliders.ToArray();
            LOP.FlappyPathMover[] tails = Object.FindObjectsByType<LOP.FlappyPathMover>(FindObjectsSortMode.None).Where(m => m.TailWind).ToArray();
            float windFrom = tails[0].WindFromX, windTo = tails[0].WindToX;
            var rail = new HeightTable(tails[0].Path.HeightAt, 0f, GP.Length);
            int ticks = Mathf.CeilToInt(GP.Length / (cfg.ForwardSpeed * Dt)) + 2;
            //  0.1초 배수가 아닌 간격으로 흩어, 박자끼리의 조합이 겹치지 않게 한다.
            int[] starts = Enumerable.Range(0, beats).Select(k => k * 787).ToArray();
            var shapes = new FlightShape[beats][][];
            var winds = new (float rear, float speed)[beats][][];
            var results = new FlightResult[beats];
            var sb = new StringBuilder();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            failures = 0;
            try
            {
                for (int k = 0; k < beats; k++)
                {
                    shapes[k] = new FlightShape[ticks + 1][];
                    winds[k] = new (float, float)[ticks + 1][];
                    for (int s = 0; s <= ticks; s++)
                    {
                        movers.PoseForTick(starts[k] + s, Dt);
                        //  새가 이 틱에 있을 수 있는 x — 내내 보통 빠르기 ~ 바람을 내내 탄 경우.
                        float slow = s * cfg.ForwardSpeed * Dt, gain = Mathf.Clamp(slow - windFrom, 0f, windTo - windFrom) * (LOP.FlappyTailWind.Speed / cfg.ForwardSpeed - 1f);
                        float lo = slow - 1f, hi = slow + gain + 1f;
                        shapes[k][s] = still.Where(q => q.MaxX > lo - 2f && q.MinX < hi + 2f).Concat(movingColliders.Where(c => Near(c, lo, hi)).Select(Shape)).ToArray();
                        winds[k][s] = tails.Select(m => (rear: m.transform.position.x - m.RearOffset, m.Speed)).Where(w => w.rear >= windFrom && w.rear <= windTo).ToArray();
                    }
                }
                Parallel.For(0, beats, new ParallelOptions { MaxDegreeOfParallelism = Mathf.Max(1, System.Environment.ProcessorCount / 2) }, k =>
                {
                    results[k] = FlightSearch.Run(body, 0f, GP.Length, spawns, minFlapTicks, s => shapes[k][Mathf.Min(s, ticks)], floor, ceiling,
                        (s, x, y) => WindSpeed(winds[k][Mathf.Min(s, ticks)], x, y, x >= windFrom ? rail.At(x) : 0f, windFrom, cfg.ForwardSpeed), margin, 0.15f, maxNodes);
                });
                for (int k = 0; k < beats; k++)
                {
                    float hitX = results[k].LastX;
                    string why = "길을 못 찾음";
                    bool ok = results[k].Passed && Replay(results[k], starts[k], 0f, movers, cfg, head, mask, out hitX, out why);
                    if (ok == false) { failures++; }
                    sb.AppendLine($"  출발 {starts[k] * Dt:F1}초: {(ok ? $"✔ {results[k].Flaps.Length * Dt:F1}초 · 날갯짓 {results[k].Flaps.Count(f => f)}번" : $"✘ x {hitX:F1} {why}")}");
                }
            }
            finally
            {
                movers.Restore();
            }
            int leaked = movers.PoseMismatches();
            if (leaked > 0) { failures++; }
            string text = $"[그랑프리 이어 날기] 출발 → 결승 {GP.Length:F0} m · 초당 {1f / (minFlapTicks * Dt):F1}번 · 여유 {margin * 100f:F0} cm · 실패 {failures}/{beats} · {watch.ElapsedMilliseconds / 1000f:F0}초 · 자세 복원 {(leaked == 0 ? "✔" : "✘")}\n{sb}";
            Directory.CreateDirectory("Logs");
            File.WriteAllText(WholeLogPath, text);
            return text;
        }

        //  FlappyMoveSystem과 같은 식 — 바람 속에서는 빨라지고, 앞 칸에 가까우면 그 칸 속도로 붙잡힌다.
        private static float WindSpeed(IReadOnlyList<(float rear, float speed)> winds, float x, float y, float railY, float windFrom, float forward)
        {
            float strength = 0f, cap = float.MaxValue;
            if (x >= windFrom)
            {
                foreach (var w in winds)
                {
                    float k = LOP.FlappyTailWind.Strength(w.rear - x, y - railY);
                    if (k > strength) { strength = k; cap = LOP.FlappyTailWind.SpeedCap(w.rear - x, w.speed); }
                }
            }
            return strength <= 0f ? forward : Mathf.Max(forward, Mathf.Min(forward + (LOP.FlappyTailWind.Speed - forward) * strength, cap));
        }

        private static bool Near(Collider c, float x0, float x1)
        {
            Bounds b = c.bounds;
            return b.max.x > x0 - 2f && b.min.x < x1 + 2f && b.max.y > -120f;
        }

        private static FlightShape Shape(Collider c)
        {
            Transform t = c.transform;
            switch (c)
            {
                case BoxCollider box:
                {
                    Vector3 p = t.TransformPoint(box.center);
                    return FlightShape.Box(p.x, p.y, box.size.x * 0.5f, box.size.y * 0.5f, t.eulerAngles.z * Mathf.Deg2Rad);
                }
                case SphereCollider ball:
                {
                    Vector3 p = t.TransformPoint(ball.center);
                    return FlightShape.Disc(p.x, p.y, ball.radius);
                }
                case CapsuleCollider rod:
                {
                    Vector3 half = Vector3.up * (rod.height * 0.5f - rod.radius);
                    Vector3 a = t.TransformPoint(rod.center - half), b = t.TransformPoint(rod.center + half);
                    return FlightShape.Rod(a.x, a.y, b.x, b.y, rod.radius);
                }
                default: throw new System.NotSupportedException($"{c.name}: {c.GetType().Name}");
            }
        }

        //  꺾은선 높이. 여러 스레드가 부르므로 배열만 읽는다.
        private static System.Func<float, float> Line(List<Vector2> points)
        {
            float[] xs = points.Select(p => p.x).ToArray(), ys = points.Select(p => p.y).ToArray();
            return x =>
            {
                int i = System.Array.BinarySearch(xs, x);
                if (i >= 0) { return ys[i]; }
                i = ~i;
                if (i == 0) { return ys[0]; }
                if (i == xs.Length) { return ys[ys.Length - 1]; }
                return ys[i - 1] + (ys[i] - ys[i - 1]) * (x - xs[i - 1]) / (xs[i] - xs[i - 1]);
            };
        }
    }
}
