using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 손바닥 수련의 모양 — 전부 코드로 만든 메시(시안의 원시 도형을 묶은 것). 색은 작은 색판 텍스처 한 장에서 고르므로
    /// 색이 여럿인 몸도 메시 하나·재질 하나로 그린다. 좌표는 시안 좌표로 받아 유니티 좌표로 뒤집어 넣는다(<see cref="PalmMotion.Pos"/>).
    /// </summary>
    public sealed class PalmLook : System.IDisposable
    {
        public const string Skin = "#ffd2ad", White = "#ffffff", Pinched = "#ffb3a0", Ink = "#20121c";
        private const string PalmSkin = "#fbe6cc", Gold = "#c9a24a", Board = "#191024", Mark = "#7b6a80", Mouth = "#7a3030";

        /// <summary>10명마다 바뀌는 도복 색 — 갈색 → 남색 → 붉은색 → 검은색. 마지막은 사부의 흰 도복.</summary>
        public static readonly string[] Robes = { "#8d7a68", "#4f6394", "#a4524a", "#46404f", "#efe6d2" };

        private static readonly string[] Palette =
        {
            Skin, Pinched, Ink, PalmSkin, Gold, Board, Mark, Mouth,
            Robes[0], Robes[1], Robes[2], Robes[3], Robes[4],
            "#3a2622", "#3a2a3c", "#8a5a44", "#5b4638", "#f3efe6", "#ffffff", "#7c3b2c", "#5b2b25", "#ffe2ad", "#ff6a3d", "#d06b9c",
        };

        private readonly List<Object> owned = new List<Object>();
        private readonly Texture2D palette;

        public Material Body { get; }
        public Material Floor { get; }
        public Material Sky { get; }

        public Mesh[] RobeMeshes { get; }
        public Mesh[] SleeveMeshes { get; }
        public Mesh Head { get; }
        /// <summary>볼을 꼬집혀 눈을 찡그린 얼굴.</summary>
        public Mesh HeadSquint { get; }
        public Mesh BossHead { get; }
        public Mesh BossHeadSquint { get; }
        public static readonly Color DefaultSkin = BrickWallLook.Hex(Skin);
        public Mesh PinchedCheek { get; }
        /// <summary>선수의 볼. 흰색이라 선수마다 다른 살색을 곱해 쓴다.</summary>
        public Mesh RacerCheek { get; }
        public Mesh[] Palms { get; }
        public Mesh BoardMesh { get; }
        /// <summary>아직 차례가 아닌 문제판의 물음표.</summary>
        public Mesh Question { get; }
        public Mesh Gate { get; }
        public Mesh FloorMesh { get; }
        public Mesh SkyMesh { get; }
        public Mesh[] Confetti { get; }

        public const float CheekRadius = 0.17f;

        //  +x(바깥)로 갈수록 가늘다 — 얼굴에서 뽑혀 나온 살처럼 보인다.
        private static Mesh MakeRacerCheek()
        {
            var mesh = new Shape().Ball(White, CheekRadius, Vector3.zero, Vector3.one, 14).Build("Palm_RacerCheek");
            var v = mesh.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                float thin = Mathf.Lerp(1.1f, 0.5f, Mathf.SmoothStep(0f, 1f, (v[i].x / CheekRadius + 1f) * 0.5f));
                v[i] = new Vector3(v[i].x, v[i].y * thin, v[i].z * thin);
            }
            mesh.vertices = v;
            mesh.RecalculateBounds();
            return mesh;
        }

        public PalmLook()
        {
            palette = Own(MakePalette());
            Body = Own(BrickWallLook.Toon("Palm_Body", Color.white, palette));
            Floor = Own(BrickWallLook.Toon("Palm_Floor", Color.white, Own(MakeTiles())));
            if (Floor.HasProperty("_OutlineWidth")) Floor.SetFloat("_OutlineWidth", 0f);
            //  하늘은 안개·조명을 받지 않아야 색 띠가 그대로 남는다.
            Sky = Own(new Material(Shader.Find("Sprites/Default")) { name = "Palm_Sky", hideFlags = HideFlags.DontSave, renderQueue = 2900 });

            RobeMeshes = new Mesh[Robes.Length];
            SleeveMeshes = new Mesh[Robes.Length];
            for (int i = 0; i < Robes.Length; i++)
            {
                RobeMeshes[i] = Own(MakeRobe(Robes[i], i == Robes.Length - 1));
                SleeveMeshes[i] = Own(new Shape().Cylinder(Robes[i], 0.075f, 0.085f, 1f, Vector3.zero, Quaternion.identity, 10).Build("Palm_Sleeve"));
            }
            Head = Own(MakeHead(false, false));
            HeadSquint = Own(MakeHead(false, true));
            BossHead = Own(MakeHead(true, false));
            BossHeadSquint = Own(MakeHead(true, true));
            PinchedCheek = Own(new Shape().Ball(Pinched, 0.17f, Vector3.zero, Vector3.one, 14).Build("Palm_Cheek"));
            RacerCheek = Own(MakeRacerCheek());
            Palms = new[] { Own(MakePalm(-1)), Own(MakePalm(1)) };
            BoardMesh = Own(new Shape()
                .Box(Gold, new Vector3(2.3f, 1.16f, 0.08f), Vector3.zero)
                .Box(Board, new Vector3(2.14f, 1.0f, 0.02f), new Vector3(0f, 0f, 0.045f)).Build("Palm_Board"));
            Question = Own(MakeQuestion());
            Gate = Own(MakeGate());
            FloorMesh = Own(MakeFloor());
            SkyMesh = Own(MakeSky());
            var confetti = new[] { "#ffe2ad", "#ff6a3d", "#ffffff", "#d06b9c" };
            Confetti = new Mesh[confetti.Length];
            for (int i = 0; i < confetti.Length; i++)
                Confetti[i] = Own(new Shape().Box(confetti[i], new Vector3(0.42f, 0.36f, 0.03f), Vector3.zero).Build("Palm_Confetti"));
        }

        /// <summary>몇 번째 제자의 도복인가.</summary>
        public static int RobeOf(int pupil, int height) => pupil == height - 1 ? Robes.Length - 1 : Mathf.Min(pupil / 10, Robes.Length - 2);

        private T Own<T>(T o) where T : Object
        {
            owned.Add(o);
            return o;
        }

        public void Dispose()
        {
            foreach (var o in owned) BrickWallLook.Kill(o);
            owned.Clear();
        }

        // ---------------------------------------------------------------- 도형

        private static Mesh MakeRobe(string robe, bool boss)
        {
            var s = new Shape();
            s.Cylinder(robe, 0.2f, 0.33f, 0.5f, new Vector3(0f, 0.52f, 0f), Quaternion.identity, 18);
            s.Cylinder(boss ? Gold : "#3a2622", 0.315f, 0.335f, 0.09f, new Vector3(0f, 0.5f, 0f), Quaternion.identity, 18);
            foreach (int k in new[] { -1, 1 })
                s.Cylinder("#3a2a3c", 0.09f, 0.1f, 0.3f, new Vector3(k * 0.14f, 0.16f, 0f), Quaternion.identity, 10);
            return s.Build("Palm_Robe");
        }

        private static Mesh MakeHead(bool boss, bool squint)
        {
            var s = new Shape();
            s.Ball(Skin, 0.42f, Vector3.zero, Vector3.one, 22);
            foreach (float x in new[] { -0.09f, 0f, 0.09f }) s.Ball("#8a5a44", 0.025f, new Vector3(x, 0.36f, 0.2f), Vector3.one, 6);
            s.Cylinder(boss ? Gold : "#5b4638", 0.402f, 0.418f, 0.075f, new Vector3(0f, 0.14f, 0f), PalmMotion.Turn(-0.12f, 0f, 0f), 22, false);
            foreach (int k in new[] { -1, 1 })
            {
                s.Ball(Ink, 0.055f, new Vector3(k * 0.15f, 0f, 0.385f), squint ? new Vector3(1.3f, 0.35f, 0.5f) : new Vector3(0.85f, 1.35f, 0.5f), 10);
                s.Box(Ink, new Vector3(0.17f, 0.035f, 0.03f), new Vector3(k * 0.16f, 0.13f, 0.4f), PalmMotion.Turn(0f, 0f, k * (squint ? -0.3f : 0.28f)));
            }
            s.Box(Mouth, squint ? new Vector3(0.2f, 0.06f, 0.03f) : new Vector3(0.12f, 0.025f, 0.03f), new Vector3(0f, -0.17f, 0.385f));
            if (boss) s.Cylinder("#f3efe6", 0f, 0.2f, 0.62f, new Vector3(0f, -0.42f, 0.27f), PalmMotion.Turn(Mathf.PI, 0f, 0f), 12);
            return s.Build("Palm_Head");
        }

        //  손바닥(지름 1.2 m) + 손가락 넷 + 바깥쪽 엄지. 가운데 어두운 판에 색 이름이 얹힌다.
        private static Mesh MakePalm(int side)
        {
            var s = new Shape();
            s.Cylinder(PalmSkin, 0.6f, 0.56f, 0.2f, Vector3.zero, PalmMotion.Turn(Mathf.PI / 2f, 0f, 0f), 24);
            s.Cylinder(Board, 0.5f, 0.5f, 0.02f, new Vector3(0f, 0f, 0.1f), PalmMotion.Turn(Mathf.PI / 2f, 0f, 0f), 24);
            for (int i = 0; i < 4; i++)
            {
                float a = (i - 1.5f) * 0.3f;
                s.Cylinder(PalmSkin, 0.13f, 0.14f, 0.52f, new Vector3(Mathf.Sin(a) * 0.8f, Mathf.Cos(a) * 0.8f, 0f), PalmMotion.Turn(0f, 0f, -a), 12);
                s.Ball(PalmSkin, 0.13f, new Vector3(Mathf.Sin(a) * 1.06f, Mathf.Cos(a) * 1.06f, 0f), Vector3.one, 10);
            }
            s.Cylinder(PalmSkin, 0.13f, 0.15f, 0.46f, new Vector3(side * 0.66f, 0.1f, 0f), PalmMotion.Turn(0f, 0f, -side), 12);
            s.Ball(PalmSkin, 0.13f, new Vector3(side * 0.86f, 0.22f, 0f), Vector3.one, 10);
            return s.Build("Palm_Hand");
        }

        private static Mesh MakeQuestion()
        {
            var s = new Shape();
            const int steps = 14;
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Lerp(Mathf.PI, -Mathf.PI * 0.42f, i / (float)steps);
                s.Ball(Mark, 0.062f, new Vector3(Mathf.Cos(a) * 0.17f, 0.15f + Mathf.Sin(a) * 0.17f, 0f), new Vector3(1f, 1f, 0.3f), 8);
            }
            for (int i = 0; i < 4; i++) s.Ball(Mark, 0.062f, new Vector3(0.05f - i * 0.016f, -0.03f - i * 0.045f, 0f), new Vector3(1f, 1f, 0.3f), 8);
            s.Ball(Mark, 0.07f, new Vector3(0f, -0.32f, 0f), new Vector3(1f, 1f, 0.3f), 8);
            return s.Build("Palm_Question");
        }

        private static Mesh MakeGate()
        {
            var s = new Shape();
            foreach (int k in new[] { -1, 1 })
            {
                s.Cylinder("#7c3b2c", 0.38f, 0.42f, 7f, new Vector3(k * 13.5f, 3.5f, 0f), Quaternion.identity, 12);
                s.Ball("#ffe2ad", 0.55f, new Vector3(k * 12.2f, 4.6f, 0f), new Vector3(1f, 0.8f, 1f), 14);
            }
            s.Box("#5b2b25", new Vector3(31f, 0.55f, 0.8f), new Vector3(0f, 7.1f, 0f));
            s.Box("#7c3b2c", new Vector3(28f, 0.35f, 0.5f), new Vector3(0f, 6f, 0f));
            return s.Build("Palm_Gate");
        }

        public const float TileLoop = 8f;

        private static Mesh MakeFloor()
        {
            var b = new BrickWallLook.Builder();
            const float x = 48f, near = -14f, far = 82f;
            int a = b.Vertex(new Vector3(-x, 0f, near), Vector3.up, new Vector2(-x, near) / TileLoop);
            b.Vertex(new Vector3(x, 0f, near), Vector3.up, new Vector2(x, near) / TileLoop);
            b.Vertex(new Vector3(x, 0f, far), Vector3.up, new Vector2(x, far) / TileLoop);
            b.Vertex(new Vector3(-x, 0f, far), Vector3.up, new Vector2(-x, far) / TileLoop);
            b.Quad(a, a + 1, a + 2, a + 3, Vector3.up);
            return b.Build("Palm_Floor");
        }

        /// <summary>안개도 이 색이라 바닥 끝이 하늘과 이어진다.</summary>
        public static readonly Color Horizon = BrickWallLook.Hex("#ffd9a0");

        //  해 질 녘 하늘 띠 + 먼 산. 색은 정점에 넣는다.
        private static Mesh MakeSky()
        {
            var b = new BrickWallLook.Builder();
            const float w = 130f, z = 84f;
            Color top = BrickWallLook.Hex("#f08a5d");
            void Band(float y0, Color c0, float y1, Color c1)
            {
                b.Paint = c0;
                int s = b.Vertex(new Vector3(-w, y0, z), Vector3.back, Vector2.zero);
                b.Vertex(new Vector3(w, y0, z), Vector3.back, Vector2.zero);
                b.Paint = c1;
                b.Vertex(new Vector3(w, y1, z), Vector3.back, Vector2.zero);
                b.Vertex(new Vector3(-w, y1, z), Vector3.back, Vector2.zero);
                b.Quad(s, s + 1, s + 2, s + 3, Vector3.back);
            }
            Band(-60f, Horizon, 2f, Horizon);
            Band(2f, Horizon, 46f, top);
            Band(46f, top, 90f, top);
            var hills = new[] { "#e0966f", "#d58a6c", "#e6a57c" };
            for (int i = 0; i < 13; i++)
            {
                float x = -72f + i * 12f, h = 8f + i % 4 * 3.6f, half = 10f + i % 3 * 4f;
                b.Paint = BrickWallLook.Hex(hills[i % 3]);
                int s = b.Vertex(new Vector3(x - half, -1f, z - 1f - i % 2), Vector3.back, Vector2.zero);
                b.Vertex(new Vector3(x + half, -1f, z - 1f - i % 2), Vector3.back, Vector2.zero);
                b.Paint = Color.Lerp(BrickWallLook.Hex(hills[i % 3]), top, 0.25f);
                b.Vertex(new Vector3(x, h, z - 1f - i % 2), Vector3.back, Vector2.zero);
                b.Tri(s, s + 1, s + 2, Vector3.back);
            }
            return b.Build("Palm_Sky");
        }

        // ---------------------------------------------------------------- 텍스처

        private static Texture2D MakePalette()
        {
            var tex = new Texture2D(Palette.Length, 1, TextureFormat.RGBA32, false)
            { name = "Palm_Palette", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int i = 0; i < Palette.Length; i++) tex.SetPixel(i, 0, BrickWallLook.Hex(Palette[i]));
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D MakeTiles()
        {
            const int size = 256, tile = size / 4;
            var tones = new[] { "#cbb7a0", "#c2ad96", "#d2bfa9" };
            var line = BrickWallLook.Hex("#ab957f");
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int cx = x / tile, cy = y / tile, ix = x % tile, iy = y % tile;
                    bool edge = ix < 2 || iy < 2 || ix >= tile - 2 || iy >= tile - 2;
                    px[y * size + x] = edge ? line : BrickWallLook.Hex(tones[(cx * 5 + cy * 7 + cx * cy) % 3]);
                }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            { name = "Palm_Tiles", wrapMode = TextureWrapMode.Repeat, anisoLevel = 8, hideFlags = HideFlags.DontSave };
            tex.SetPixels(px);
            tex.Apply(true, true);
            return tex;
        }

        private static Vector2 PaletteUv(string color)
        {
            int i = System.Array.IndexOf(Palette, color);
            if (i < 0) throw new System.ArgumentException("색판에 없는 색: " + color);
            return new Vector2((i + 0.5f) / Palette.Length, 0.5f);
        }

        /// <summary>시안 좌표로 원시 도형을 쌓아 메시 하나로 만든다.</summary>
        private sealed class Shape
        {
            private readonly BrickWallLook.Builder b = new BrickWallLook.Builder();

            private int Add(Vector3 p, Vector3 n, Vector2 uv) => b.Vertex(PalmMotion.Pos(p), PalmMotion.Pos(n).normalized, uv);

            public Shape Ball(string color, float r, Vector3 at, Vector3 scale, int lon)
            {
                var uv = PaletteUv(color);
                int lat = Mathf.Max(4, lon * 3 / 4), start = b.Count;
                for (int j = 0; j <= lat; j++)
                {
                    float t = j * Mathf.PI / lat;
                    for (int i = 0; i <= lon; i++)
                    {
                        float a = i * Mathf.PI * 2f / lon;
                        var n = new Vector3(Mathf.Sin(t) * Mathf.Cos(a), Mathf.Cos(t), Mathf.Sin(t) * Mathf.Sin(a));
                        Add(at + Vector3.Scale(n * r, scale), new Vector3(n.x / scale.x, n.y / scale.y, n.z / scale.z), uv);
                    }
                }
                for (int j = 0; j < lat; j++)
                    for (int i = 0; i < lon; i++)
                    {
                        int p = start + j * (lon + 1) + i, q = p + lon + 1;
                        var facing = b.Normal(p) + b.Normal(p + 1) + b.Normal(q) + b.Normal(q + 1);
                        if (j > 0) b.Tri(p, p + 1, q + 1, facing);
                        if (j < lat - 1) b.Tri(p, q + 1, q, facing);
                    }
                return this;
            }

            /// <summary>y축 원기둥(위 반지름 0이면 원뿔).</summary>
            public Shape Cylinder(string color, float top, float bottom, float height, Vector3 at, Quaternion turn, int seg, bool caps = true)
            {
                var uv = PaletteUv(color);
                float h = height * 0.5f, slope = (bottom - top) / height;
                int start = b.Count;
                for (int i = 0; i <= seg; i++)
                {
                    float a = i * Mathf.PI * 2f / seg;
                    var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var n = turn * (d + Vector3.up * slope);
                    Add(at + turn * (d * bottom + Vector3.down * h), n, uv);
                    Add(at + turn * (d * top + Vector3.up * h), n, uv);
                }
                for (int i = 0; i < seg; i++)
                {
                    int p = start + i * 2;
                    b.Quad(p, p + 2, p + 3, p + 1, b.Normal(p) + b.Normal(p + 2));
                }
                if (!caps) return this;
                foreach (int k in new[] { -1, 1 })
                {
                    float r = k > 0 ? top : bottom;
                    if (r <= 0f) continue;
                    var n = turn * (Vector3.up * k);
                    int c = Add(at + n * h, n, uv);
                    for (int i = 0; i <= seg; i++)
                    {
                        float a = i * Mathf.PI * 2f / seg;
                        Add(at + turn * new Vector3(Mathf.Cos(a) * r, k * h, Mathf.Sin(a) * r), n, uv);
                    }
                    for (int i = 0; i < seg; i++) b.Tri(c, c + 1 + i, c + 2 + i, b.Normal(c));
                }
                return this;
            }

            public Shape Box(string color, Vector3 size, Vector3 at) => Box(color, size, at, Quaternion.identity);

            public Shape Box(string color, Vector3 size, Vector3 at, Quaternion turn)
            {
                var uv = PaletteUv(color);
                for (int axis = 0; axis < 3; axis++)
                    foreach (int sign in new[] { -1, 1 })
                    {
                        var n = Vector3.zero;
                        n[axis] = sign;
                        int ua = (axis + 1) % 3, va = (axis + 2) % 3, start = b.Count;
                        for (int c = 0; c < 4; c++)
                        {
                            var p = Vector3.zero;
                            p[axis] = sign * size[axis] * 0.5f;
                            p[ua] = (c == 1 || c == 2 ? 0.5f : -0.5f) * size[ua];
                            p[va] = (c >= 2 ? 0.5f : -0.5f) * size[va];
                            Add(at + turn * p, turn * n, uv);
                        }
                        b.Quad(start, start + 1, start + 2, start + 3, b.Normal(start));
                    }
                return this;
            }

            public Mesh Build(string name) => b.Build(name);
        }
    }
}
