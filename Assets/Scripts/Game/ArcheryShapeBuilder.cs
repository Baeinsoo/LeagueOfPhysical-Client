using System;
using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    public enum ArcheryShape { Box, Ball, Drum, Cone }

    /// <summary>
    /// 상자·공·원통·원뿔을 색별로 모아 메시 하나로 굽는다 — 도형 수백 개를 따로 두면 폰에서 그리는 횟수가 그만큼 는다.
    /// 상자는 한 변이 1, 나머지는 반지름과 높이가 1인 도형이라 크기를 그대로 곱하면 된다.
    /// </summary>
    public sealed class ArcheryShapeBuilder
    {
        /// <summary>도형 둘레의 먹선 색.</summary>
        public static readonly Color Ink = Hex("#1B2A4E");

        private sealed class Part
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Vector2> Uvs = new List<Vector2>();
            public readonly List<int> Triangles = new List<int>();
        }

        private readonly Dictionary<Color, Part> parts = new Dictionary<Color, Part>();
        private readonly List<Color> order = new List<Color>();

        public IReadOnlyList<Color> Colors => order;

        public ArcheryShapeBuilder Add(ArcheryShape shape, Color color, Vector3 at, Vector3 size, Quaternion? turn = null)
            => Add(MeshOf(shape), color, at, size, turn);

        public ArcheryShapeBuilder Add(Mesh mesh, Color color, Vector3 at, Vector3 size, Quaternion? turn = null)
        {
            Append(mesh, color, Matrix4x4.TRS(at, turn ?? Quaternion.identity, size), flip: false);
            return this;
        }

        /// <summary>도형에 굵기 <paramref name="line"/>의 먹선을 두른다 — 조금 큰 같은 도형을 뒤집어 겹친다.</summary>
        public ArcheryShapeBuilder Lined(ArcheryShape shape, Color color, Vector3 at, Vector3 size, float line, Quaternion? turn = null)
            => Lined(MeshOf(shape), color, at, size, line, turn);

        public ArcheryShapeBuilder Lined(Mesh mesh, Color color, Vector3 at, Vector3 size, float line, Quaternion? turn = null)
        {
            Add(mesh, color, at, size, turn);
            Append(mesh, Ink, Matrix4x4.TRS(at, turn ?? Quaternion.identity, size + Vector3.one * line), flip: true);
            return this;
        }

        private void Append(Mesh mesh, Color color, Matrix4x4 place, bool flip)
        {
            if (parts.TryGetValue(color, out var part) == false)
            {
                parts[color] = part = new Part();
                order.Add(color);
            }
            int first = part.Vertices.Count;
            var turn = place.inverse.transpose;
            foreach (var v in mesh.vertices) { part.Vertices.Add(place.MultiplyPoint3x4(v)); }
            foreach (var n in mesh.normals) { part.Normals.Add((flip ? -1f : 1f) * turn.MultiplyVector(n).normalized); }
            var uv = mesh.uv;
            for (int i = 0; i < mesh.vertexCount; i++) { part.Uvs.Add(i < uv.Length ? uv[i] : Vector2.zero); }
            var triangles = mesh.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                part.Triangles.Add(first + triangles[i]);
                part.Triangles.Add(first + triangles[flip ? i + 2 : i + 1]);
                part.Triangles.Add(first + triangles[flip ? i + 1 : i + 2]);
            }
        }

        /// <summary>색마다 부분 하나인 메시. 재질은 <see cref="Colors"/> 순서로 끼운다.</summary>
        public Mesh Bake(string name)
        {
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            foreach (var color in order)
            {
                vertices.AddRange(parts[color].Vertices);
                normals.AddRange(parts[color].Normals);
                uvs.AddRange(parts[color].Uvs);
            }
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = order.Count;
            int from = 0;
            for (int i = 0; i < order.Count; i++)
            {
                var part = parts[order[i]];
                mesh.SetTriangles(part.Triangles, i, true, from);
                from += part.Vertices.Count;
            }
            mesh.RecalculateBounds();
            return mesh;
        }

        public static GameObject Place(string name, Transform parent, Mesh mesh, params Material[] materials)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var color);
            return color;
        }

        //  밑도형은 게임 내내 다시 쓰는 작은 메시 몇 장이다.
        private static readonly Dictionary<ArcheryShape, Mesh> shapes = new Dictionary<ArcheryShape, Mesh>();

        private static Mesh MeshOf(ArcheryShape shape)
        {
            if (shapes.TryGetValue(shape, out var mesh) == false || mesh == null)
            {
                shapes[shape] = mesh = shape switch
                {
                    ArcheryShape.Box => Box(),
                    ArcheryShape.Ball => Ball(24, 14),
                    ArcheryShape.Drum => Taper(1f, 1f, 1f, 40),
                    _ => Taper(0f, 1f, 1f, 20),
                };
                mesh.hideFlags = HideFlags.HideAndDontSave;
            }
            return mesh;
        }

        private static Mesh Box()
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            foreach (var n in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
            {
                Vector3 u = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.Cross(Vector3.up, n);
                Vector3 v = Vector3.Cross(n, u);
                int first = vertices.Count;
                foreach (var c in new[] { new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, 1), new Vector2(1, -1) })
                {
                    vertices.Add((n + u * c.x + v * c.y) * 0.5f);
                    normals.Add(n);
                    uvs.Add(c * 0.5f + Vector2.one * 0.5f);
                }
                triangles.AddRange(new[] { first, first + 2, first + 1, first, first + 3, first + 2 });
            }
            return Finish("Box", vertices, normals, uvs, triangles);
        }

        private static Mesh Ball(int around, int down)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            for (int j = 0; j <= down; j++)
            {
                float polar = Mathf.PI * j / down;
                for (int i = 0; i <= around; i++)
                {
                    float turn = Mathf.PI * 2f * i / around;
                    vertices.Add(new Vector3(Mathf.Sin(polar) * Mathf.Cos(turn), Mathf.Cos(polar), Mathf.Sin(polar) * Mathf.Sin(turn)));
                    uvs.Add(new Vector2((float)i / around, 1f - (float)j / down));
                }
            }
            Grid(triangles, around, down);
            return Finish("Ball", vertices, new List<Vector3>(vertices), uvs, triangles);
        }

        /// <summary>위아래 반지름이 다른 원통. 위가 0이면 원뿔.</summary>
        public static Mesh Taper(float top, float bottom, float height, int around)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            for (int j = 0; j <= 1; j++)
            {
                float radius = j == 0 ? top : bottom;
                for (int i = 0; i <= around; i++)
                {
                    float turn = Mathf.PI * 2f * i / around;
                    var side = new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn));
                    vertices.Add(side * radius + Vector3.up * (j == 0 ? height * 0.5f : -height * 0.5f));
                    normals.Add((side * height + Vector3.up * (bottom - top)).normalized);
                    uvs.Add(new Vector2((float)i / around, 1f - j));
                }
            }
            Grid(triangles, around, 1);
            foreach (float side in new[] { 1f, -1f })
            {
                float radius = side > 0f ? top : bottom;
                if (radius <= 0f) { continue; }
                int center = vertices.Count;
                vertices.Add(Vector3.up * (side * height * 0.5f));
                normals.Add(Vector3.up * side);
                uvs.Add(Vector2.one * 0.5f);
                for (int i = 0; i <= around; i++)
                {
                    float turn = Mathf.PI * 2f * i / around;
                    vertices.Add(new Vector3(Mathf.Cos(turn) * radius, side * height * 0.5f, Mathf.Sin(turn) * radius));
                    normals.Add(Vector3.up * side);
                    uvs.Add(new Vector2(Mathf.Cos(turn), Mathf.Sin(turn)) * 0.5f + Vector2.one * 0.5f);
                }
                for (int i = 0; i < around; i++)
                {
                    int a = center + 1 + i, b = center + 2 + i;
                    triangles.AddRange(side > 0f ? new[] { center, b, a } : new[] { center, a, b });
                }
            }
            return Finish("Taper", vertices, normals, uvs, triangles);
        }

        /// <summary>누운 고리(튜브).</summary>
        public static Mesh Torus(float radius, float tube, int around, int section)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            for (int j = 0; j <= section; j++)
            {
                float b = -Mathf.PI * 2f * j / section;
                for (int i = 0; i <= around; i++)
                {
                    float a = Mathf.PI * 2f * i / around;
                    var side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var n = side * Mathf.Cos(b) + Vector3.up * Mathf.Sin(b);
                    vertices.Add(side * radius + n * tube);
                    normals.Add(n);
                    uvs.Add(new Vector2((float)i / around, (float)j / section));
                }
            }
            Grid(triangles, around, section);
            return Finish("Torus", vertices, normals, uvs, triangles);
        }

        /// <summary>+Z를 보는 동그란 판. 그림은 +Z 쪽에서 봤을 때 똑바로 보인다.</summary>
        public static Mesh Disc(int around)
        {
            var vertices = new List<Vector3> { Vector3.zero };
            var normals = new List<Vector3> { Vector3.forward };
            var uvs = new List<Vector2> { Vector2.one * 0.5f };
            var triangles = new List<int>();
            for (int i = 0; i <= around; i++)
            {
                float turn = Mathf.PI * 2f * i / around;
                var at = new Vector2(Mathf.Cos(turn), Mathf.Sin(turn));
                vertices.Add(at);
                normals.Add(Vector3.forward);
                uvs.Add(new Vector2(0.5f - at.x * 0.5f, 0.5f + at.y * 0.5f));
                if (i < around) { triangles.AddRange(new[] { 0, i + 1, i + 2 }); }
            }
            return Finish("Disc", vertices, normals, uvs, triangles);
        }

        //  줄마다 around+1개의 점이 있는 격자를 면으로 잇는다. 줄은 위에서 아래로 간다.
        private static void Grid(List<int> triangles, int around, int rows)
        {
            for (int j = 0; j < rows; j++)
            {
                for (int i = 0; i < around; i++)
                {
                    int a = j * (around + 1) + i, b = a + 1, c = a + around + 1, d = c + 1;
                    triangles.AddRange(new[] { a, b, c, b, d, c });
                }
            }
        }

        private static Mesh Finish(string name, List<Vector3> vertices, List<Vector3> normals, List<Vector2> uvs, List<int> triangles)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
