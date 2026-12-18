using System.Collections.Generic;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>
    /// 옆에서 본(xy 평면, z 무시) 실루엣을 메시 삼각형으로 칠해 판정 원과 비교한다 — 렌더링 없이, 결정적으로.
    /// </summary>
    public static class MountSilhouette
    {
        private const float Cell = 0.004f;
        private const float Half = 0.75f;

        /// <param name="holeFraction">원 안 칸 중 아무 삼각형도 덮지 않은 칸의 비율.</param>
        /// <param name="maxRadius">원 중심에서 가장 먼 꼭짓점까지(xy).</param>
        public static void Measure(IEnumerable<GameObject> roots, Vector3 center, float radius, out float holeFraction, out float maxRadius)
        {
            int n = Mathf.CeilToInt(Half * 2f / Cell);
            var filled = new bool[n, n];
            maxRadius = 0f;
            foreach (var root in roots)
            {
                foreach (var r in root.GetComponentsInChildren<Renderer>())
                {
                    if (r.enabled == false) continue;
                    Mesh mesh;
                    Vector3[] world;
                    if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null)
                    {
                        mesh = smr.sharedMesh;
                        world = Skin(smr);
                    }
                    else if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null)
                    {
                        mesh = mf.sharedMesh;
                        var m = r.transform.localToWorldMatrix;
                        var verts = mesh.vertices;
                        world = new Vector3[verts.Length];
                        for (int i = 0; i < verts.Length; i++) world[i] = m.MultiplyPoint3x4(verts[i]);
                    }
                    else
                    {
                        continue;
                    }
                    var p = new Vector2[world.Length];
                    for (int i = 0; i < world.Length; i++)
                    {
                        var w = world[i] - center;
                        p[i] = new Vector2(w.x, w.y);
                        maxRadius = Mathf.Max(maxRadius, p[i].magnitude);
                    }
                    var tris = mesh.triangles;
                    for (int t = 0; t < tris.Length; t += 3)
                    {
                        Fill(filled, n, p[tris[t]], p[tris[t + 1]], p[tris[t + 2]]);
                    }
                }
            }

            int inside = 0, holes = 0;
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++)
                {
                    var c = CellCenter(i, j);
                    if (c.magnitude > radius) continue;
                    inside++;
                    if (filled[i, j] == false) holes++;
                }
            }
            holeFraction = inside > 0 ? (float)holes / inside : 1f;
        }

        /// <summary>렌더러 꼭짓점 중 카메라(−z)에 가장 가까운 z.</summary>
        public static float NearestZ(IEnumerable<GameObject> roots)
        {
            float z = float.MaxValue;
            foreach (var root in roots)
            {
                foreach (var r in root.GetComponentsInChildren<Renderer>())
                {
                    if (r.enabled == false) continue;
                    Vector3[] world;
                    if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null) world = Skin(smr);
                    else if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null)
                    {
                        var verts = mf.sharedMesh.vertices;
                        world = new Vector3[verts.Length];
                        for (int i = 0; i < verts.Length; i++) world[i] = r.transform.localToWorldMatrix.MultiplyPoint3x4(verts[i]);
                    }
                    else continue;
                    foreach (var w in world) z = Mathf.Min(z, w.z);
                }
            }
            return z;
        }

        /// <summary>렌더러 꼭짓점 중 가장 높은 y.</summary>
        public static float HighestY(IEnumerable<GameObject> roots) => HighestPoint(roots).y;

        /// <summary>렌더러 꼭짓점 중 가장 높은 점.</summary>
        public static Vector3 HighestPoint(IEnumerable<GameObject> roots)
        {
            var top = new Vector3(0f, float.MinValue, 0f);
            foreach (var root in roots)
            {
                foreach (var r in root.GetComponentsInChildren<Renderer>())
                {
                    if (r.enabled == false) continue;
                    Vector3[] world;
                    if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null) world = Skin(smr);
                    else if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null)
                    {
                        var verts = mf.sharedMesh.vertices;
                        world = new Vector3[verts.Length];
                        for (int i = 0; i < verts.Length; i++) world[i] = r.transform.localToWorldMatrix.MultiplyPoint3x4(verts[i]);
                    }
                    else continue;
                    foreach (var w in world) if (w.y > top.y) top = w;
                }
            }
            return top;
        }

        // 뼈 행렬로 꼭짓점의 월드 자리를 직접 구한다. BakeMesh의 배율 처리는 렌더러 배율이 어디서 오느냐에 따라 달라 믿기 어렵다.
        private static Vector3[] Skin(SkinnedMeshRenderer smr)
        {
            var mesh = smr.sharedMesh;
            var verts = mesh.vertices;
            var bones = smr.bones;
            var bind = mesh.bindposes;
            var weights = mesh.boneWeights;
            var world = new Vector3[verts.Length];
            if (bones.Length == 0 || weights.Length != verts.Length)
            {
                var m = smr.transform.localToWorldMatrix;
                for (int i = 0; i < verts.Length; i++) world[i] = m.MultiplyPoint3x4(verts[i]);
                return world;
            }
            var mats = new Matrix4x4[bones.Length];
            for (int b = 0; b < bones.Length; b++) mats[b] = bones[b] != null ? bones[b].localToWorldMatrix * bind[b] : Matrix4x4.zero;
            for (int i = 0; i < verts.Length; i++)
            {
                var bw = weights[i];
                var v = verts[i];
                world[i] = mats[bw.boneIndex0].MultiplyPoint3x4(v) * bw.weight0 + mats[bw.boneIndex1].MultiplyPoint3x4(v) * bw.weight1
                         + mats[bw.boneIndex2].MultiplyPoint3x4(v) * bw.weight2 + mats[bw.boneIndex3].MultiplyPoint3x4(v) * bw.weight3;
            }
            return world;
        }

        private static Vector2 CellCenter(int i, int j) => new Vector2(-Half + (i + 0.5f) * Cell, -Half + (j + 0.5f) * Cell);

        private static void Fill(bool[,] filled, int n, Vector2 a, Vector2 b, Vector2 c)
        {
            int i0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) + Half) / Cell));
            int i1 = Mathf.Min(n - 1, Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) + Half) / Cell));
            int j0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.y, Mathf.Min(b.y, c.y)) + Half) / Cell));
            int j1 = Mathf.Min(n - 1, Mathf.FloorToInt((Mathf.Max(a.y, Mathf.Max(b.y, c.y)) + Half) / Cell));
            float area = Cross(b - a, c - a);
            if (Mathf.Abs(area) < 1e-12f) return;
            for (int i = i0; i <= i1; i++)
            {
                for (int j = j0; j <= j1; j++)
                {
                    if (filled[i, j]) continue;
                    var q = CellCenter(i, j);
                    float w0 = Cross(b - a, q - a), w1 = Cross(c - b, q - b), w2 = Cross(a - c, q - c);
                    if ((w0 >= 0 && w1 >= 0 && w2 >= 0) || (w0 <= 0 && w1 <= 0 && w2 <= 0)) filled[i, j] = true;
                }
            }
        }

        private static float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;
    }
}
