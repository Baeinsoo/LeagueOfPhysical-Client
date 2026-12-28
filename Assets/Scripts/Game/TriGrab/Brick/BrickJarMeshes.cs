using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 장독·조각·글자판·망치 부품의 모양. 조각은 장독 겉면을 그대로 잘라 만들어 깨지는 순간 이가 맞는다.
    /// 꼭짓점 색 r은 재질의 색 칸이다(겉 0.2 / 안 0 / 띠 0.4).
    /// </summary>
    public static class BrickJarMeshes
    {
        private static readonly Color Outer = new Color(0.2f, 0f, 0f, 1f);
        private static readonly Color Inner = new Color(0f, 0f, 0f, 1f);
        private static readonly Color Trim = new Color(0.4f, 0f, 0f, 1f);
        private const float FullTurn = Mathf.PI * 2f;

        /// <summary>장독 조각 하나와, 온전한 장독에서 그 조각의 가운데 자리.</summary>
        public struct Piece
        {
            public Mesh Mesh;
            public Vector3 At;
        }

        /// <summary>조각들을 제자리에 맞춰 메시 하나로 합친다.</summary>
        public static Mesh Whole(string name, Piece[] pieces)
        {
            var parts = new CombineInstance[pieces.Length];
            int vertices = 0;
            for (int i = 0; i < pieces.Length; i++)
            {
                parts[i] = new CombineInstance { mesh = pieces[i].Mesh, transform = Matrix4x4.Translate(pieces[i].At) };
                vertices += pieces[i].Mesh.vertexCount;
            }
            var mesh = new Mesh { name = name };
            if (vertices > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.CombineMeshes(parts, true, true);
            return mesh;
        }

        /// <summary>꼭짓점을 모아 메시 하나로 만든다.</summary>
        private sealed class Sheet
        {
            private readonly List<Vector3> points = new List<Vector3>();
            private readonly List<Vector3> normals = new List<Vector3>();
            private readonly List<Vector2> uvs = new List<Vector2>();
            private readonly List<Color> colors = new List<Color>();
            private readonly List<int> triangles = new List<int>();

            public int Count => points.Count;

            public void Add(Vector3 point, Vector3 normal, Vector2 uv, Color color)
            {
                points.Add(point);
                normals.Add(normal);
                uvs.Add(uv);
                colors.Add(color);
            }

            public void Tri(int a, int b, int c)
            {
                triangles.Add(a);
                triangles.Add(b);
                triangles.Add(c);
            }

            /// <summary>두 줄(a b / c d)로 놓인 네 점을 삼각형 둘로 잇는다.</summary>
            public void Quad(int a, int b, int c, int d)
            {
                Tri(a, b, c);
                Tri(b, d, c);
            }

            public Mesh Build(string name, bool ownNormals = true)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(points);
                mesh.SetUVs(0, uvs);
                mesh.SetColors(colors);
                mesh.SetTriangles(triangles, 0);
                if (ownNormals) mesh.SetNormals(normals);
                else mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        /// <summary>꺾인 선(반지름, 높이)을 점을 지나는 부드러운 곡선으로 바꾼다.</summary>
        private static List<Vector2> Smooth(Vector2[] keys, int steps)
        {
            var line = new List<Vector2>();
            for (int i = 0; i < keys.Length - 1; i++)
            {
                Vector2 before = keys[Mathf.Max(0, i - 1)], from = keys[i], to = keys[i + 1];
                Vector2 after = keys[Mathf.Min(keys.Length - 1, i + 2)];
                for (int s = 0; s < steps; s++)
                {
                    float t = s / (float)steps;
                    line.Add(0.5f * (2f * from + (to - before) * t
                        + (2f * before - 5f * from + 4f * to - after) * (t * t)
                        + (3f * from - before - 3f * to + after) * (t * t * t)));
                }
            }
            line.Add(keys[keys.Length - 1]);
            return line;
        }

        /// <summary>배불뚝이 장독의 옆선(반지름, 높이). 아래에서 위로.</summary>
        public static Vector2[] JarProfile(float radius, float height)
        {
            var line = Smooth(new[]
            {
                new Vector2(0.56f, 0f), new Vector2(0.72f, 0.16f), new Vector2(0.90f, 0.36f),
                new Vector2(1f, 0.56f), new Vector2(0.95f, 0.73f), new Vector2(0.74f, 0.87f),
            }, 4);
            //  목과 두툼한 테
            line.Add(new Vector2(0.72f, 0.885f));
            line.Add(new Vector2(0.80f, 0.90f));
            line.Add(new Vector2(0.835f, 0.935f));
            line.Add(new Vector2(0.80f, 0.97f));
            line.Add(new Vector2(0.70f, 0.98f));
            var profile = line.ToArray();
            for (int i = 0; i < profile.Length; i++) profile[i] = new Vector2(profile[i].x * radius, profile[i].y * height);
            return profile;
        }

        /// <summary>옆선을 한 바퀴 돌린 모양. 높이가 <paramref name="trimFrom"/>~<paramref name="trimTo"/>인 곳은 띠 색.</summary>
        public static Mesh Lathe(string name, Vector2[] profile, int segments, bool caps,
            float trimFrom = float.MaxValue, float trimTo = float.MaxValue)
        {
            var sheet = new Sheet();
            for (int i = 0; i < profile.Length; i++)
            {
                var along = profile[Mathf.Min(profile.Length - 1, i + 1)] - profile[Mathf.Max(0, i - 1)];
                var normal = new Vector2(along.y, -along.x).normalized;
                bool trim = profile[i].y >= trimFrom && profile[i].y <= trimTo;
                for (int s = 0; s <= segments; s++)
                {
                    float angle = s / (float)segments * FullTurn, sin = Mathf.Sin(angle), cos = Mathf.Cos(angle);
                    sheet.Add(new Vector3(sin * profile[i].x, profile[i].y, cos * profile[i].x),
                        new Vector3(sin * normal.x, normal.y, cos * normal.x),
                        new Vector2(s / (float)segments, i / (profile.Length - 1f)), trim ? Trim : Outer);
                }
            }
            int row = segments + 1;
            for (int i = 0; i < profile.Length - 1; i++)
                for (int s = 0; s < segments; s++)
                    sheet.Quad(i * row + s, i * row + s + 1, (i + 1) * row + s, (i + 1) * row + s + 1);
            if (caps)
            {
                AddCap(sheet, profile[profile.Length - 1], segments, true);
                AddCap(sheet, profile[0], segments, false);
            }
            return sheet.Build(name);
        }

        /// <summary>
        /// 부드러운 옆선을 돌린 모양(망치 부품). <paramref name="lower"/>만큼 내려 원점을 맞춘다. 양 끝이 뾰족하게 닫힌 옆선이면 뚜껑은 안 보인다.
        /// </summary>
        public static Mesh Turned(string name, int steps, int segments, float lower, params Vector2[] keys)
        {
            var line = Smooth(keys, steps);
            for (int i = 0; i < line.Count; i++) line[i] += Vector2.down * lower;
            return Lathe(name, line.ToArray(), segments, true);
        }

        private static void AddCap(Sheet sheet, Vector2 edge, int segments, bool top)
        {
            var normal = top ? Vector3.up : Vector3.down;
            int center = sheet.Count;
            sheet.Add(new Vector3(0f, edge.y, 0f), normal, Vector2.one * 0.5f, Outer);
            for (int s = 0; s <= segments; s++)
            {
                float angle = s / (float)segments * FullTurn;
                sheet.Add(new Vector3(Mathf.Sin(angle) * edge.x, edge.y, Mathf.Cos(angle) * edge.x), normal, Vector2.zero, Outer);
            }
            for (int s = 0; s < segments; s++)
            {
                if (top) sheet.Tri(center, center + 1 + s, center + 2 + s);
                else sheet.Tri(center, center + 2 + s, center + 1 + s);
            }
        }

        /// <summary>장독 겉면을 삐뚤빼뚤한 격자로 잘라 두께 있는 조각들로 만든다.</summary>
        public static Piece[] Shatter(Vector2[] profile, int columns, int rows, float thickness, int seed)
        {
            var random = new System.Random(seed);
            float Jitter() => (float)random.NextDouble() - 0.5f;

            //  격자 모서리마다의 (둘레 비율, 높이 비율). 마지막 칸은 첫 칸과 같은 자리라 한 바퀴가 이어진다.
            var corners = new Vector2[columns + 1, rows + 1];
            for (int r = 0; r <= rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    float around = (c + Jitter() * 0.75f + (r % 2) * 0.5f) / columns;
                    float up = r == 0 ? 0f : r == rows ? 1f : (r + Jitter() * 0.6f) / rows;
                    corners[c, r] = new Vector2(around, up);
                }
                corners[columns, r] = corners[0, r] + Vector2.right;
            }

            var pieces = new Piece[columns * rows];
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < columns; c++)
                    pieces[r * columns + c] = Shard(profile, thickness,
                        corners[c, r], corners[c + 1, r], corners[c, r + 1], corners[c + 1, r + 1]);
            return pieces;
        }

        private static Vector3 OnJar(Vector2[] profile, Vector2 at, float inset)
        {
            float f = Mathf.Clamp01(at.y) * (profile.Length - 1);
            int i = Mathf.Min(profile.Length - 2, (int)f);
            var edge = Vector2.Lerp(profile[i], profile[i + 1], f - i);
            float angle = at.x * FullTurn;
            return new Vector3(Mathf.Sin(angle) * (edge.x - inset), edge.y, Mathf.Cos(angle) * (edge.x - inset));
        }

        private static Piece Shard(Vector2[] profile, float thickness, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            const int U = 4, V = 3;
            var skin = new Vector3[2, U + 1, V + 1];
            var middle = Vector3.zero;
            for (int side = 0; side < 2; side++)
                for (int j = 0; j <= V; j++)
                    for (int i = 0; i <= U; i++)
                    {
                        float x = i / (float)U, y = j / (float)V;
                        var at = Vector2.Lerp(Vector2.Lerp(a, b, x), Vector2.Lerp(c, d, x), y);
                        skin[side, i, j] = OnJar(profile, at, side * thickness);
                        if (side == 0) middle += skin[side, i, j];
                    }
            middle /= (U + 1) * (V + 1);

            var sheet = new Sheet();
            float top = profile[profile.Length - 1].y;
            //  큰 장독(높이 1 이상)에는 띠가 없다.
            bool banded = top < 1f;
            for (int side = 0; side < 2; side++)
            {
                int first = sheet.Count;
                for (int j = 0; j <= V; j++)
                    for (int i = 0; i <= U; i++)
                    {
                        var p = skin[side, i, j];
                        var du = skin[side, Mathf.Min(U, i + 1), j] - skin[side, Mathf.Max(0, i - 1), j];
                        var dv = skin[side, i, Mathf.Min(V, j + 1)] - skin[side, i, Mathf.Max(0, j - 1)];
                        var normal = Vector3.Cross(du, dv).normalized;
                        if (Vector3.Dot(normal, new Vector3(p.x, 0f, p.z)) < 0f) normal = -normal;
                        bool trim = banded && p.y > top * 0.60f && p.y < top * 0.73f;
                        sheet.Add(p - middle, side == 0 ? normal : -normal, Vector2.zero, side == 1 ? Inner : trim ? Trim : Outer);
                    }
                for (int j = 0; j < V; j++)
                    for (int i = 0; i < U; i++)
                    {
                        int p = first + j * (U + 1) + i, up = p + U + 1;
                        if (side == 0) sheet.Quad(p, p + 1, up, up + 1);
                        else sheet.Quad(p, up, p + 1, up + 1);
                    }
            }
            for (int i = 0; i < U; i++)
            {
                Side(sheet, middle, skin[1, i, 0], skin[1, i + 1, 0], skin[0, i, 0], skin[0, i + 1, 0]);
                Side(sheet, middle, skin[0, i, V], skin[0, i + 1, V], skin[1, i, V], skin[1, i + 1, V]);
            }
            for (int j = 0; j < V; j++)
            {
                Side(sheet, middle, skin[1, 0, j], skin[0, 0, j], skin[1, 0, j + 1], skin[0, 0, j + 1]);
                Side(sheet, middle, skin[0, U, j], skin[1, U, j], skin[0, U, j + 1], skin[1, U, j + 1]);
            }
            return new Piece { Mesh = sheet.Build("JarShard"), At = middle };
        }

        //  조각의 깨진 옆면(흙색)
        private static void Side(Sheet sheet, Vector3 middle, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var normal = Vector3.Cross(b - a, c - a).normalized;
            int first = sheet.Count;
            sheet.Add(a - middle, normal, Vector2.zero, Inner);
            sheet.Add(b - middle, normal, Vector2.zero, Inner);
            sheet.Add(c - middle, normal, Vector2.zero, Inner);
            sheet.Add(d - middle, normal, Vector2.zero, Inner);
            sheet.Quad(first, first + 1, first + 2, first + 3);
        }

        /// <summary>장독 배에 붙는 휘어진 글자판. -z를 본다.</summary>
        public static Mesh Curved(float radius, float width, float height)
        {
            const int Segments = 20;
            var sheet = new Sheet();
            for (int i = 0; i <= Segments; i++)
            {
                float x = i / (float)Segments, angle = (x - 0.5f) * width / radius;
                var outward = new Vector3(Mathf.Sin(angle), 0f, -Mathf.Cos(angle));
                sheet.Add(outward * radius + Vector3.down * (height * 0.5f), outward, new Vector2(x, 0f), Color.white);
                sheet.Add(outward * radius + Vector3.up * (height * 0.5f), outward, new Vector2(x, 1f), Color.white);
            }
            for (int i = 0; i < Segments; i++) sheet.Quad(i * 2, i * 2 + 1, i * 2 + 2, i * 2 + 3);
            return sheet.Build("JarPlate");
        }

        /// <summary>한 변 1인 네모. -z를 본다.</summary>
        public static Mesh Quad()
        {
            var sheet = new Sheet();
            for (int x = 0; x < 2; x++)
                for (int y = 0; y < 2; y++)
                    sheet.Add(new Vector3(x - 0.5f, y - 0.5f), Vector3.back, new Vector2(x, y), Color.white);
            sheet.Quad(0, 1, 2, 3);
            return sheet.Build("JarQuad");
        }

        /// <summary>가운데서 뻗는 빛살. 끝으로 갈수록 투명하다.</summary>
        public static Mesh Rays(int count)
        {
            const float HalfWidth = 0.13f;
            var sheet = new Sheet();
            var tip = new Color(1f, 1f, 1f, 0f);
            for (int i = 0; i < count; i++)
            {
                float angle = i * FullTurn / count, length = i % 2 == 0 ? 1f : 0.72f;
                int first = sheet.Count;
                sheet.Add(Vector3.zero, Vector3.back, Vector2.zero, Color.white);
                sheet.Add(new Vector3(Mathf.Cos(angle - HalfWidth), Mathf.Sin(angle - HalfWidth)) * length, Vector3.back, Vector2.zero, tip);
                sheet.Add(new Vector3(Mathf.Cos(angle + HalfWidth), Mathf.Sin(angle + HalfWidth)) * length, Vector3.back, Vector2.zero, tip);
                sheet.Tri(first, first + 1, first + 2);
            }
            return sheet.Build("JarRays");
        }

        /// <summary>메시를 아래로 내린다(가운데를 원점으로 맞출 때).</summary>
        public static Mesh Lower(Mesh mesh, float by)
        {
            var points = mesh.vertices;
            for (int i = 0; i < points.Length; i++) points[i].y -= by;
            mesh.vertices = points;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>모서리가 둥근 상자.</summary>
        public static Mesh RoundBox(Vector3 size, float radius)
        {
            var half = size * 0.5f;
            var sheet = new Sheet();
            for (int axis = 0; axis < 3; axis++)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    int across = (axis + 1) % 3, along = (axis + 2) % 3;
                    var us = RoundLine(half[across], radius);
                    var vs = RoundLine(half[along], radius);
                    int first = sheet.Count;
                    foreach (float u in us)
                        foreach (float v in vs)
                        {
                            var p = Vector3.zero;
                            p[axis] = sign * half[axis];
                            p[across] = u;
                            p[along] = v;
                            var core = new Vector3(
                                Mathf.Clamp(p.x, radius - half.x, half.x - radius),
                                Mathf.Clamp(p.y, radius - half.y, half.y - radius),
                                Mathf.Clamp(p.z, radius - half.z, half.z - radius));
                            var normal = (p - core).normalized;
                            sheet.Add(core + normal * radius, normal, Vector2.zero, Outer);
                        }
                    for (int i = 0; i < us.Length - 1; i++)
                        for (int j = 0; j < vs.Length - 1; j++)
                        {
                            int p = first + i * vs.Length + j, next = p + vs.Length;
                            if (sign > 0) sheet.Quad(p, next, p + 1, next + 1);
                            else sheet.Quad(p, p + 1, next, next + 1);
                        }
                }
            return sheet.Build("RoundBox");
        }

        //  둥근 모서리 쪽을 촘촘하게 나눈 자리들
        private static float[] RoundLine(float half, float radius)
        {
            const int Steps = 5;
            var line = new float[(Steps + 1) * 2];
            for (int i = 0; i <= Steps; i++)
            {
                float inset = half - radius * (1f - Mathf.Cos(i * Mathf.PI * 0.5f / Steps));
                line[i] = -inset;
                line[line.Length - 1 - i] = inset;
            }
            return line;
        }

        /// <summary>모서리가 둥근 통통한 별. 앞뒤는 z.</summary>
        public static Mesh PuffStar()
        {
            const int Points = 5, Around = Points * 12, Bands = 10;
            const float Wave = 0.25f, Thickness = 0.42f;
            var sheet = new Sheet();
            for (int j = 0; j <= Bands; j++)
                for (int i = 0; i < Around; i++)
                {
                    float angle = i * FullTurn / Around, tilt = (j / (float)Bands - 0.5f) * Mathf.PI;
                    float radius = 0.97f - Wave + Wave * Mathf.Cos(Points * angle) + 0.03f * Mathf.Cos(2f * Points * angle);
                    radius *= Mathf.Pow(Mathf.Max(0f, Mathf.Cos(tilt)), 0.75f);
                    sheet.Add(new Vector3(Mathf.Sin(angle) * radius, Mathf.Cos(angle) * radius, Mathf.Sin(tilt) * Thickness),
                        Vector3.zero, Vector2.zero, Outer);
                }
            for (int j = 0; j < Bands; j++)
                for (int i = 0; i < Around; i++)
                {
                    int p = j * Around + i, q = j * Around + (i + 1) % Around;
                    sheet.Quad(p, p + Around, q, q + Around);
                }
            return sheet.Build("PuffStar", ownNormals: false);
        }
    }
}
