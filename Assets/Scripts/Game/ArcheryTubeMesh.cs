using UnityEngine;

namespace LOP
{
    /// <summary>점들을 따라가는 둥근 막대 메시. 활대와 시위처럼 모양이 계속 바뀌는 것을 매번 새로 만들지 않고 점만 옮긴다.</summary>
    public sealed class ArcheryTubeMesh
    {
        private const int Sides = 7;

        public Mesh Mesh { get; }

        private readonly int count;
        private readonly Vector3[] vertices;
        private readonly Vector3[] normals;

        public ArcheryTubeMesh(string name, int pointCount)
        {
            count = pointCount;
            vertices = new Vector3[count * Sides];
            normals = new Vector3[count * Sides];
            var triangles = new int[(count - 1) * Sides * 6];
            int n = 0;
            for (int i = 0; i < count - 1; i++)
            {
                for (int s = 0; s < Sides; s++)
                {
                    int a = i * Sides + s, b = i * Sides + (s + 1) % Sides, c = a + Sides, d = b + Sides;
                    triangles[n++] = a; triangles[n++] = c; triangles[n++] = b;
                    triangles[n++] = b; triangles[n++] = c; triangles[n++] = d;
                }
            }
            Mesh = new Mesh { name = name };
            Mesh.MarkDynamic();
            Mesh.vertices = vertices;
            Mesh.triangles = triangles;
        }

        /// <summary>점과 굵기를 새로 놓는다. 점들은 모두 x = 0 평면 위에 있어야 한다(활이 그렇다).</summary>
        public void Set(Vector3[] points, float[] radii)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 along = (points[Mathf.Min(i + 1, count - 1)] - points[Mathf.Max(i - 1, 0)]).normalized;
                Vector3 side = Vector3.right;
                Vector3 up = Vector3.Cross(along, side);
                for (int s = 0; s < Sides; s++)
                {
                    float angle = s * Mathf.PI * 2f / Sides;
                    Vector3 normal = side * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                    normals[i * Sides + s] = normal;
                    vertices[i * Sides + s] = points[i] + normal * radii[i];
                }
            }
            Mesh.vertices = vertices;
            Mesh.normals = normals;
            Mesh.RecalculateBounds();
        }
    }
}
