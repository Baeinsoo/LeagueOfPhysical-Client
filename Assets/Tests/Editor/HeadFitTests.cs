using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>얼굴형에 맞추는 계산 — 작은 손 메시로 규칙만 본다.</summary>
    public class HeadFitterTests
    {
        private static readonly Vector3[] Cage = { Vector3.zero, Vector3.right, Vector3.up, Vector3.forward };
        private static readonly int[] Faces = { 0, 1, 2, 0, 2, 3, 0, 3, 1, 1, 3, 2 };

        private static HeadFitBinding Bind(Vector3[] points, float[] rigid = null)
        {
            var b = CharacterEditor.HeadFitBinder.Bind("t", points, Array.Empty<int>(), Cage, Faces, false);
            b.rigid = rigid ?? Array.Empty<float>();
            return b;
        }

        private static Vector3[] RandomPoints(int count)
        {
            var random = new System.Random(3);
            float Next() => (float)random.NextDouble() * 2f - 0.5f;
            return Enumerable.Range(0, count).Select(_ => new Vector3(Next(), Next(), Next())).ToArray();
        }

        private static readonly Func<Vector3, Vector3> Warp = p => new Vector3(p.x * 1.4f + 0.1f * p.y, p.y * 0.8f, p.z * 1.1f - 0.2f * p.x);

        [Test]
        public void 틀이_그대로면_점도_그대로다()
        {
            var points = RandomPoints(50);
            CollectionAssert.AreEqual(points, HeadFitter.Fit(points, Bind(points), Cage, Cage));
        }

        [Test]
        public void 틀을_통째로_옮기면_모든_점이_그만큼_간다()
        {
            var points = RandomPoints(50);
            var by = new Vector3(0.3f, -0.2f, 0.5f);
            var moved = HeadFitter.Fit(points, Bind(points), Cage, Cage.Select(c => c + by).ToArray());
            for (int i = 0; i < points.Length; i++) Assert.Less(Vector3.Distance(points[i] + by, moved[i]), 1e-5f);
        }

        [Test]
        public void 틀_면_위의_점은_면을_따라간다()
        {
            var points = new[] { new Vector3(0.2f, 0.3f, 0f), new Vector3(0.25f, 0.25f, 0.5f) };
            var moved = HeadFitter.Fit(points, Bind(points), Cage, Cage.Select(Warp).ToArray());
            for (int i = 0; i < points.Length; i++) Assert.Less(Vector3.Distance(Warp(points[i]), moved[i]), 1e-5f);
        }

        [Test]
        public void 딱딱한_점들은_모양을_지키고_통째로_움직인다()
        {
            var points = RandomPoints(20);
            var moved = HeadFitter.Fit(points, Bind(points, Enumerable.Repeat(1f, 20).ToArray()), Cage, Cage.Select(Warp).ToArray());
            var soft = HeadFitter.Fit(points, Bind(points), Cage, Cage.Select(Warp).ToArray());
            float scale = Vector3.Distance(moved[0], moved[1]) / Vector3.Distance(points[0], points[1]);
            Assert.Greater(Vector3.Distance(points[0], moved[0]), 0.01f, "움직이긴 했다");
            for (int i = 0; i < 20; i++)
            {
                for (int j = i + 1; j < 20; j++) Assert.AreEqual(scale, Vector3.Distance(moved[i], moved[j]) / Vector3.Distance(points[i], points[j]), 1e-3f);
            }
            Vector3 Center(Vector3[] p) => p.Aggregate(Vector3.zero, (a, b) => a + b) / p.Length;
            Assert.Less(Vector3.Distance(Center(soft), Center(moved)), 1e-5f);
        }

        [Test]
        public void 딱딱한_점들은_틀이_돌면_같이_돈다()
        {
            var turn = Quaternion.Euler(20f, -65f, 40f);
            var points = RandomPoints(20).Select(p => p * 0.2f + new Vector3(0.2f, 0.2f, 0f)).Select(p => new Vector3(p.x, p.y, 0f)).ToArray();
            var moved = HeadFitter.Fit(points, Bind(points, Enumerable.Repeat(1f, 20).ToArray()), Cage, Cage.Select(c => turn * c * 1.5f).ToArray());
            for (int i = 0; i < points.Length; i++) Assert.Less(Vector3.Distance(turn * points[i] * 1.5f, moved[i]), 2e-3f);
        }

        [Test]
        public void 가장_가까운_면을_찾는다()
        {
            var points = RandomPoints(60);
            var b = Bind(points);
            for (int i = 0; i < points.Length; i++)
            {
                var w = b.weights[i];
                Assert.IsTrue(w.x >= -1e-6f && w.y >= -1e-6f && w.x + w.y <= 1.000001f);
                var found = Cage[b.corners[i * 3]] * (1f - w.x - w.y) + Cage[b.corners[i * 3 + 1]] * w.x + Cage[b.corners[i * 3 + 2]] * w.y;
                float best = float.MaxValue;
                for (int f = 0; f < Faces.Length; f += 3)
                {
                    for (int u = 0; u <= 40; u++)
                    {
                        for (int v = 0; u + v <= 40; v++)
                        {
                            var at = Cage[Faces[f]] * (1f - (u + v) / 40f) + Cage[Faces[f + 1]] * (u / 40f) + Cage[Faces[f + 2]] * (v / 40f);
                            best = Mathf.Min(best, Vector3.Distance(points[i], at));
                        }
                    }
                }
                Assert.LessOrEqual(Vector3.Distance(points[i], found), best + 1e-5f);
            }
        }

        [Test]
        public void 얼굴형_숫자는_끝값에서_잘리고_값으로_비교한다()
        {
            var a = default(HeadShape).With(HeadShapeItem.JawWidth, 500);
            Assert.AreEqual(100, a[HeadShapeItem.JawWidth]);
            Assert.AreEqual(-100, a.With(HeadShapeItem.JawWidth, -500)[HeadShapeItem.JawWidth]);
            Assert.AreEqual(a, default(HeadShape).With(HeadShapeItem.JawWidth, 100));
            Assert.AreEqual(a.GetHashCode(), default(HeadShape).With(HeadShapeItem.JawWidth, 100).GetHashCode());
            Assert.AreNotEqual(a, default(HeadShape));
            Assert.AreEqual(default(HeadShape), a.With(HeadShapeItem.JawWidth, 0));
            Assert.IsTrue(a.With(HeadShapeItem.JawWidth, 0).IsDefault);
            Assert.IsFalse(a.IsDefault);
            Assert.AreEqual(HeadShape.ItemCount, Enum.GetValues(typeof(HeadShapeItem)).Length);
        }
    }

    /// <summary>실제 선수 모델과 묶은 자료를 본다.</summary>
    public class HeadFitSetTests
    {
        private const float GameMillimeters = 3000f;   // 메시 1 = 게임 3 m
        private static readonly string[] Heads = Parts("Head_");
        private static readonly string[] Hairs = Parts("Hair_");

        //  이름을 적어 두지 않는다 — 새 머리 모양을 넣으면 시험이 저절로 그것도 본다.
        public static string[] Parts(string prefix) => AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Chibi/Chibi.prefab")
            .GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r => r.name).Where(n => n.StartsWith(prefix)).OrderBy(n => n).ToArray();

        private HeadFitSet set;
        private GameObject prefab;

        [OneTimeSetUp]
        public void Load()
        {
            set = AssetDatabase.LoadAssetAtPath<HeadFitSet>(HeadFitSet.Address);
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Chibi/Chibi.prefab");
        }

        private SkinnedMeshRenderer Part(string name) => prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == name);

        private Mesh Build(string part, string hair, HeadShape shape)
        {
            var r = Part(part);
            return HeadFitMeshBuilder.Build(r.sharedMesh, r.bones, set, hair, shape);
        }

        private static IEnumerable<HeadShape> Shapes()
        {
            foreach (HeadShapeItem item in Enum.GetValues(typeof(HeadShapeItem)))
            {
                yield return default(HeadShape).With(item, 100);
                yield return default(HeadShape).With(item, -100);
            }
            var random = new System.Random(5);
            for (int n = 0; n < 5; n++)
            {
                var shape = default(HeadShape);
                foreach (HeadShapeItem item in Enum.GetValues(typeof(HeadShapeItem))) shape = shape.With(item, random.Next(-60, 61));
                yield return shape;
            }
            //  실제로 고를 수 있는 얼굴형도 모두 본다.
            foreach (string name in HeadShapes.Names) yield return HeadShapes.Of(name);
        }

        private static string Say(HeadShape shape)
            => string.Join(" ", Enum.GetValues(typeof(HeadShapeItem)).Cast<HeadShapeItem>().Where(i => shape[i] != 0).Select(i => i + "=" + shape[i]));

        //  틀(PlayerHeadCage.fbx)을 다시 빚고 묶지 않으면 게임은 옛 모양을 쓴다.
        [Test]
        public void 저장된_틀이_지금_틀_파일과_같다()
        {
            var now = ScriptableObject.CreateInstance<HeadFitSet>();
            CharacterEditor.HeadFitBinder.ReadCage(now, prefab);
            CollectionAssert.AreEqual(now.triangles, set.triangles);
            Same(now.cage, set.cage);
            Same(now.shapeMoves, set.shapeMoves);
            CollectionAssert.AreEqual(now.hairCages.Select(h => h.hair), set.hairCages.Select(h => h.hair));
            for (int i = 0; i < now.hairCages.Length; i++) Same(now.hairCages[i].points, set.hairCages[i].points);
            Same(now.spots.Select(s => s.point).ToArray(), set.spots.Select(s => s.point).ToArray());
            UnityEngine.Object.DestroyImmediate(now);

            void Same(Vector3[] want, Vector3[] got)
            {
                Assert.AreEqual(want.Length, got.Length);
                for (int i = 0; i < want.Length; i++) Assert.Less(Vector3.Distance(want[i], got[i]) * GameMillimeters, 0.01f, "LOP/Chibi/Bind Head Items를 다시 돌린다");
            }
        }

        //  Player.fbx를 바꾸고 다시 묶지 않으면 여기서 걸린다.
        [Test]
        public void 머리에_붙는_메시가_모두_지금_모양으로_묶여_있다()
        {
            Assert.IsNotNull(set, "LOP/Chibi/Bind Head Items를 돌린다");
            var onHead = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.sharedMesh.boneWeights.Select(w => r.bones[w.boneIndex0]).Distinct().All(b => b.name == "Head" || b.parent.name == "Head")).ToArray();
            Assert.GreaterOrEqual(onHead.Length, 5);
            foreach (var r in onHead)
            {
                var binding = set.BindingOf(r.name);
                Assert.IsNotNull(binding, r.name + "이 묶여 있지 않다");
                Assert.IsTrue(binding.Matches(r.sharedMesh.vertices), r.name + "을 다시 묶어야 한다");
                Assert.AreEqual(r.name, r.sharedMesh.name);
                Assert.IsTrue(r.sharedMesh.isReadable, r.name);
            }
        }

        [Test]
        public void 틀은_점_162개이고_겉틀은_그_바깥에_있다()
        {
            Assert.AreEqual(HeadFitSet.CagePointCount, set.cage.Length);
            Assert.AreEqual(320 * 3, set.triangles.Length);
            Assert.AreEqual(HeadShape.CageItemCount * 2 * HeadFitSet.CagePointCount, set.shapeMoves.Length);
            var center = new Vector3(0f, 0.325f, -0.012f);
            foreach (string hair in Hairs)
            {
                var points = set.HairCageOf(hair);
                Assert.AreEqual(set.cage.Length, points.Length);
                for (int i = 0; i < points.Length; i++)
                {
                    Assert.GreaterOrEqual(Vector3.Distance(points[i], center), Vector3.Distance(set.cage[i], center) - 1e-4f);
                    Assert.Greater(Vector3.Dot((points[i] - center).normalized, (set.cage[i] - center).normalized), 0.999f, "번호가 어긋났다");
                }
                Assert.Greater(points.Max(p => p.x), set.cage.Max(p => p.x) + 0.02f);
            }
            for (int s = 0; s < HeadShape.CageItemCount * 2; s++)
            {
                float most = Enumerable.Range(0, 162).Max(i => set.shapeMoves[s * 162 + i].magnitude) * GameMillimeters;
                Assert.That(most, Is.InRange(10f, 80f), (HeadShapeItem)(s / 2) + " " + s % 2);
            }
        }

        [Test]
        public void 늘리는_끝은_크고_줄이는_끝은_작다()
        {
            float Size(HeadShape s, int axis) { var c = set.CageFor(s); return c.Max(p => p[axis]) - c.Min(p => p[axis]); }
            foreach (var (item, axis) in new[] { (HeadShapeItem.HeadSize, 0), (HeadShapeItem.HeadWidth, 0), (HeadShapeItem.HeadHeight, 1), (HeadShapeItem.HeadDepth, 2) })
            {
                float now = Size(default, axis);
                Assert.Greater(Size(default(HeadShape).With(item, 100), axis), now * 1.04f, item.ToString());
                Assert.Less(Size(default(HeadShape).With(item, -100), axis), now * 0.96f, item.ToString());
            }
        }

        [Test]
        public void 만든_메시는_가벼운_단계와_뼈_몫을_그대로_지닌다()
        {
            foreach (string part in Heads.Concat(Hairs).Append("Goggles_Boy"))
            {
                var source = Part(part).sharedMesh;
                var made = Build(part, "Hair_Girl", default(HeadShape).With(HeadShapeItem.HeadWidth, 100));
                Assert.AreEqual(source.lodCount, made.lodCount, part);
                for (int lod = 0; lod < source.lodCount; lod++) Assert.AreEqual(source.GetLod(0, lod).indexCount, made.GetLod(0, lod).indexCount);
                CollectionAssert.AreEqual(source.boneWeights, made.boneWeights);
                CollectionAssert.AreEqual(source.uv, made.uv);
                CollectionAssert.AreNotEqual(source.vertices, made.vertices);
                UnityEngine.Object.DestroyImmediate(made);
            }
        }

        [Test]
        public void 이음매의_점은_같은_자리로_가고_결은_모양이_돈_만큼만_돈다()
        {
            foreach (string part in Heads.Concat(Hairs))
            {
                var source = Part(part).sharedMesh;
                var weld = set.BindingOf(part).weld;
                var still = Build(part, null, default);
                var made = Build(part, null, default(HeadShape).With(HeadShapeItem.HeadWidth, 100).With(HeadShapeItem.ChinLength, 100));
                Vector3[] before = source.normals, same = still.normals, after = made.normals, points = made.vertices;
                float turned = 0f;
                for (int i = 0; i < weld.Length; i++)
                {
                    Assert.Less(Vector3.Distance(points[i], points[weld[i]]) * GameMillimeters, 0.05f, part);
                    Assert.Less(Vector3.Angle(before[i], same[i]), 0.1f, part);
                    Assert.AreEqual(1f, after[i].magnitude, 1e-3f);
                    turned = Mathf.Max(turned, Vector3.Angle(before[i], after[i]));
                }
                Assert.Greater(turned, 1f, part);
                UnityEngine.Object.DestroyImmediate(still);
                UnityEngine.Object.DestroyImmediate(made);
            }
        }

        //  눈·입 그림이 늘어나 보이지 않아야 한다 — 눈가 면에서 그림의 가로 배율과 세로 배율이 같다.
        [TestCase("Head_Boy")]
        [TestCase("Head_Girl")]
        public void 얼굴형이_바뀌어도_눈과_입_그림의_가로세로_비율이_같다(string head)
        {
            var source = Part(head).sharedMesh;
            Vector3[] p0 = source.vertices;
            Vector2[] u0 = source.uv2;
            for (int i = 0; i < p0.Length; i++)
            {
                if (u0[i].x < 0f || u0[i].y < 0f) continue;
                Assert.AreEqual(p0[i].x * HeadFitMeshBuilder.FaceTexturePerUnit.x + 0.5f, u0[i].x, 2e-3f, "그림을 비춘 배율이 바뀌었다");
                Assert.AreEqual(p0[i].y * HeadFitMeshBuilder.FaceTexturePerUnit.y - 1.531f, u0[i].y, 2e-3f);
            }
            foreach (var shape in Shapes())
            {
                var made = Build(head, null, shape);
                Vector3[] p = made.vertices;
                Vector2[] u = made.uv2;
                var faces = source.GetTriangles(0);
                int seen = 0, mouths = 0;
                for (int f = 0; f < faces.Length; f += 3)
                {
                    int a = faces[f], b = faces[f + 1], c = faces[f + 2];
                    var middle = (u[a] + u[b] + u[c]) / 3f;
                    float low = Mathf.Min(u[a].y, u[b].y, u[c].y), high = Mathf.Max(u[a].y, u[b].y, u[c].y);
                    bool front = (p[a].z + p[b].z + p[c].z) / 3f > 0.03f;
                    bool eye = front && Mathf.Abs(Mathf.Abs(middle.x - 0.5f) - 0.219f) < 0.11f && low > 0.285f && middle.y < 0.563f;
                    bool mouth = front && Mathf.Abs(middle.x - 0.5f) < 0.15f && low > 0.08f && high < 0.262f;   // 입 그림의 위 끝은 0.264
                    if (mouth) mouths++;
                    if (!eye && !mouth || u0[a].x < 0f || u0[b].x < 0f || u0[c].x < 0f) continue;
                    Vector2 ab = p[b] - p[a], ac = p[c] - p[a], ub = u[b] - u[a], uc = u[c] - u[a];
                    float det = ab.x * ac.y - ab.y * ac.x;
                    if (Mathf.Abs(det) < 1e-7f) continue;
                    float wide = (ub.x * ac.y - uc.x * ab.y) / det, tall = (uc.y * ab.x - ub.y * ac.x) / det;
                    Assert.AreEqual(-1f, wide / tall, 0.03f, Say(shape));   // 가로는 거꾸로 비춘다
                    seen++;
                }
                Assert.Greater(seen, 30);
                Assert.Greater(mouths, 10);
                UnityEngine.Object.DestroyImmediate(made);
            }
        }

        [Test]
        public void 면이_뒤집히거나_크게_늘어나지_않는다()
        {
            foreach (string part in Heads.Concat(Hairs))
            {
                var source = Part(part).sharedMesh;
                var p0 = source.vertices;
                var faces = source.GetTriangles(0);
                foreach (var shape in Shapes())
                {
                    var p = HeadFitter.Fit(p0, set.BindingOf(part), set.cage, set.CageFor(shape));
                    int flipped = 0, stretched = 0, edges = 0;
                    for (int f = 0; f < faces.Length; f += 3)
                    {
                        int a = faces[f], b = faces[f + 1], c = faces[f + 2];
                        Vector3 n0 = Vector3.Cross((p0[b] - p0[a]) * 1000f, (p0[c] - p0[a]) * 1000f), n = Vector3.Cross((p[b] - p[a]) * 1000f, (p[c] - p[a]) * 1000f);
                        if (n0.magnitude > 0.5f && Vector3.Angle(n0, n) > 60f) flipped++;
                        foreach (var (i, j) in new[] { (a, b), (b, c), (c, a) })
                        {
                            float was = Vector3.Distance(p0[i], p0[j]);
                            if (was < 0.002f) continue;
                            float times = Vector3.Distance(p[i], p[j]) / was;
                            edges++;
                            if (times < 0.7f || times > 1.4f) stretched++;
                        }
                    }
                    Assert.Less(flipped / (faces.Length / 3f), 0.002f, part + " " + Say(shape));
                    Assert.Less(stretched / (float)edges, 0.005f, part + " " + Say(shape));
                }
            }
        }

        //  고글은 소년 머리카락에 맞춰 만들었다. 다른 머리카락·다른 얼굴형에서도 끈이 겉틀에서 뜨는 거리가 그대로여야 한다.
        [Test]
        public void 고글_끈은_머리카락과_얼굴형이_바뀌어도_겉에_붙어_있다()
        {
            var binding = set.BindingOf("Goggles_Boy");
            var points = Part("Goggles_Boy").sharedMesh.vertices;
            Assert.IsTrue(binding.overHair);
            Assert.Greater(binding.rigid.Count(r => r >= 1f), 1000, "알과 테");
            var strap = Enumerable.Range(0, points.Length).Where(i => binding.rigid[i] <= 0f).ToArray();
            Assert.Greater(strap.Length, 50);
            var reference = set.HairCageOf(set.referenceHair);
            foreach (string hair in Hairs)
            {
                foreach (var shape in Shapes())
                {
                    var to = set.HairCageFor(hair, shape);
                    var moved = HeadFitter.Fit(points, binding, reference, to);
                    float off = strap.Average(i => Mathf.Abs(Height(moved[i], to) - Height(points[i], reference))) * GameMillimeters;
                    Assert.Less(off, 5f, hair + " " + Say(shape));
                }
            }
        }

        private float Height(Vector3 p, Vector3[] cage)
        {
            float best = float.MaxValue, sign = 1f;
            for (int t = 0; t < set.triangles.Length; t += 3)
            {
                Vector3 a = cage[set.triangles[t]], b = cage[set.triangles[t + 1]], c = cage[set.triangles[t + 2]];
                var w = CharacterEditor.HeadFitBinder.ClosestOnTriangle(p, a, b, c, out float d);
                if (d >= best) continue;
                best = d;
                sign = Vector3.Dot(p - (a + (b - a) * w.x + (c - a) * w.y), p - new Vector3(0f, 0.325f, -0.012f)) >= 0f ? 1f : -1f;
            }
            return Mathf.Sqrt(best) * sign;
        }
    }
}
