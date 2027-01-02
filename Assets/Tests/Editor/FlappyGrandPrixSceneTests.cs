using System.Collections.Generic;
using System.Linq;
using System.Text;
using LOP;
using LOP.EditorTools;
using LOP.MapTools;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 저장된 광산 맵 = 지금 코스 숫자로 새로 구운 것. 숫자만 고치고 굽기를 빠뜨리면 플레이어는 옛 박자의 맵을 받는데,
/// 코스 시험은 코드끼리만 비교해서 못 잡는다.
/// </summary>
public class FlappyGrandPrixSceneTests
{
    private const string ScenePath = "Assets/Art/Scenes/FlappyRaceMap.unity";

    [Test]
    public void 저장된_맵의_판정과_움직임은_새로_구운_것과_같다()
    {
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = scene.isLoaded == false;
        if (opened) { scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive); }
        var fresh = new GameObject("FreshCourse");
        try
        {
            FlappyGrandPrixCourseBuilder.BuildCourse(fresh.transform);
            List<string> baked = Describe(scene.GetRootGameObjects().Where(g => g.GetComponent<FinishLine>() == null).ToArray());
            List<string> expected = Describe(fresh);
            Assert.Greater(expected.Count, 500, "비교할 것이 있다");
            CollectionAssert.IsEmpty(expected.Except(baked).Take(5), "코스에는 있는데 저장된 맵에 없다 — 다시 구워라");
            CollectionAssert.IsEmpty(baked.Except(expected).Take(5), "저장된 맵에만 있다 — 다시 구워라");
            Assert.AreEqual(expected.Count, baked.Count);
        }
        finally
        {
            foreach (var c in fresh.GetComponentsInChildren<MeshCollider>()) { Object.DestroyImmediate(c.sharedMesh); }
            Object.DestroyImmediate(fresh);
            if (opened) { EditorSceneManager.CloseScene(scene, removeScene: true); }
        }
    }

    [Test]
    public void 저장된_맵은_깊은_낙하_규칙으로_돈다()
    {
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = scene.isLoaded == false;
        if (opened) { scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive); }
        try
        {
            FlappyMapRules rules = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<FlappyMapRules>()).Single();
            Assert.IsTrue(rules.ManualDash && rules.DiveCharge);
            Assert.AreEqual(FlappyGrandPrixCourseBuilder.DeepDive, (rules.DiveStartRate, rules.DiveFullRate, rules.DiveRampSeconds));
            Assert.AreEqual(FlappyMapRulesField.DefaultDiveRate, rules.DiveRate, "새 칸을 모르는 옛 앱·옛 서버는 예전 빠르기로 돌아야 한다");
            Assert.IsTrue(rules.ComboOverride && rules.ComboStep == 0, "연속 날갯짓 보상은 이 맵에서 끈다");
            Assert.IsTrue(rules.EvenStart, "출발 높이가 다르니 게이지로 메워야 공평하다");
            Assert.AreEqual(GrandPrixCourse.Pipes()[0].Low, rules.FirstGateLow, 1e-3f, "보정의 기준은 코스의 첫 문이다");
        }
        finally
        {
            if (opened) { EditorSceneManager.CloseScene(scene, removeScene: true); }
        }
    }

    [Test]
    public void 승강기_칸은_그린_크기와_판정이_같다()
    {
        //  부품 크기는 블렌더 스크립트에 따로 적혀 있다 — 코스 숫자만 바꾸면 "안 닿았는데 맞는" 칸이 된다(12-26 리뷰에서 발견).
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = scene.isLoaded == false;
        if (opened) { scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive); }
        try
        {
            Transform[] drawn = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).Where(t => t.name.StartsWith("LiftUp") || t.name.StartsWith("LiftDown")).ToArray();
            Assert.AreEqual(GrandPrixCourse.Shafts.Length * GrandPrixCourse.SlabCount, drawn.Length);
            foreach (Transform t in drawn)
            {
                Bounds box = t.parent.GetComponentInChildren<BoxCollider>().bounds;
                Renderer[] parts = t.GetComponentsInChildren<Renderer>();
                Assert.AreEqual(box.max.y, parts.Max(r => r.bounds.max.y), 0.03f, $"{t.parent.name} 윗면");
                Assert.AreEqual(box.min.y, parts.Min(r => r.bounds.min.y), 0.03f, $"{t.parent.name} 아랫면");
                Assert.AreEqual(box.min.x, parts.Min(r => r.bounds.min.x), 0.03f, $"{t.parent.name} 왼쪽");
                Assert.AreEqual(box.max.x, parts.Max(r => r.bounds.max.x), 0.03f, $"{t.parent.name} 오른쪽");
            }
        }
        finally
        {
            if (opened) { EditorSceneManager.CloseScene(scene, removeScene: true); }
        }
    }

    [Test]
    public void 드릴의_판정은_정한_옆모습과_같다()
    {
        var root = new GameObject("DrillShapeTest");
        try
        {
            FlappyGrandPrixCourseBuilder.BuildCourse(root.transform);
            Physics.SyncTransforms();
            int seen = 0;
            foreach (FlappyCycleMover m in root.GetComponentsInChildren<FlappyCycleMover>().Where(q => q.name.StartsWith("Digger_")))
            {
                foreach (Transform drill in m.Wheels)
                {
                    LOP.MapTools.GrandPrixCourse.DrillSize s = drill.name == "Drill" ? LOP.MapTools.GrandPrixCourse.BigDrill : LOP.MapTools.GrandPrixCourse.SmallDrill;
                    Transform shape = drill.Find("Shape");
                    Collider[] parts = shape.GetComponentsInChildren<Collider>();
                    bool Hit(float x, float y) { Vector3 p = shape.TransformPoint(new Vector3(x, y, 0f)); return parts.Any(c => (c.ClosestPoint(p) - p).sqrMagnitude < 1e-8f); }
                    for (float d = 0.05f; d < s.Length + 3f; d += 0.2f)   // 날과 몸통이 만나는 선(6.9·4.0)을 비켜 잰다
                    {
                        float half = d < s.Tip ? Mathf.Sqrt(s.Tip * s.Tip - (s.Tip - d) * (s.Tip - d)) : d < s.Length ? s.Tip + (s.Half - s.Tip) * (d - s.Tip) / (s.Length - s.Tip) : s.Body;
                        foreach (int k in new[] { -1, 1 })
                        {
                            Assert.IsTrue(Hit(k * (half - 0.05f), d), $"{m.name}/{drill.name} 끝에서 {d:F1} m, 옆선 안쪽인데 비었다");
                            //  둥근 끝이 옆면으로 이어지는 자리에서는 공이 옆선보다 조금 부푼다.
                            Assert.IsFalse(Hit(k * (half + 0.2f), d), $"{m.name}/{drill.name} 끝에서 {d:F1} m, 옆선 바깥인데 막힌다");
                        }
                    }
                    Assert.IsFalse(Hit(0f, -0.05f), "끝보다 앞은 비어 있다");
                    seen++;
                }
            }
            Assert.AreEqual(8, seen);
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void 드릴은_그린_폭과_판정이_같고_날마다_도는_이름이_있다()
    {
        //  부품 크기는 블렌더 스크립트에 따로 적혀 있다 — 어긋나면 "안 닿았는데 맞는" 드릴이 된다.
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = scene.isLoaded == false;
        if (opened) { scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive); }
        try
        {
            Transform[] drills = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<FlappyCycleMover>()).Where(m => m.name.StartsWith("Digger_")).SelectMany(m => m.Wheels).ToArray();
            Assert.AreEqual(8, drills.Length);
            foreach (Transform drill in drills)
            {
                GrandPrixCourse.DrillSize s = drill.name == "Drill" ? GrandPrixCourse.BigDrill : GrandPrixCourse.SmallDrill;
                MeshFilter[] parts = drill.GetComponentsInChildren<MeshFilter>();
                Mesh bit = parts.Single(f => f.name.StartsWith(FlappyGrandPrixFx.DrillPrefix)).sharedMesh;
                Mesh body = parts.Single(f => f.name.StartsWith("DrillBase")).sharedMesh;
                Assert.AreEqual(s.Half, bit.bounds.extents.x, 0.03f, $"{drill.name} 날의 폭");
                Assert.AreEqual(s.Length, bit.bounds.size.y, 0.03f, $"{drill.name} 날의 길이");
                Assert.AreEqual(s.Body, body.bounds.extents.x, 0.03f, $"{drill.name} 몸통의 폭");
                float end = body.bounds.max.y;
                Assert.AreEqual(s.Body, body.vertices.Where(v => v.y > end - 0.01f).Max(v => Mathf.Abs(v.x)), 0.03f, $"{drill.name} 몸통 뒤쪽의 폭");
            }
        }
        finally
        {
            if (opened) { EditorSceneManager.CloseScene(scene, true); }
        }
    }

    [Test]
    public void 광차와_바구니의_판정은_그린_모양과_같다()
    {
        //  판의 크기만 재면 그림 속 투명한 여백을 못 잡는다 — 그림의 화소로 잰다.
        var art = new Texture2D(2, 2);
        art.LoadImage(System.IO.File.ReadAllBytes("Assets/Art/Textures/MineGrandPrix/grand_prix_props.png"));
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = scene.isLoaded == false;
        if (opened) { scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive); }
        try
        {
            FlappyPathMover[] tubs = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<FlappyPathMover>()).Where(m => m.name.StartsWith("Tub")).ToArray();
            Assert.AreEqual(GrandPrixCourse.TubCount, tubs.Length);
            foreach (FlappyPathMover tub in tubs)
            {
                Mesh drawn = tub.GetComponentsInChildren<MeshFilter>().Single(f => f.name.StartsWith("Tub")).sharedMesh;
                BoxCollider[] boxes = tub.GetComponentsInChildren<BoxCollider>();
                bool Hit(Vector2 p) => boxes.Any(b => Mathf.Abs(p.x - b.center.x) <= b.size.x * 0.5f && Mathf.Abs(p.y - b.center.y) <= b.size.y * 0.5f);
                bool hangs = tub.name.StartsWith("TubHanging");
                //  (높이, 그려진 반폭) — 통의 몸 전체와 광차의 가장 넓은 테두리
                foreach (float y in hangs ? new[] { -1.2f, -0.9f, -0.5f, 0f, 0.2f } : new[] { 1.55f })
                {
                    float half = 0f;
                    for (float x = 0f; x < 1.8f; x += 0.02f) { if (Inked(drawn, art, new Vector2(x, y)) || Inked(drawn, art, new Vector2(-x, y))) { half = x; } }
                    Assert.Greater(half, 0.5f, $"{tub.name} {y} m: 그림이 있다");
                    Assert.IsTrue(Hit(new Vector2(half - 0.15f, y)) && Hit(new Vector2(0.15f - half, y)), $"{tub.name} {y} m: 그림(반폭 {half:F2})이 있는데 안 막힌다");
                    Assert.IsFalse(Hit(new Vector2(half + 0.15f, y)) || Hit(new Vector2(-half - 0.15f, y)), $"{tub.name} {y} m: 그림(반폭 {half:F2}) 밖인데 막힌다");
                }
                float top = boxes.Where(b => b.name != "Rope").Max(b => b.center.y + b.size.y * 0.5f), bottom = boxes.Min(b => b.center.y - b.size.y * 0.5f);
                bool Row(float y) { for (float x = -1.4f; x <= 1.4f; x += 0.02f) { if (Inked(drawn, art, new Vector2(x, y))) { return true; } } return false; }
                Assert.IsTrue(Row(top - 0.1f), $"{tub.name} 윗면");
                //  광차의 바퀴는 따로 도는 그림이라 통 그림에는 어두운 축판만 있다.
                Assert.IsTrue(Row(bottom + 0.1f), $"{tub.name} 아랫면");
            }
        }
        finally
        {
            Object.DestroyImmediate(art);
            if (opened) { EditorSceneManager.CloseScene(scene, true); }
        }

        static bool Inked(Mesh mesh, Texture2D art, Vector2 at)
        {
            Vector3[] v = mesh.vertices;
            Vector2[] uv = mesh.uv;
            int[] t = mesh.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector2 a = v[t[i]], ab = (Vector2)v[t[i + 1]] - a, ac = (Vector2)v[t[i + 2]] - a, p = at - a;
                float area = ab.x * ac.y - ab.y * ac.x;
                if (Mathf.Abs(area) < 1e-6f) { continue; }
                float s = (p.x * ac.y - p.y * ac.x) / area, u = (ab.x * p.y - ab.y * p.x) / area;
                if (s < 0f || u < 0f || s + u > 1f) { continue; }
                Vector2 q = uv[t[i]] + (uv[t[i + 1]] - uv[t[i]]) * s + (uv[t[i + 2]] - uv[t[i]]) * u;
                if (art.GetPixelBilinear(q.x, q.y).a > 0.5f) { return true; }
            }
            return false;
        }
    }

    [Test]
    public void 광차와_바구니는_부딪히기_0_9초_전부터_보이거나_경고등이_깜박인다()
    {
        //  선수(4.5 m/s)와 마주 오는 광차가 겹치기 직전까지 이어서 보인 시간. 화면은 세로 시야각 40도, 가로는 폰(19.5:9).
        const float forward = 4.5f, dt = 0.05f;
        float worst = float.MaxValue;
        string where = "";
        int met = 0;
        for (int i = 0; i < GrandPrixCourse.TubCount; i++)
        {
            float side = GrandPrixCourse.TubHangs(i) ? 1f : -1f, reach = side > 0f ? 1.4f : GrandPrixCourse.CarHeight;
            for (float phase = 0f; phase < 18f; phase += 0.75f)
            {
                float seen = -1f, before = float.MaxValue;
                for (float t = 0f; t < 15f; t += dt)
                {
                    float px = 440f + forward * t, x = GrandPrixCourse.TubStartX + Mathf.Repeat(i * GrandPrixCourse.TubGap + GrandPrixCourse.TubSpeed * (t + phase), GrandPrixCourse.TubLoop), dx = x - px;
                    if (dx > before + 5f) { seen = -1f; }
                    before = dx;
                    float half = (23f + (float)GrandPrixCourse.CameraExtra(px)) * Mathf.Tan(20f * Mathf.Deg2Rad), wide = half * 19.5f / 9f;
                    if (dx < 0f || dx > wide + 2f) { continue; }
                    float tip = side * (float)GrandPrixCourse.TubY(i, x) - reach, wall = side * (float)(side > 0f ? GrandPrixCourse.Ceil(x) : GrandPrixCourse.Floor(x));
                    bool open = tip < wall - 0.5f;
                    bool lamp = GrandPrixCourse.Mouths.Any(m => m.Lead > 0f && m.Up == side > 0f && x > m.Face - 0.01f && x < m.Face + m.Lead
                        && Mathf.Abs(m.Face - px) < wide && Mathf.Abs(m.LampY - (float)GrandPrixCourse.CameraY(px)) < half);
                    if (lamp || (open && dx < wide && tip < side * (float)GrandPrixCourse.CameraY(px) + half - 0.7f)) { if (seen < 0f) { seen = t; } }
                    else if (dx > 1.8f) { seen = -1f; }
                    if (open && dx <= 1.8f && dx > 1.35f)
                    {
                        met++;
                        float lead = seen < 0f ? 0f : t - seen;
                        if (lead < worst) { worst = lead; where = $"광차 {i} x={x:F1}"; }
                    }
                }
            }
        }
        Assert.Greater(met, 50, "마주친 자리를 실제로 쟀다");
        Assert.Greater(worst, 0.9f, $"{where} {worst:F2}초");
    }

    [Test]
    public void 입구의_뒤쪽_기둥은_드나드는_광차보다_먼저_그린다()
    {
        //  반투명끼리는 깊이를 안 보고 그리는 차례대로 덮는다. 차례가 같거나 늦으면 뒤 기둥이 광차 몸통 위에 그려진다.
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        try
        {
            MeshRenderer[] all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshRenderer>(true)).ToArray();
            MeshRenderer[] backs = all.Where(r => r.name.StartsWith("Gate_") && r.name.EndsWith("Far")).ToArray();
            Assert.AreEqual(GrandPrixCourse.Mouths.Length, backs.Length);
            int tub = all.Where(r => r.GetComponentsInParent<Transform>(true).Any(t => t.name.StartsWith("Tub_") || t.name.StartsWith("TubHanging"))).Min(r => r.sharedMaterial.renderQueue);
            foreach (MeshRenderer r in backs) { Assert.Less(r.sharedMaterial.renderQueue, tub, r.name); }
        }
        finally { EditorSceneManager.CloseScene(scene, true); }
    }

    [Test]
    public void 경고등은_모두_빛무리를_달고_꺼진_채로_저장되고_낙석마다_붉은_띠가_있다()
    {
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = scene.isLoaded == false;
        if (opened) { scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive); }
        try
        {
            Transform[] all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToArray();
            Transform[] lamps = all.Where(t => t.name.StartsWith(FlappyGrandPrixFx.BeaconPrefix)).ToArray();
            Assert.Greater(lamps.Length, 70, "승강기 칸마다 둘, 낙석마다 하나, 드릴마다 한 벌");
            Assert.AreEqual(3, lamps.Count(t => t.name.StartsWith(FlappyGrandPrixFx.BeaconPrefix + FlappyGrandPrixFx.ExitLamp)), "광차와 바구니가 바위에서 나오는 자리 — 비탈 끝과 언덕");
            foreach (Transform lamp in lamps)
            {
                var glow = lamp.Find(FlappyGrandPrixFx.GlowName)?.GetComponent<MeshRenderer>();
                Assert.IsNotNull(glow, lamp.name);
                Assert.IsFalse(glow.enabled, $"{lamp.name}: 처음엔 꺼져 있다");
            }
            FlappyRockfall[] rocks = all.Select(t => t.GetComponent<FlappyRockfall>()).Where(r => r != null).ToArray();
            Assert.AreEqual(GrandPrixCourse.Chutes.Length, rocks.Length);
            foreach (FlappyRockfall r in rocks)
            {
                var band = r.transform.Find(FlappyRockfallWarnFx.BandName).GetComponent<MeshRenderer>();
                Assert.IsFalse(band.enabled, $"{r.name}: 처음엔 꺼져 있다");
                Assert.AreEqual(r.Size, band.bounds.size.x, 0.02f, $"{r.name}: 띠의 폭 = 바위 판정의 폭");
                Assert.Less(band.bounds.min.y, (float)GrandPrixCourse.Floor(r.transform.position.x) + 0.05f, $"{r.name}: 바닥까지 닿는다");
            }
        }
        finally
        {
            if (opened) { EditorSceneManager.CloseScene(scene, true); }
        }
    }

    //  이름·자리·값을 글로 적어 비교한다. 이름이 같은 장애물끼리는 값으로 갈린다.
    private static List<string> Describe(params GameObject[] roots)
    {
        var all = new List<string>();
        foreach (GameObject root in roots)
        {
            foreach (Collider c in root.GetComponentsInChildren<Collider>())
            {
                if (c.GetComponentInParent<FinishLine>() != null) { continue; }
                string shape = c switch
                {
                    BoxCollider b => $"상자 {V(b.center)} {V(b.size)}",
                    SphereCollider s => $"공 {V(s.center)} {F(s.radius)}",
                    CapsuleCollider p => $"막대 {V(p.center)} {F(p.radius)} {F(p.height)}",
                    MeshCollider m => $"면 {string.Join(" ", m.sharedMesh.vertices.Select(V))}",
                    _ => c.GetType().Name,
                };
                all.Add($"{c.transform.parent.name}/{c.name} {(c.enabled ? "" : "꺼짐 ")}{(c.isTrigger ? "트리거 " : "")}{V(c.transform.position)} {F(c.transform.eulerAngles.z)} {shape}");
            }
            foreach (var m in root.GetComponentsInChildren<FlappyCycleMover>(true))
            {
                all.Add($"박자 {m.name} {V(m.transform.position)} {F(m.Period)} {F(m.PhaseSeconds)} {m.Solid} {string.Join(" ", m.Keys.Select(k => V(k)))} 바퀴 {string.Join(" ", m.WheelSpeeds.Select(F))}");
            }
            foreach (var m in root.GetComponentsInChildren<FlappyPathMover>(true))
            {
                all.Add($"길 {m.name} {F(m.StartX)} {F(m.LoopLength)} {F(m.Offset)} {F(m.Speed)} {F(m.Axle)} {m.TailWind} {F(m.RearOffset)} {F(m.WindFromX)} {F(m.WindToX)} {m.Path.name}");
            }
            foreach (var p in root.GetComponentsInChildren<FlappyRailPath>(true))
            {
                all.Add($"레일 {p.name} {F(p.StartX)} {F(p.Step)} {string.Join(" ", p.Heights.Select(F))}");
            }
        }
        return all;
    }

    //  저장하면서 끝자리가 흔들릴 수 있어 1 mm로 다듬는다.
    private static string F(float v) => (Mathf.Round(v * 1000f) / 1000f + 0f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    private static string V(Vector3 v) => $"({F(v.x)},{F(v.y)},{F(v.z)})";
}
