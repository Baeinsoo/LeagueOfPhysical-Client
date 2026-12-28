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
    public void 바위_속을_지나는_광차는_나오기_전부터_굴_안에_보인다()
    {
        //  바위에 가리면 코앞에서 갑자기 튀어나온다(12-28 사용자). 나오는 자리는 둘: 급강하 왼쪽(467)과 오른쪽 끝(500).
        int hidden = 0;
        for (int i = 0; i < GrandPrixCourse.TubCount; i++)
        {
            bool up = GrandPrixCourse.TubHangs(i);
            float side = up ? 1f : -1f;
            foreach (var (from, to) in new[] { (467f, 484f), (499f, 504.4f) })
            {
                for (float x = from; x <= to; x += 0.25f)
                {
                    float y = (float)GrandPrixCourse.TubY(i, x), edge = (float)(up ? GrandPrixCourse.Ceil(x) : GrandPrixCourse.Floor(x));
                    if (side * (y - edge) < GrandPrixCourse.TubRadius) { continue; }   // 아직 통로에 나와 있다
                    hidden++;
                    foreach (float dx in new[] { -1.3f, 0f, 1.3f })
                    {
                        Assert.IsTrue(FlappyGrandPrixDressing.TubTunnel(x + dx, up, out var band), $"광차 {i} x={x} 굴이 없다");
                        Assert.GreaterOrEqual(side * band.far, side * y + 1f, $"광차 {i} x={x} 굴이 얕다");
                        float wallHere = side * (float)(up ? GrandPrixCourse.Ceil(x + dx) : GrandPrixCourse.Floor(x + dx));
                        Assert.LessOrEqual(side * band.near, Mathf.Max(side * y - GrandPrixCourse.TubRadius, wallHere) + 1e-3f, $"광차 {i} x={x} 통로 쪽이 가린다");
                    }
                }
            }
        }
        Assert.Greater(hidden, 100, "바위 속 자리를 실제로 쟀다");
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
