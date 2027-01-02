using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LOP
{
    /// <summary>장독 와장창 그림이 함께 쓰는 치수(m). 탑 뿌리는 바닥 가운데, 선수는 -z에 서고 화면 오른쪽이 +x다.</summary>
    public static class BrickJarShape
    {
        public const float JarHeight = 0.74f, JarRadius = 0.64f;
        public const float BigHeight = 1.7f, BigRadius = 1.12f;
        public const float SmallRadius = 0.42f, SmallGap = 0.42f;
        /// <summary>받침 윗면 높이.</summary>
        public const float Pedestal = 1.35f;
        /// <summary>한 번에 보이는 장독 수.</summary>
        public const int VisibleJars = 7;
        /// <summary>작은 장독 가운데의 좌우 자리.</summary>
        public const float SmallX = JarRadius + SmallGap;

        /// <summary>-1 왼쪽, +1 오른쪽.</summary>
        public static int Side(int dir) => dir == 0 ? -1 : 1;
    }

    /// <summary>답 색의 이름과 글씨색. 앞 다섯은 늘, 뒤 셋(주황·보라·분홍)은 가끔 나온다.</summary>
    public static class BrickJarInk
    {
        private static readonly string[] Names = { "빨강", "노랑", "파랑", "초록", "하양", "주황", "보라", "분홍" };
        private static readonly string[] Hexes = 
        {
            "#f53931", "#fef133", "#49a5f7", "#33dd87", "#ffffff", "#fd9b25", "#8d4cff", "#ff7abd",
        };
        private static readonly Color[] Colors = Array.ConvertAll(Hexes, BrickWallLook.Hex);

        public static string Name(int ink) => Names[Wrap(ink)];
        public static string Html(int ink) => Hexes[Wrap(ink)];
        public static Color Of(int ink) => Colors[Wrap(ink)];

        private static int Wrap(int ink) => ((ink % Names.Length) + Names.Length) % Names.Length;
    }

    /// <summary>장독 와장창의 메시·재질·그림을 한 벌 만들어 모든 자리가 나눠 쓴다. 다 쓰면 <see cref="Dispose"/>.</summary>
    public sealed class BrickJarLook : IDisposable
    {
        /// <summary>큰 장독 속 도깨비 빛 — 단계마다 색이 늘어 소용돌이친다.</summary>
        public Mesh[] CoreHues;
        public Mesh Jar, SmallJar, Plate, SmallPlate, Core, Quad, Rays;
        public Mesh PedestalBase, PedestalStep, PedestalColumn, PedestalBand, PedestalTop, PedestalRim, Cube;
        public Mesh HammerBody, HammerBellows, HammerCap, HammerBand, Stick, Grip, Knob, Star;
        /// <summary>큰 장독에서 쏟아지는 엽전(가운데 구멍).</summary>
        public Mesh Coin;
        /// <summary>큰 장독 조각을 다 맞춰 한 덩어리로 만든 것.</summary>
        public Mesh BigWhole;
        public BrickJarMeshes.Piece[] JarPieces, JarPiecesFine, BigPieces, SmallPieces;

        /// <summary>장독 유약 셋(0 줄무늬 짝 / 1 옆 장독 / 2 가운데 장독)과 큰 장독.</summary>
        public Material[] Glaze;
        public Material BigGlaze, SmallGlaze, CenterGlaze;
        public Material Iron, Gold, CoreGlow, PlateFrame, SmallPlateFrame, Halo, RayGlow, Trail;
        /// <summary>카메라를 보는 빛 판의 재질.</summary>
        public Material Glow, Burst, Flare, Ring, Ray, Tail, CoreHue, CoreHeat, Lines;
        public Material Dust, Spark, Chip, Confetti;

        private readonly List<Object> owned = new List<Object>();
        private readonly Dictionary<string, Material> tints = new Dictionary<string, Material>();
        private Material carved;
        private readonly Shader glazeShader, fxShader, frameShader;

        public BrickJarLook()
        {
            glazeShader = Resources.Load<Shader>("Shaders/LOPJarGlaze");
            fxShader = Resources.Load<Shader>("Shaders/LOPJarFx");
            frameShader = Resources.Load<Shader>("Shaders/LOPJarFrame");
            BuildMeshes();
            BuildMaterials();
        }

        public void Dispose()
        {
            foreach (var o in owned) BrickWallLook.Kill(o);
            owned.Clear();
            tints.Clear();
        }

        /// <summary>만들어 둔 모양과 재질 모두(미리 그려 두기용).</summary>
        public IEnumerable<Mesh> Meshes => owned.OfType<Mesh>();
        public IEnumerable<Material> Materials => owned.OfType<Material>();

        private T Own<T>(T o) where T : Object
        {
            o.hideFlags = HideFlags.DontSave;
            owned.Add(o);
            return o;
        }

        // ── 메시 ─────────────────────────────────────────

        private void BuildMeshes()
        {
            const float R = BrickJarShape.JarRadius, H = BrickJarShape.JarHeight;
            var profile = BrickJarMeshes.JarProfile(R, H);
            //  온전한 장독만 배에 도톰한 띠를 두른다.
            var belted = (Vector2[])profile.Clone();
            for (int i = 0; i < belted.Length; i++)
                if (Mathf.Abs(belted[i].y / H - 0.74f) < 0.02f) belted[i].x += 0.02f;
            Jar = Own(BrickJarMeshes.Lathe("Jar", belted, 40, true, H * 0.60f, H * 0.73f));
            JarPieces = Own(BrickJarMeshes.Shatter(profile, 9, 3, 0.05f, 3));
            JarPiecesFine = Own(BrickJarMeshes.Shatter(profile, 9, 3, 0.05f, 9));
            BigPieces = Own(BrickJarMeshes.Shatter(
                BrickJarMeshes.JarProfile(BrickJarShape.BigRadius, BrickJarShape.BigHeight), 12, 5, 0.10f, 21));
            BigWhole = Own(BrickJarMeshes.Whole("BigWhole", BigPieces));
            Coin = Own(BrickJarMeshes.Lathe("JarCoin", new[]
            {
                new Vector2(0.055f, 0.035f), new Vector2(0.055f, 0f), new Vector2(0.15f, 0f), new Vector2(0.165f, 0.0175f),
                new Vector2(0.15f, 0.035f), new Vector2(0.055f, 0.035f),
            }, 18, false));
            var small = BrickJarMeshes.JarProfile(BrickJarShape.SmallRadius, H);
            SmallJar = Own(BrickJarMeshes.Lower(BrickJarMeshes.Lathe("SmallJar", small, 32, true, H * 0.62f, H * 0.73f), H * 0.5f));
            SmallPieces = Own(BrickJarMeshes.Shatter(small, 6, 2, 0.045f, 5));
            Plate = Own(BrickJarMeshes.Curved(R + 0.035f, 1.16f, 0.46f));
            SmallPlate = Own(BrickJarMeshes.Curved(BrickJarShape.SmallRadius + 0.03f, 0.74f, 0.40f));
            Quad = Own(BrickJarMeshes.Quad());
            Rays = Own(BrickJarMeshes.Rays(12));
            Core = Own(BrickJarMeshes.Turned("JarCore", 5, 24, 0f,
                new Vector2(0.01f, -1f), new Vector2(0.7f, -0.7f), new Vector2(1f, 0f), new Vector2(0.7f, 0.7f), new Vector2(0.01f, 1f)));
            //  빛 재질은 꼭짓점 색을 곱한다 — 장독 영역 번호가 남아 있으면 빨갛게 물든다.
            var white = new Color[Core.vertexCount];
            for (int i = 0; i < white.Length; i++) white[i] = Color.white;
            Core.colors = white;
            CoreHues = new Mesh[BrickJarTiming.TopGlow];
            for (int grade = 1; grade <= CoreHues.Length; grade++) CoreHues[grade - 1] = Own(Swirl(Core, grade));

            Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            PedestalBase = Own(Drum("PedestalBase", 1.05f, 0.17f, 0.05f));
            PedestalStep = Own(Drum("PedestalStep", 0.93f, 0.13f, 0.04f));
            //  구름 무늬를 두르는 몸통 — 옆선이 곧아야 무늬가 늘어나지 않는다.
            PedestalColumn = Own(BrickJarMeshes.Lathe("PedestalColumn", new[] { new Vector2(0.80f, 0f), new Vector2(0.76f, 1f) }, 40, false));
            PedestalBand = Own(Drum("PedestalBand", 0.81f, 0.1f, 0.02f));
            PedestalTop = Own(Drum("PedestalTop", 0.96f, 0.16f, 0.05f));
            PedestalRim = Own(Drum("PedestalRim", 0.90f, 0.08f, 0.02f));

            HammerBody = Own(BrickJarMeshes.Turned("HammerBody", 5, 48, 0.35f,
                new Vector2(0.30f, 0f), new Vector2(0.40f, 0.04f), new Vector2(0.45f, 0.16f), new Vector2(0.465f, 0.35f),
                new Vector2(0.45f, 0.54f), new Vector2(0.40f, 0.66f), new Vector2(0.30f, 0.70f)));
            HammerBellows = Own(BrickJarMeshes.Turned("HammerBellows", 4, 44, 0f,
                new Vector2(0.34f, 0f), new Vector2(0.44f, 0.035f), new Vector2(0.47f, 0.075f), new Vector2(0.44f, 0.115f), new Vector2(0.40f, 0.135f),
                new Vector2(0.44f, 0.155f), new Vector2(0.47f, 0.195f), new Vector2(0.44f, 0.235f), new Vector2(0.34f, 0.27f)));
            HammerCap = Own(BrickJarMeshes.Turned("HammerCap", 5, 44, 0f,
                new Vector2(0.40f, 0f), new Vector2(0.475f, 0.03f), new Vector2(0.49f, 0.08f), new Vector2(0.45f, 0.135f),
                new Vector2(0.32f, 0.17f), new Vector2(0.04f, 0.185f)));
            //  튕겨 나갈 때 속이 보이므로 뚜껑 없는 고리로 만든다.
            HammerBand = Own(BrickJarMeshes.Lathe("HammerBand", new[]
            {
                new Vector2(0.84f, -0.06f), new Vector2(0.96f, -0.06f), new Vector2(1f, -0.02f), new Vector2(1f, 0.02f),
                new Vector2(0.96f, 0.06f), new Vector2(0.84f, 0.06f), new Vector2(0.84f, -0.06f),
            }, 38, false));
            Stick = Own(BrickJarMeshes.Lathe("Stick", new[] { new Vector2(0.045f, 0f), new Vector2(0.05f, 0.5f), new Vector2(0.055f, 1f) }, 12, true));
            Grip = Own(Drum("Grip", 0.066f, 0.22f, 0.02f, 12));
            Knob = Own(BrickJarMeshes.RoundBox(Vector3.one * 0.24f, 0.119f));
            Star = Own(BrickJarMeshes.PuffStar());
        }

        private BrickJarMeshes.Piece[] Own(BrickJarMeshes.Piece[] pieces)
        {
            foreach (var p in pieces) Own(p.Mesh);
            return pieces;
        }

        //  모서리를 깎은 납작한 원기둥
        private static Mesh Drum(string name, float radius, float height, float bevel, int segments = 38) =>
            BrickJarMeshes.Lathe(name, new[]
            {
                new Vector2(radius - bevel, 0f), new Vector2(radius - bevel * 0.3f, bevel * 0.3f), new Vector2(radius, bevel),
                new Vector2(radius, height - bevel), new Vector2(radius - bevel * 0.3f, height - bevel * 0.3f), new Vector2(radius - bevel, height),
            }, segments, true);

        // ── 재질 ─────────────────────────────────────────

        private void BuildMaterials()
        {
            Glaze = new[] { Glazed("#a4582f", "#e3a671"), Glazed("#c17637", "#ecb67c"), Glazed("#80432f", "#d99a69") };
            SmallGlaze = Glaze[1];
            CenterGlaze = Glaze[2];
            BigGlaze = Glazed("#9a4f2c", "#e2a36c");
            Iron = Plain("#98a2b8", "#5d6488", 1.7f);
            Gold = Plain("#ffd640", "#7d6690", 0.6f);

            PlateFrame = Own(new Material(frameShader));
            PlateFrame.SetVector("_Size", new Vector4(1.16f, 0.46f, 0.11f, 0.042f));
            SmallPlateFrame = Own(new Material(PlateFrame));
            SmallPlateFrame.SetVector("_Size", new Vector4(0.78f, 0.42f, 0.10f, 0.028f));
            SmallPlateFrame.SetFloat("_Fill", 1f);
            SmallPlateFrame.SetColor("_On", BrickWallLook.Hex("#ffe2a0"));

            CoreGlow = Fx(new Color(1.15f, 0.30f, 0.05f, 1f), false, null, 2450);
            CoreGlow.SetFloat("_Cull", 2f);
            CoreHue = Fx(Color.white, false, null, 2451);
            CoreHue.SetFloat("_Cull", 2f);

            var dot = Own(BrickJarTextures.Dot());
            var burst = Own(BrickJarTextures.Burst());
            Halo = Fx(new Color(1.5f, 0.75f, 0.16f, 0.75f), true, dot, 2960);
            RayGlow = Fx(new Color(1.7f, 1.0f, 0.3f, 0.55f), true, burst, 2960);
            Trail = Fx(new Color(1.7f, 1.0f, 0.3f, 0.55f), true, null, 3020);
            Glow = Fx(Color.white, true, Own(BrickJarTextures.Glow()), 3040);
            CoreHeat = Fx(new Color(1.7f, 1.35f, 0.9f, 1f), true, dot, 2452);
            Burst = Fx(Color.white, true, burst, 3040);
            Flare = Fx(Color.white, true, Own(BrickJarTextures.Flare()), 3040);
            Ring = Fx(Color.white, true, Own(BrickJarTextures.Ring()), 3040);
            //  색이 하얗게 날아가지 않게 더하지 않고 덮는다.
            Ray = Fx(Color.white, false, Own(BrickJarTextures.Beams()), 2990);
            Tail = Fx(Color.white, false, null, 2995);
            Lines = Fx(Color.white, true, Own(BrickJarTextures.Lines()), 3050);
            Dust = Fx(Color.white, false, Own(BrickJarTextures.Cloud()), 3005);
            Dust.SetFloat("_Erode", 1f);
            Spark = Fx(new Color(2f, 1.6f, 0.9f, 1f), true, dot, 3000);
            Chip = Fx(Color.white, false, Own(BrickJarTextures.Diamond()), 3000);
            Confetti = Fx(Color.white, false, null, 3000);
        }

        private Material Glazed(string body, string clay)
        {
            var m = Own(new Material(glazeShader));
            m.SetFloat("_UseRegions", 1f);
            m.SetColor("_TopColor", BrickWallLook.Hex(body));
            m.SetColor("_SkinColor", BrickWallLook.Hex(clay));
            m.SetColor("_SleeveColor", BrickWallLook.Hex("#e9c793"));
            m.SetFloat("_Gloss", 1f);
            m.SetColor("_ShadowColor", BrickWallLook.Hex("#7d6690"));
            m.SetColor("_OutlineColor", BrickWallLook.Hex("#22121c"));
            m.SetFloat("_OutlineWidth", 1.9f);
            m.SetFloat("_RimStrength", 0.3f);
            m.SetColor("_RimColor", BrickWallLook.Hex("#ffd9a8"));
            return m;
        }

        /// <summary>한 색짜리 반들반들한 재질(망치·무쇠).</summary>
        public Material Plain(string color, string shadow, float gloss)
        {
            string key = color + shadow + gloss;
            if (tints.TryGetValue(key, out var m)) return m;
            m = Glazed(color, color);
            m.SetFloat("_UseRegions", 0f);
            m.SetColor("_BaseColor", BrickWallLook.Hex(color));
            m.SetColor("_ShadowColor", BrickWallLook.Hex(shadow));
            m.SetFloat("_Gloss", gloss);
            tints[key] = m;
            return m;
        }

        /// <summary>구름 무늬를 새긴 받침대 몸통.</summary>
        public Material Carved()
        {
            if (carved != null) return carved;
            carved = Own(new Material(Toon(Color.white)) { name = "JarStandCarved" });
            carved.SetTexture("_BaseMap", BrickStagePlace.Picture("Carve"));
            carved.SetTextureScale("_BaseMap", new Vector2(3f, 1f));
            return carved;
        }

        /// <summary>받침대용 툰 재질.</summary>
        public Material Toon(Color color)
        {
            string key = "toon" + ColorUtility.ToHtmlStringRGB(color);
            if (tints.TryGetValue(key, out var m)) return m;
            m = Own(BrickWallLook.Toon("JarStand", color));
            if (m.HasProperty("_OutlineWidth")) m.SetFloat("_OutlineWidth", 1.6f);
            if (m.HasProperty("_OutlineColor")) m.SetColor("_OutlineColor", BrickWallLook.Hex("#2a1c30"));
            if (m.HasProperty("_ShadowColor")) m.SetColor("_ShadowColor", BrickWallLook.Hex("#8f7fae"));
            tints[key] = m;
            return m;
        }

        private static Mesh Swirl(Mesh core, int grade)
        {
            var mesh = Object.Instantiate(core);
            mesh.name = "JarCoreHue" + grade;
            var at = mesh.vertices;
            var colors = new Color[at.Length];
            int hues = BrickJarFx.HueCount(grade);
            for (int i = 0; i < at.Length; i++)
            {
                float turn = Mathf.Repeat(Mathf.Atan2(at[i].x, at[i].z) / (Mathf.PI * 2f) + at[i].y * 0.18f, 1f) * hues;
                int k = Mathf.FloorToInt(turn);
                colors[i] = Color.Lerp(BrickJarFx.Hue(k, grade), BrickJarFx.Hue(k + 1, grade), Mathf.SmoothStep(0f, 1f, turn - k));
            }
            mesh.colors = colors;
            return mesh;
        }

        private Material Fx(Color color, bool additive, Texture2D map, int queue)
        {
            var m = Own(new Material(fxShader));
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Dst", additive ? 1f : 10f);
            if (map != null) m.SetTexture("_BaseMap", map);
            m.renderQueue = queue;
            return m;
        }
    }
}
