using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace LOP.Tests
{
    /// <summary>몸에 얼굴형을 입히고 벗기는 것, 메시를 나눠 쓰는 것, 모든 조합에서 두피가 비치지 않는 것.</summary>
    public class HeadFitWearTests
    {
        private static readonly HeadShape Wide = default(HeadShape).With(HeadShapeItem.HeadWidth, 100).With(HeadShapeItem.HeadHeight, 60);
        private static readonly HeadShape Small = default(HeadShape).With(HeadShapeItem.HeadSize, -100);

        private HeadFitSet set;
        private GameObject prefab;
        private readonly List<GameObject> made = new List<GameObject>();

        [OneTimeSetUp]
        public void Load()
        {
            set = AssetDatabase.LoadAssetAtPath<HeadFitSet>(HeadFitSet.Address);
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Chibi/Chibi.prefab");
        }

        [TearDown]
        public void Clean()
        {
            foreach (var go in made) if (go != null) Remove(go);
            made.Clear();
            Assert.AreEqual(0, HeadFitMeshCache.Shared.Count, "다 사라졌는데 메시가 남았다");
        }

        private GameObject Body()
        {
            var go = UnityEngine.Object.Instantiate(prefab);
            made.Add(go);
            return go;
        }

        //  편집 모드에서는 OnDestroy가 불리지 않는다 — 게임에서 사라질 때와 같게 직접 부른다.
        private static void Remove(GameObject go)
        {
            foreach (var fit in go.GetComponentsInChildren<ChibiHeadFit>(true)) Call(fit, "OnDestroy");
            UnityEngine.Object.DestroyImmediate(go);
        }

        private static void Call(ChibiHeadFit fit, string method)
            => typeof(ChibiHeadFit).GetMethod(method, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(fit, null);

        private static SkinnedMeshRenderer Part(GameObject go, string name) => go.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == name);

        [Test]
        public void 기본_얼굴형이면_원본_메시와_자리를_그대로_쓴다()
        {
            var body = Body();
            ChibiHeadFit.Apply(body, default);
            Assert.IsNull(body.GetComponent<ChibiHeadFit>(), "맞출 것이 없으면 아무것도 붙이지 않는다");
            ChibiHeadFit.Apply(body, Wide, set);
            Assert.AreNotSame(Part(prefab, "Head_Boy").sharedMesh, Part(body, "Head_Boy").sharedMesh);
            ChibiHeadFit.Apply(body, default, set);
            foreach (var r in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true)) Assert.AreSame(r.sharedMesh, Part(body, r.name).sharedMesh, r.name);
            foreach (var spot in set.spots)
            {
                var now = ChibiLookApplier.FindHead(body).Find(spot.name);
                Assert.Less(Vector3.Distance(ChibiLookApplier.FindHead(prefab).Find(spot.name).localPosition, now.localPosition), 1e-5f, spot.name);
            }
        }

        [Test]
        public void 같은_얼굴형은_메시를_나눠_쓰고_마지막_사람이_사라질_때_지운다()
        {
            GameObject a = Body(), b = Body(), c = Body();
            ChibiHeadFit.Apply(a, Wide, set);
            ChibiHeadFit.Apply(b, Wide, set);
            ChibiHeadFit.Apply(c, Small, set);
            var mesh = Part(a, "Head_Boy").sharedMesh;
            Assert.AreSame(mesh, Part(b, "Head_Boy").sharedMesh);
            Assert.AreNotSame(mesh, Part(c, "Head_Boy").sharedMesh);
            Assert.AreEqual(6, HeadFitMeshCache.Shared.Count, "머리·머리카락·고글 × 얼굴형 둘");
            Remove(a);
            Assert.IsTrue(mesh != null, "남은 사람이 쓰고 있다");
            ChibiHeadFit.Apply(b, Small, set);
            Assert.IsTrue(mesh == null, "아무도 안 쓴다");
            Assert.AreEqual(3, HeadFitMeshCache.Shared.Count);
        }

        [Test]
        public void 얼굴형을_여러_번_바꿔도_처음과_같다()
        {
            var body = Body();
            ChibiHeadFit.Apply(body, Wide, set);
            var first = Part(body, "Hair_Boy").sharedMesh.vertices;
            var spot = ChibiLookApplier.FindHead(body).Find(ChibiHeadSpots.HatAnchorName);
            var at = spot.localPosition;
            for (int i = 0; i < 3; i++)
            {
                ChibiHeadFit.Apply(body, Small, set);
                ChibiHeadFit.Apply(body, Wide, set);
            }
            CollectionAssert.AreEqual(first, Part(body, "Hair_Boy").sharedMesh.vertices);
            Assert.AreEqual(at, spot.localPosition);
        }

        [Test]
        public void 캐릭터를_바꿔_입고_다시_부르면_새_부위가_맞춰지고_벗은_부위는_원본이다()
        {
            var body = Body();
            ChibiHeadFit.Apply(body, Wide, set);
            ChibiBodyStyles.Apply(body, ChibiBodyStyle.Girl);
            ChibiHeadFit.Apply(body, Wide, set);
            Assert.AreNotSame(Part(prefab, "Hair_Girl").sharedMesh, Part(body, "Hair_Girl").sharedMesh);
            Assert.AreSame(Part(prefab, "Hair_Boy").sharedMesh, Part(body, "Hair_Boy").sharedMesh);
            Assert.AreEqual(2, HeadFitMeshCache.Shared.Count);
        }

        //  고글은 소년 머리카락에 맞춰 만들었다 — 기본 얼굴형이라도 다른 머리카락 위에서는 맞춰야 한다.
        [Test]
        public void 기본_얼굴형이라도_고글_밑_머리카락이_다르면_맞춘다()
        {
            var body = Body();
            Assert.IsFalse(ChibiHeadFit.NeedsFit(body, default), "만든 그대로의 짝");
            Part(body, "Hair_Boy").gameObject.SetActive(false);
            Part(body, "Hair_Girl").gameObject.SetActive(true);
            Assert.IsTrue(ChibiHeadFit.NeedsFit(body, default));
            ChibiHeadFit.Apply(body, default, set);
            Assert.AreNotSame(Part(prefab, "Goggles_Boy").sharedMesh, Part(body, "Goggles_Boy").sharedMesh);
            Assert.AreSame(Part(prefab, "Hair_Girl").sharedMesh, Part(body, "Hair_Girl").sharedMesh);
            Part(body, "Goggles_Boy").gameObject.SetActive(false);
            Assert.IsFalse(ChibiHeadFit.NeedsFit(body, default));
            Assert.IsTrue(ChibiHeadFit.NeedsFit(body, Small));
        }

        //  자료는 늦게 온다 — 이미 얹은 모자도 정수리를 따라가야 한다.
        [Test]
        public void 이미_얹은_모자가_정수리를_따라간다()
        {
            var body = Body();
            var head = ChibiLookApplier.FindHead(body);
            var spot = head.Find(ChibiHeadSpots.HatAnchorName);
            var hat = new GameObject(ChibiLookApplier.HatChildName).transform;
            hat.SetParent(head, false);
            hat.localPosition = spot.localPosition + new Vector3(0f, 0.03f, 0f);
            Vector3 gap = hat.localPosition - spot.localPosition, before = hat.localPosition;
            ChibiHeadFit.Apply(body, default(HeadShape).With(HeadShapeItem.HeadHeight, 100), set);
            Assert.Greater(Vector3.Distance(before, hat.localPosition), 1e-4f);
            Assert.Less(Vector3.Distance(gap, hat.localPosition - spot.localPosition), 1e-6f);
            ChibiHeadFit.Apply(body, default, set);
            Assert.Less(Vector3.Distance(before, hat.localPosition), 1e-5f);
        }

        //  다시 입히면 켜지는 부위가 바뀐다. 입히기가 얼굴형 맞추기를 부르지 않으면 새 머리카락은 원본인데 흔들림 뼈만 옮겨져 있다.
        [Test]
        public void 입히기가_얼굴형도_다시_맞춘다()
        {
            var body = Body();
            ChibiHeadFit.Apply(body, Wide, set);
            ChibiDresser.Dress(body, null, null, null, null);
            Assert.AreEqual(default(HeadShape), body.GetComponent<ChibiHeadFit>().Shape, "얼굴형을 안 고른 룩은 기본 얼굴이다");
            Assert.AreSame(Part(prefab, "Head_Boy").sharedMesh, Part(body, "Head_Boy").sharedMesh);
        }

        //  묶은 자료가 메시와 어긋난 채 나가도 몸은 기본 얼굴로 온전히 보여야 하고, 잡았던 메시는 놓아야 한다.
        [Test]
        public void 묶은_자료가_안_맞으면_기본_얼굴로_둔다()
        {
            var body = Body();
            ChibiHeadFit.Apply(body, Wide, set);
            var broken = UnityEngine.Object.Instantiate(set);
            broken.BindingOf("Hair_Boy").fingerprint++;
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Hair_Boy"));
            ChibiHeadFit.Apply(body, Small, broken);
            foreach (var r in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true)) Assert.AreSame(r.sharedMesh, Part(body, r.name).sharedMesh, r.name);
            Assert.AreEqual(0, HeadFitMeshCache.Shared.Count);
            UnityEngine.Object.DestroyImmediate(broken);
        }

        //  에셋 묶음이 먼저 내려가 원본 메시가 사라진 뒤에 놓아도 만든 메시가 지워져야 한다.
        [Test]
        public void 원본_메시가_먼저_사라져도_나눠_쓴_메시를_지운다()
        {
            var cache = new HeadFitMeshCache();
            var source = new Mesh();
            var key = new HeadFitMeshCache.Key(source, null, Wide);
            var built = cache.Acquire(key, () => new Mesh());
            UnityEngine.Object.DestroyImmediate(source);
            cache.Release(key);
            Assert.AreEqual(0, cache.Count);
            Assert.IsTrue(built == null);
        }

        //  한계 돌파 연출은 몸을 통째로 복제한다 — 본인이 먼저 사라져도 복제본의 머리가 남아야 한다.
        [Test]
        public void 몸을_복제해도_복제본이_제_메시를_지닌다()
        {
            var body = Body();
            ChibiHeadFit.Apply(body, Wide, set);
            var want = Part(body, "Head_Boy").sharedMesh.vertices;
            var copy = UnityEngine.Object.Instantiate(body);
            made.Add(copy);
            Remove(body);   // 복제본은 꺼진 채 만들어 나중에 켠다 — 본인이 먼저 사라진 뒤에야 Awake가 불릴 수 있다
            Call(copy.GetComponent<ChibiHeadFit>(), "Awake");
            Assert.IsTrue(Part(copy, "Head_Boy").sharedMesh != null);
            CollectionAssert.AreEqual(want, Part(copy, "Head_Boy").sharedMesh.vertices);
            Assert.AreEqual(Wide, copy.GetComponent<ChibiHeadFit>().Shape);
        }

        //  흔들림 뼈와 메시가 기억하는 뼈 자리가 함께 옮겨져야 기본 자세 그림이 계산한 모양과 같다.
        [TestCase(ChibiBodyStyle.Boy)]
        [TestCase(ChibiBodyStyle.Girl)]
        public void 기본_자세로_그린_머리카락이_계산한_모양과_같다(ChibiBodyStyle style)
        {
            var body = Body();
            ChibiBodyStyles.Apply(body, style);
            ChibiHeadFit.Apply(body, Wide, set);
            var hair = Part(body, "Hair" + ChibiBodyStyles.SuffixOf(style));
            var head = Array.FindIndex(hair.bones, b => b.name == "Head");
            var toModel = hair.bones[head].localToWorldMatrix * hair.sharedMesh.bindposes[head];
            var drawn = new Mesh();
            hair.BakeMesh(drawn, true);
            Vector3[] want = hair.sharedMesh.vertices, got = drawn.vertices;
            UnityEngine.Object.DestroyImmediate(drawn);
            Assert.Greater(hair.sharedMesh.boneWeights.Count(w => w.boneIndex0 != head), 50, "흔들리는 점이 있다");
            for (int i = 0; i < want.Length; i++)
            {
                Assert.Less(Vector3.Distance(toModel.MultiplyPoint3x4(want[i]), hair.transform.TransformPoint(got[i])), 0.0005f);
            }
        }

        private static string[] HeadNames => HeadFitSetTests.Parts("Head_");
        private static string[] HairNames => HeadFitSetTests.Parts("Hair_");

        //  원래 머리카락에 깊이 가려진 두피가 얼굴형을 바꿨다고 드러나면 안 된다 — 여러 방향에서 그려서 센다.
        [Test]
        public void 어느_머리와_머리카락과_얼굴형이든_가려진_두피가_비치지_않는다([ValueSource(nameof(HeadNames))] string head, [ValueSource(nameof(HairNames))] string hair)
        {
            Mesh headMesh = Part(prefab, head).sharedMesh, hairMesh = Part(prefab, hair).sharedMesh;
            Vector3[] h = headMesh.vertices, r = hairMesh.vertices;
            int[] hf = headMesh.GetTriangles(0), rf = hairMesh.GetTriangles(0);
            var buried = Buried(hf, set.BindingOf(headMesh.name).weld, Seen(h, hf, r, rf));
            Assert.Greater(buried.Count(b => b), 500);

            foreach (var shape in AllShapes())
            {
                var cage = set.CageFor(shape);
                var h2 = HeadFitter.Fit(h, set.BindingOf(headMesh.name), set.cage, cage);
                var r2 = HeadFitter.Fit(r, set.BindingOf(hairMesh.name), set.cage, cage);
                Assert.Less(Share(Seen(h2, hf, r2, rf), buried), 0.0005f, shape[HeadShapeItem.HeadSize] + " " + shape.GetHashCode());
            }

            //  거꾸로: 머리만 키우고 머리카락을 그대로 두면 이 검사가 알아챈다.
            var big = HeadFitter.Fit(h, set.BindingOf(headMesh.name), set.cage, set.CageFor(default(HeadShape).With(HeadShapeItem.HeadSize, 100).With(HeadShapeItem.HeadWidth, 100)));
            Assert.Greater(Share(Seen(big, hf, r, rf), buried), 0.001f, "검사가 아무것도 못 본다");
        }

        private static IEnumerable<HeadShape> AllShapes()
        {
            foreach (HeadShapeItem item in Enum.GetValues(typeof(HeadShapeItem)))
            {
                yield return default(HeadShape).With(item, 100);
                yield return default(HeadShape).With(item, -100);
            }
            var random = new System.Random(11);
            for (int n = 0; n < 5; n++)
            {
                var shape = default(HeadShape);
                foreach (HeadShapeItem item in Enum.GetValues(typeof(HeadShapeItem))) shape = shape.With(item, random.Next(-60, 61));
                yield return shape;
            }
        }

        private static float Share(int[] seen, bool[] buried)
            => Enumerable.Range(0, buried.Length).Where(f => buried[f]).Sum(f => seen[f]) / (float)seen.Sum();

        //  둘레 면까지 한 번도 안 보인 면만 "깊이 가려졌다"고 본다 — 가장자리는 조금만 움직여도 보였다 안 보였다 한다.
        private static bool[] Buried(int[] faces, ushort[] weld, int[] seen)
        {
            var open = new HashSet<int>();
            for (int f = 0; f < seen.Length - 1; f++) if (seen[f] > 0) for (int k = 0; k < 3; k++) open.Add(weld[faces[f * 3 + k]]);
            return Enumerable.Range(0, seen.Length - 1).Select(f => !Enumerable.Range(0, 3).Any(k => open.Contains(weld[faces[f * 3 + k]]))).ToArray();
        }

        /// <summary>열여섯 방향에서 그렸을 때 머리의 면마다 보인 칸 수. 마지막 칸은 머리카락 전체다.</summary>
        private static int[] Seen(Vector3[] head, int[] headFaces, Vector3[] hair, int[] hairFaces)
        {
            const int Ways = 16, Size = 96;
            const float Span = 0.34f;
            var count = new int[headFaces.Length / 3 + 1];
            var depth = new float[Size * Size];
            var owner = new int[Size * Size];
            for (int w = 0; w < Ways; w++)
            {
                float up = 1f - 1.5f * (w + 0.5f) / Ways, around = w * 2.39996f, flat = Mathf.Sqrt(1f - up * up);
                var turn = Quaternion.Inverse(Quaternion.LookRotation(-new Vector3(Mathf.Cos(around) * flat, up, Mathf.Sin(around) * flat), Mathf.Abs(up) > 0.9f ? Vector3.forward : Vector3.up));
                Array.Fill(depth, float.MaxValue);
                Array.Fill(owner, -1);
                Draw(head, headFaces, f => f);
                Draw(hair, hairFaces, _ => count.Length - 1);
                foreach (int o in owner) if (o >= 0) count[o]++;

                void Draw(Vector3[] points, int[] faces, Func<int, int> name)
                {
                    var p = new Vector3[points.Length];
                    for (int i = 0; i < p.Length; i++)
                    {
                        var v = turn * (points[i] - new Vector3(0f, 0.345f, -0.03f));
                        p[i] = new Vector3((v.x / Span + 0.5f) * Size, (v.y / Span + 0.5f) * Size, v.z);
                    }
                    for (int f = 0; f < faces.Length; f += 3)
                    {
                        Vector3 a = p[faces[f]], b = p[faces[f + 1]], c = p[faces[f + 2]];
                        float area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                        if (area == 0f) continue;
                        int x0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(a.x, b.x, c.x))), x1 = Mathf.Min(Size - 1, Mathf.FloorToInt(Mathf.Max(a.x, b.x, c.x)));
                        int y0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(a.y, b.y, c.y))), y1 = Mathf.Min(Size - 1, Mathf.FloorToInt(Mathf.Max(a.y, b.y, c.y)));
                        for (int y = y0; y <= y1; y++)
                        {
                            for (int x = x0; x <= x1; x++)
                            {
                                float u = ((x - a.x) * (c.y - a.y) - (y - a.y) * (c.x - a.x)) / area, v = ((b.x - a.x) * (y - a.y) - (b.y - a.y) * (x - a.x)) / area;
                                if (u < 0f || v < 0f || u + v > 1f) continue;
                                float z = a.z + (b.z - a.z) * u + (c.z - a.z) * v;
                                int at = y * Size + x;
                                if (z >= depth[at]) continue;
                                depth[at] = z;
                                owner[at] = name(f / 3);
                            }
                        }
                    }
                }
            }
            return count;
        }
    }
}
