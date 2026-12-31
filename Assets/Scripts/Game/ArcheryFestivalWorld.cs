using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 절벽 양궁의 풍경 — 사대 앞에서 시작하는 절벽과 잔디밭, 발밑의 바다, 먼 언덕·성·풍차·숲·천막·깃발줄.
    /// 사대 가운데 바닥이 원점이고 과녁 쪽이 +Z다. 절벽과 바다는 사람 크기에 맞춰 줄였고(<see cref="ArcheryCliff.Scale"/>) 나머지는 실제 미터다.
    /// </summary>
    public static class ArcheryFestivalWorld
    {
        public const float GrassFar = 112f;
        public const float GrassHalfWidth = 65f;
        private const float K = ArcheryCliff.Scale;

        //  시안의 사대 자리. 시안은 과녁 쪽이 −Z였다.
        private static float Ahead(float z) => 5.4f - z;

        public static ArcheryShapeBuilder Land()
        {
            var b = new ArcheryShapeBuilder();
            float edge = ArcheryCliff.EdgeAhead;
            b.Add(ArcheryShape.Box, Hex("#84C558"), new Vector3(0f, -0.55f, edge + 120f), new Vector3(560f, 1f, 240f));
            b.Add(ArcheryShape.Box, Hex("#6FB64A"), new Vector3(0f, -0.45f * K, edge + 0.2f), new Vector3(560f, 0.9f * K, 0.7f * K));
            var strata = new[] { "#C98F5A", "#B87C4A", "#A86C3E", "#965D35" };
            for (int i = 0; i < strata.Length; i++)
            {
                b.Add(ArcheryShape.Box, Hex(strata[i]), new Vector3(0f, (-3.4f - i * 5f) * K, edge + (0.4f + i * 0.5f) * K), new Vector3(560f, 5.2f * K, 0.8f * K));
            }
            for (int i = 0; i < 26; i++)
            {
                b.Add(ArcheryShape.Ball, Hex(i % 2 == 0 ? "#D6A06A" : "#B87C4A"), new Vector3((i - 12.5f) * 3.4f, -3f - i * 7 % 11, 0.3f) * K + Vector3.forward * edge,
                      new Vector3(1.6f, 1f + i % 3 * 0.6f, 0.5f) * K);
            }

            foreach (var (x, z, r, h, c) in new[] { (-90f, -150f, 75f, 22f, "#8FCFA4"), (20f, -175f, 110f, 26f, "#A3D9B8"), (100f, -140f, 70f, 20f, "#8FCFA4"),
                                                    (-35f, -120f, 50f, 9f, "#79C07A"), (60f, -115f, 45f, 8f, "#79C07A") })
            {
                b.Add(ArcheryShape.Ball, Hex(c), new Vector3(x, -3f, Ahead(z)), new Vector3(r, h, 24f));
            }
            Castle(b, new Vector3(-14f, 7f, Ahead(-128f)));
            Forest(b);
            Fence(b);
            foreach (var (x, z) in new[] { (-13f, -47f), (-10.6f, -47.5f), (14f, -48f), (9f, -51f), (-17f, -51f) })
            {
                b.Lined(ArcheryShape.Drum, Hex("#F0C85A"), new Vector3(x, 0.95f, Ahead(z)), new Vector3(0.95f, 1.9f, 0.95f), 0.05f, Quaternion.Euler(0f, 0f, 90f));
            }
            Tent(b, -23f, -55f, "#E8574A");
            Tent(b, -32f, -46f, "#3D8FD1");
            Tent(b, 24f, -55f, "#F0B43C");
            Tent(b, 33f, -46f, "#E8574A");
            Bunting(b);
            return b;
        }

        private static void Castle(ArcheryShapeBuilder b, Vector3 at)
        {
            Color wall = Hex("#E8DCC6"), roof = Hex("#D9583F"), wood = Hex("#7A5230");
            b.Lined(ArcheryShape.Box, wall, at + new Vector3(0f, 6f, 0f), new Vector3(30f, 12f, 5f), 0.4f);
            for (int i = 0; i < 10; i++) { b.Add(ArcheryShape.Box, wall, at + new Vector3(-13.5f + i * 3f, 12.8f, -1.5f), new Vector3(1.7f, 1.7f, 1.6f)); }
            foreach (var (x, h, r) in new[] { (-16f, 17f, 3.4f), (16f, 17f, 3.4f), (-6.5f, 21f, 2.8f), (6.5f, 24f, 3f) })
            {
                b.Lined(ArcheryShape.Drum, wall, at + new Vector3(x, h * 0.5f, 0f), new Vector3(r, h, r), 0.15f);
                b.Lined(ArcheryShape.Cone, roof, at + new Vector3(x, h + r * 1.15f, 0f), new Vector3(r * 1.35f, r * 2.4f, r * 1.35f), 0.15f);
                b.Add(ArcheryShape.Box, Hex("#5B6B8C"), at + new Vector3(x, h * 0.72f, -r), new Vector3(0.9f, 1.9f, 0.2f));
                b.Add(ArcheryShape.Drum, Hex("#6B4A2C"), at + new Vector3(x, h + r * 2.6f, 0f), new Vector3(0.1f, 2.6f, 0.1f));
                b.Add(ArcheryShape.Box, Hex("#FFD23E"), at + new Vector3(x + 1.1f, h + r * 2.6f + 0.7f, 0f), new Vector3(2f, 1.1f, 0.08f));
            }
            b.Add(ArcheryShape.Box, wood, at + new Vector3(0f, 3.2f, -2.6f), new Vector3(5f, 6.4f, 0.3f));
            b.Add(ArcheryShape.Drum, wood, at + new Vector3(0f, 6.4f, -2.6f), new Vector3(2.5f, 0.3f, 2.5f), Quaternion.Euler(90f, 0f, 0f));
        }

        public static readonly Vector3 MillAt = new Vector3(42f, 3f, Ahead(-100f));
        public static readonly Quaternion MillTurn = Quaternion.Euler(0f, 0.35f * Mathf.Rad2Deg, 0f);
        /// <summary>풍차 몸에서 날개가 도는 자리.</summary>
        public static readonly Vector3 MillHub = new Vector3(0f, 14.6f, -3.6f);

        public static ArcheryShapeBuilder Mill(Mesh body) => new ArcheryShapeBuilder()
            .Lined(body, Hex("#FFF3DC"), new Vector3(0f, 7.5f, 0f), Vector3.one, 0.04f)
            .Lined(ArcheryShape.Cone, Hex("#C98A4A"), new Vector3(0f, 16.8f, 0f), new Vector3(3.3f, 4f, 3.3f), 0.15f)
            .Add(ArcheryShape.Box, Hex("#7A5230"), new Vector3(0f, 2f, -4f), new Vector3(2f, 4f, 0.4f));

        public static Mesh MillBody() => ArcheryShapeBuilder.Taper(2.6f, 4.4f, 15f, 16);

        public static ArcheryShapeBuilder MillBlades()
        {
            var b = new ArcheryShapeBuilder();
            for (int i = 0; i < 4; i++)
            {
                var turn = Quaternion.Euler(0f, 0f, i * 90f);
                b.Add(ArcheryShape.Box, Hex("#7A5230"), turn * new Vector3(0f, 4.4f, 0f), new Vector3(0.3f, 8.8f, 0.3f), turn);
                b.Add(ArcheryShape.Box, Color.white, turn * new Vector3(0.95f, 5f, 0f), new Vector3(1.6f, 7f, 0.1f), turn);
            }
            return b;
        }

        private static void Forest(ArcheryShapeBuilder b)
        {
            var random = new System.Random(7);
            var greens = new[] { Hex("#4DA65A"), Hex("#5DB866"), Hex("#3F9450") };
            for (int i = 0; i < 46; i++)
            {
                float a = (i / 45f - 0.5f) * Mathf.PI * 1.1f, d = 80f + i * 13 % 17;
                float x = Mathf.Sin(a) * d, z = -Mathf.Cos(a) * d;
                var green = greens[random.Next(3)];
                float h = 0.8f + 0.45f * (float)random.NextDouble();
                if (Mathf.Abs(x + 12f) < 11f && d < 90f) { continue; }   // 성이 보이게 비운다
                float at = Mathf.Max(Ahead(z), ArcheryCliff.EdgeAhead + 4f);
                b.Add(ArcheryShape.Drum, Hex("#8A5A34"), new Vector3(x, 1.6f, at), new Vector3(0.6f, 3.4f, 0.6f));
                if (i % 3 != 0)
                {
                    b.Add(ArcheryShape.Ball, green, new Vector3(x, 5.6f * h, at), new Vector3(3.7f, 3.9f, 3.7f) * h);
                    continue;
                }
                b.Add(ArcheryShape.Cone, green, new Vector3(x, 4.6f * h, at), new Vector3(3.4f, 6f, 3.4f) * h);
                b.Add(ArcheryShape.Cone, green, new Vector3(x, 7.6f * h, at), new Vector3(2.5f, 5f, 2.5f) * h);
            }
        }

        private static void Fence(ArcheryShapeBuilder b)
        {
            float z = Ahead(-54f);
            for (int i = 0; i < 27; i++) { b.Add(ArcheryShape.Box, Hex("#B07A45"), new Vector3((i - 13) * 2.6f, 0.65f, z), new Vector3(0.3f, 1.3f, 0.3f)); }
            b.Add(ArcheryShape.Box, Hex("#C38C54"), new Vector3(0f, 0.95f, z), new Vector3(70f, 0.18f, 0.14f));
            b.Add(ArcheryShape.Box, Hex("#C38C54"), new Vector3(0f, 0.5f, z), new Vector3(70f, 0.18f, 0.14f));
        }

        //  줄무늬 천막 — 색 조각을 번갈아 두른다.
        private static void Tent(ArcheryShapeBuilder b, float x, float z, string color)
        {
            Color stripe = Hex(color), cream = Hex("#FFF8EA");
            var at = new Vector3(x, 0f, Ahead(z));
            var wall = Wedge(4.2f, 4.2f, 4.2f);
            var roof = Wedge(0f, 5.2f, 3.4f);
            for (int i = 0; i < 8; i++)
            {
                var turn = Quaternion.Euler(0f, i * 45f, 0f);
                b.Add(wall, i % 2 == 0 ? stripe : cream, at + new Vector3(0f, 2.1f, 0f), Vector3.one, turn);
                b.Add(roof, i % 2 == 0 ? stripe : cream, at + new Vector3(0f, 5.9f, 0f), Vector3.one, turn);
            }
            Release(wall);
            Release(roof);
            b.Add(ArcheryShape.Box, Hex("#7A5230"), at + new Vector3(0f, 1.6f, -4.15f), new Vector3(1.8f, 3.2f, 0.2f));
            b.Add(ArcheryShape.Drum, Hex("#7A5230"), at + new Vector3(0f, 8.3f, 0f), new Vector3(0.08f, 1.8f, 0.08f));
            b.Add(ArcheryShape.Box, stripe, at + new Vector3(0.7f, 8.8f, 0f), new Vector3(1.3f, 0.7f, 0.06f));
        }

        //  원통(또는 원뿔) 옆면의 8분의 1.
        private static Mesh Wedge(float top, float bottom, float height)
        {
            const int parts = 3;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i <= parts; i++)
            {
                float turn = Mathf.PI * 0.25f * i / parts;
                var side = new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn));
                var normal = (side * height + Vector3.up * (bottom - top)).normalized;
                vertices.Add(side * top + Vector3.up * (height * 0.5f));
                vertices.Add(side * bottom + Vector3.down * (height * 0.5f));
                normals.Add(normal);
                normals.Add(normal);
                if (i == parts) { break; }
                int a = i * 2;
                triangles.AddRange(new[] { a, a + 2, a + 1, a + 2, a + 3, a + 1 });
            }
            var mesh = new Mesh { name = "Wedge" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }

        private static void Bunting(ArcheryShapeBuilder b)
        {
            var flag = new Mesh { name = "Flag" };
            flag.SetVertices(new[] { new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f), new Vector3(0f, -1.2f, 0f),
                                     new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f), new Vector3(0f, -1.2f, 0f) });
            flag.SetNormals(new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.forward, Vector3.forward, Vector3.forward });
            flag.SetTriangles(new[] { 0, 1, 2, 3, 5, 4 }, 0);
            var colors = new[] { Hex("#E8574A"), Hex("#FFF8EA"), Hex("#F0B43C"), Hex("#3D8FD1") };
            int n = 0;
            foreach (float side in new[] { -1f, 1f })
            {
                for (int i = 0; i <= 16; i++)
                {
                    float k = i / 16f;
                    b.Add(flag, colors[n++ % 4], new Vector3(side * (17f + k * 17f), 9.5f + k - Mathf.Sin(k * Mathf.PI) * 2.4f, Ahead(-50f + k * 20f)), Vector3.one * 1.1f);
                }
                b.Add(ArcheryShape.Drum, Hex("#B07A45"), new Vector3(side * 17f, 5f, Ahead(-50f)), new Vector3(0.16f, 10f, 0.16f));
                b.Add(ArcheryShape.Drum, Hex("#B07A45"), new Vector3(side * 34f, 5.5f, Ahead(-30f)), new Vector3(0.16f, 11f, 0.16f));
            }
            Release(flag);
        }

        /// <summary>안개를 안 먹는 납작한 것들 — 바다.</summary>
        public static ArcheryShapeBuilder Sea() => new ArcheryShapeBuilder()
            .Add(ArcheryShape.Box, Hex("#35A5D9"), new Vector3(0f, ArcheryCliff.SeaLevel - 0.5f, -147f), new Vector3(700f, 1f, 300f));

        public static ArcheryShapeBuilder Foam()
        {
            var b = new ArcheryShapeBuilder();
            var random = new System.Random(11);
            float Next(float a, float z) => a + (z - a) * (float)random.NextDouble();
            for (int i = 0; i < 40; i++)
            {
                b.Add(ArcheryShape.Ball, Hex("#D8F4FF"), new Vector3(Next(-40f, 40f) * K, ArcheryCliff.SeaLevel + 0.02f, -Next(0f, 35f) * K),
                      new Vector3(Next(0.8f, 2.4f), 0.05f, 0.16f) * K);
            }
            return b;
        }

        public static ArcheryShapeBuilder Clouds()
        {
            var b = new ArcheryShapeBuilder();
            foreach (var (x, y, z, k) in new[] { (-95f, 55f, -190f, 9f), (60f, 76f, -200f, 11f), (130f, 40f, -160f, 8f), (-10f, 92f, -190f, 8f) })
            {
                for (int i = 0; i < 5; i++)
                {
                    float side = Mathf.Abs(i - 2);
                    b.Add(ArcheryShape.Ball, Color.white, new Vector3(x + (i - 2) * k, y + (i % 2 == 1 ? 0f : k * 0.35f), Ahead(z)),
                          new Vector3(k * (1.3f - side * 0.25f), k * (0.6f - side * 0.1f), k * 0.4f));
                }
            }
            return b;
        }

        private static void Release(Object o)
        {
            if (UnityEngine.Application.isPlaying) { Object.Destroy(o); } else { Object.DestroyImmediate(o); }
        }

        private static Color Hex(string hex) => ArcheryShapeBuilder.Hex(hex);
    }
}
