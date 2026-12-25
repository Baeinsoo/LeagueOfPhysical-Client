using System.Collections.Generic;
using System.Linq;
using System.Text;
using LOP;
using LOP.EditorTools;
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
