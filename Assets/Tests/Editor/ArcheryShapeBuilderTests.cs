using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ArcheryShapeBuilderTests
    {
        //  면이 뒤집히면 화면에 안쪽만 보인다 — 모든 면이 바깥(법선 쪽)을 보는지 잰다.
        private static void AssertFacesOutward(Mesh mesh)
        {
            var v = mesh.vertices; var n = mesh.normals; var t = mesh.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 face = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                if (face.sqrMagnitude < 1e-10f) { continue; }   // 꼭대기의 납작한 면
                Assert.Greater(Vector3.Dot(face, n[t[i]] + n[t[i + 1]] + n[t[i + 2]]), 0f, $"{mesh.name} {i / 3}번 면");
            }
        }

        [Test]
        public void 모든_도형의_면이_바깥을_본다()
        {
            foreach (ArcheryShape shape in System.Enum.GetValues(typeof(ArcheryShape)))
            {
                AssertFacesOutward(new ArcheryShapeBuilder().Add(shape, Color.red, Vector3.one, new Vector3(2f, 1f, 3f), Quaternion.Euler(20f, 30f, 40f)).Bake(shape.ToString()));
            }
            AssertFacesOutward(ArcheryShapeBuilder.Torus(1f, 0.3f, 16, 8));
            AssertFacesOutward(ArcheryShapeBuilder.Taper(1f, 2f, 1f, 12));
            AssertFacesOutward(ArcheryShapeBuilder.Disc(16));
        }

        [Test]
        public void 같은_색은_한_부분으로_모이고_먹선은_안쪽을_본다()
        {
            var builder = new ArcheryShapeBuilder()
                .Lined(ArcheryShape.Box, Color.red, Vector3.zero, Vector3.one, 0.1f)
                .Add(ArcheryShape.Ball, Color.red, Vector3.up, Vector3.one);
            var mesh = builder.Bake("t");
            Assert.AreEqual(2, mesh.subMeshCount);
            CollectionAssert.AreEqual(new[] { Color.red, ArcheryShapeBuilder.Ink }, builder.Colors);
            var ink = mesh.GetTriangles(1);
            var v = mesh.vertices;
            Vector3 face = Vector3.Cross(v[ink[1]] - v[ink[0]], v[ink[2]] - v[ink[0]]);
            Assert.Less(Vector3.Dot(face, v[ink[0]]), 0f);
            Assert.AreEqual(0.55f, mesh.GetSubMesh(1).bounds.max.x, 1e-4f);
        }
    }
}
