using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>벽 허물기 FBX 모델 로더 — 크기·이름·재질 약속.</summary>
    public class BrickWallModelsTests
    {
        private static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        private static Transform Find(GameObject go, string name)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        [Test]
        public void 메시가_모두_있다()
        {
            for (int i = 0; i < BrickWallModels.BrickVariants; i++) Assert.NotNull(BrickWallModels.Brick(i), "Brick" + i);
            for (int i = 0; i < BrickWallModels.ChunkVariants; i++) Assert.NotNull(BrickWallModels.Chunk(i), "Chunk" + i);
            for (int i = 0; i < BrickWallModels.ShardVariants; i++) Assert.NotNull(BrickWallModels.Shard(i), "Shard" + i);
        }

        [Test]
        public void 벽돌_크기는_약속대로()
        {
            for (int i = 0; i < BrickWallModels.BrickVariants; i++)
            {
                var s = BrickWallModels.Brick(i).bounds.size;
                Assert.AreEqual(1.2f, s.x, 0.01f); Assert.AreEqual(0.45f, s.y, 0.01f); Assert.AreEqual(0.6f, s.z, 0.01f);
            }
        }

        [Test]
        public void 받침대_윗면은_1_6이고_Trim과_삼각형_상한을_지킨다()
        {
            var go = Object.Instantiate(BrickWallModels.Pedestal);
            try
            {
                var b = Bounds(go);
                Assert.AreEqual(1.6f, b.max.y - go.transform.position.y, 0.01f);
                Assert.GreaterOrEqual(b.min.y - go.transform.position.y, -0.01f);
                var trim = Find(go, "Trim");
                Assert.NotNull(trim);
                Assert.NotNull(trim.GetComponent<Renderer>());
                int tris = 0;
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>()) tris += mf.sharedMesh.triangles.Length / 3;
                foreach (var sm in go.GetComponentsInChildren<SkinnedMeshRenderer>()) tris += sm.sharedMesh.triangles.Length / 3;
                Assert.LessOrEqual(tris, 1500);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void 망치_부품과_자세()
        {
            var go = Object.Instantiate(BrickWallModels.Hammer);
            try
            {
                Assert.AreEqual(Quaternion.identity, go.transform.localRotation);
                var head = Find(go, "Head");
                Assert.NotNull(head);
                Assert.AreEqual(0f, head.localPosition.x, 0.001f);
                Assert.AreEqual(0.95f, head.localPosition.y, 0.001f);
                Assert.AreEqual(0f, head.localPosition.z, 0.001f);
                Assert.NotNull(Find(go, "Grip")?.GetComponent<Renderer>());
                Assert.NotNull(Find(go, "HeadBand")?.GetComponent<Renderer>());
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void 모든_렌더러_재질은_셋_중_하나()
        {
            foreach (var prefab in new[] { BrickWallModels.Pedestal, BrickWallModels.Hammer })
                foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.sharedMaterials)
                        Assert.That(m == BrickWallModels.Prop || m == BrickWallModels.PropTint || m == BrickWallModels.PropIron,
                            r.name + " 재질 " + (m ? m.name : "null"));
        }

        [Test]
        public void 메시를_하나라도_못_읽으면_캐시하지_않고_다음에_다시_읽는다()
        {
            Mesh[] cache = null;
            var good = new Mesh();
            try
            {
                int calls = 0;
                Mesh Load(int i) { calls++; return i == 1 && calls <= 3 ? null : good; }
                Assert.IsNull(BrickWallModels.Pick(ref cache, 3, 1, Load), "첫 호출: 1번을 못 읽음");
                Assert.IsNull(cache, "실패는 캐시하지 않는다");
                Assert.AreSame(good, BrickWallModels.Pick(ref cache, 3, 1, Load), "다음 호출에 다시 읽어 성공");
                Assert.IsNotNull(cache);
                Assert.AreSame(good, BrickWallModels.Pick(ref cache, 3, int.MinValue, Load), "int.MinValue도 넘치지 않는다");
            }
            finally
            {
                Object.DestroyImmediate(good);
            }
        }
    }
}
