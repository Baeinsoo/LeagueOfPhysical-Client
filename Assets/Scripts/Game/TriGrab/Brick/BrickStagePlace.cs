using System;
using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 장독 와장창이 열리는 곳 — 달 뜬 이른 밤, 도깨비 마을에 세운 리그 경기장. 바닥, 난간, 관중석, 돌문과 전광판, 조명탑, 하늘을 인원수에 맞춰 짓는다.
    /// 자리는 모두 내 자리 쪽이 +z인 뿌리 안에서 잡고, 내 쪽(카메라 쪽)은 비운다.
    /// 색이 다른 돌·나무·쇠는 작은 색판 그림의 칸을 가리키게 해 한 메시, 한 재질로 묶는다(폰에서 한 번에 그린다).
    /// </summary>
    public sealed class BrickStagePlace : IDisposable
    {
        public const string Folder = "TriGrab/Stage/";

        /// <summary>관중석: 탑 반지름에서 이만큼 바깥에서 시작해 네 단 오른다.</summary>
        public const float StandStart = 4.1f, StandStep = 0.75f;
        public const int StandRows = 4;
        private const float StandBase = 0.35f, StandRise = 0.42f;
        /// <summary>카메라 쪽을 비우는 반각(라디안).</summary>
        public const float CameraGap = 0.62f;

        /// <summary>돌문 방향(뿌리 안 각도, 화면 오른쪽 건너편)과 돌문이 차지하는 반각.</summary>
        public const float GateAngle = -2.09f, GateHalfAngle = 0.25f;
        private const float GateOut = 4.0f, GateTop = 2.98f;
        //  1등 탑이 돌문과 이만큼 가까우면 끝 카메라가 돌문 뒤에 선다.
        private const float GateBlocks = 0.65f;

        private static readonly float[] TowerAngles = { 2.02f, 2.86f, -2.75f, -1.72f };
        private const float TowerOut = 9.2f, TowerHeight = 3.3f, PanelY = 4.2f;
        private const float BeamAlpha = 0.07f, PoolAlpha = 0.10f, BeamSpread = 0.14f, LampSway = 0.35f;

        private const float SkyRadius = 30f, SkyBottom = -2.2f, SkyTop = 21.8f, FloorTile = 8f;
        //  선수 소개 때 카메라와 선수가 관중석 바깥까지 물러나므로 그 발밑까지 깐다.
        private const float FloorOut = 17f;

        private enum Ink { Stone, StoneLight, StoneDark, StoneDeep, Wood, Iron, White, Gold, Lamp, Flame, FlameCore }

        private static readonly Color[] Inks =
        {
            BrickWallLook.Hex("#8b95bf"), BrickWallLook.Hex("#a4add2"), BrickWallLook.Hex("#6a74a1"), BrickWallLook.Hex("#4c5582"),
            BrickWallLook.Hex("#8a664e"), BrickWallLook.Hex("#41476b"), BrickWallLook.Hex("#eef1fb"), BrickWallLook.Hex("#e2b552"),
            BrickWallLook.Hex("#fff0c4"), BrickWallLook.Hex("#4fd6e6"), BrickWallLook.Hex("#d8fbff"),
        };

        /// <summary>넓게 깔리는 돌·나무 색(시험용).</summary>
        public static IEnumerable<Color> CalmColors
        {
            get { for (var i = Ink.Stone; i <= Ink.Wood; i++) yield return Inks[(int)i]; }
        }

        private sealed class Lamp
        {
            public Vector3 Lens, Target, Side;
            public float Phase;
            public Transform Beam, Pool;
        }

        private readonly List<UnityEngine.Object> meshes = new List<UnityEngine.Object>();
        private readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        private readonly List<Lamp> lamps = new List<Lamp>();
        private readonly Transform[] flames = new Transform[2];
        private Transform node, gate;
        private bool gateHidden;
        private Material floor, paint, bright, cloth, board, gateSkin, sky, moon, beam, pool;
        private Mesh beamMesh, poolMesh, gateMesh;

        public int LampCount => lamps.Count;

        /// <summary>조명이 지금 비추는 바닥 자리(장식 뿌리 안, 시험용).</summary>
        public Vector3 LampAim(int lamp) => lamps[lamp].Pool.localPosition;

        private const float FocusIn = 0.35f, FocusOut = 0.7f, FocusSpread = 0.075f, FocusBeamAlpha = 0.42f, FocusPoolAlpha = 0.38f;
        private Vector3 focus, focusFrom;
        private float focusStart = -100f, focusEnd = -100f, closeFrom;

        /// <summary>조명을 모두 한 자리로 모은다. <paramref name="seconds"/> 뒤 제자리로 돌아간다.</summary>
        public void Focus(Vector3 at, float seconds, float now)
        {
            //  이미 모여 있었으면 그 자리, 그 세기에서 이어 간다.
            float close = CloseAt(now);
            focusFrom = close > 0f ? FocusAt(now) : at;
            closeFrom = close;
            focus = at;
            focusStart = now;
            focusEnd = now + seconds;
        }

        private float Arrived(float now) => Mathf.SmoothStep(0f, 1f, (now - focusStart) / FocusIn);

        private Vector3 FocusAt(float now) => Vector3.Lerp(focusFrom, focus, Arrived(now));

        //  얼마나 모였나(0 평소, 1 한 점).
        private float CloseAt(float now) =>
            Mathf.Min(Mathf.Lerp(closeFrom, 1f, Arrived(now)), Mathf.SmoothStep(0f, 1f, (focusEnd - now) / FocusOut));

        /// <summary>관중석 <paramref name="row"/>단 바닥 높이.</summary>
        public static float RowHeight(int row) => BrickWallArenaDecor.CourtY + StandBase + StandRise * (row + 1);

        /// <summary>번호 그림(4 x 2칸, 왼쪽 위가 첫 자리)에서 <paramref name="seat"/> 자리의 칸.</summary>
        public static Rect SeatCell(int seat)
        {
            int s = ((seat % 8) + 8) % 8;
            return new Rect(s % 4 * 0.25f, s < 4 ? 0.5f : 0f, 0.25f, 0.5f);
        }

        public static Texture2D Picture(string name) => Resources.Load<Texture2D>(Folder + name);

        /// <summary>배경용 툰 재질: 외곽선을 아예 그리지 않는다(ADR 0017).</summary>
        public static Material Calm(string name, Texture2D map) => Calm(name, map, Color.white);

        /// <summary>해가 노란빛이라 푸른 돌이 회색으로 죽는다 — 돌에 곱해 달밤 색을 되살린다.</summary>
        public static readonly Color MoonlitStone = new Color(1.07f, 1.14f, 1.34f);

        public static Material Calm(string name, Texture2D map, Color tint)
        {
            var m = BrickWallLook.Toon(name, tint, map);
            m.SetShaderPassEnabled("SRPDefaultUnlit", false);
            if (m.HasProperty("_ShadowColor")) m.SetColor("_ShadowColor", BrickWallLook.Hex("#8d92cf"));
            return m;
        }

        public void Build(Transform parent, int n)
        {
            Clear();
            if (paint == null) MakeMaterials();
            float rt = BrickWallSeats.TowerRadius(Mathf.Max(1, n));
            node = CardRushDraw.Node("Place", parent).transform;
            var root = node;

            Put("Floor", root, Keep(FloorMesh(rt + FloorOut)), floor, true);
            Put("Sky", root, Keep(SkyMesh(rt + FloorOut - 0.2f)), sky, false);
            BuildMoon(root, rt);

            var solid = new BrickWallLook.Builder();
            var glow = new BrickWallLook.Builder();
            var flags = new BrickWallLook.Builder();
            AddLines(solid, rt, Mathf.Max(1, n));
            AddCup(solid);
            AddStands(solid, rt + StandStart);
            AddRail(solid, flags, root, rt + StandStart - 0.14f);
            foreach (float a in TowerAngles) AddTower(solid, glow, flags, rt + TowerOut, a);
            Put("Solid", root, Keep(solid.Build("BrickStage_Solid")), paint, true);
            Put("Glow", root, Keep(glow.Build("BrickStage_Glow")), bright, false);
            Put("Flags", root, Keep(flags.Build("BrickStage_Flags")), cloth, true);
            BuildGate(root, rt);
            BuildBeams(root, rt);
            Animate(0f);
        }

        /// <summary>끝 카메라가 <paramref name="angle"/>(뿌리 안 각도) 탑을 볼 때 그 앞을 막는 돌문을 거둔다.</summary>
        public void ClearViewOf(float angle)
        {
            float d = angle - GateAngle;
            gateHidden = Mathf.Abs(Mathf.Atan2(Mathf.Sin(d), Mathf.Cos(d))) < GateBlocks;
            if (gate != null) gate.gameObject.SetActive(!gateHidden);
        }

        /// <summary>도깨비불이 일렁이고 조명이 천천히 흔들린다.</summary>
        public void Animate(float now, Vector3? eye = null)
        {
            for (int i = 0; i < flames.Length; i++)
                if (flames[i] != null) flames[i].localScale = new Vector3(1f, 1f + 0.14f * Mathf.Sin(now * 5.3f + i * 2.1f) + 0.06f * Mathf.Sin(now * 11.7f + i), 1f);
            float close = CloseAt(now), spread = Mathf.Lerp(BeamSpread, FocusSpread, close);
            Fade(beam, Mathf.Lerp(BeamAlpha, FocusBeamAlpha, close));
            Fade(pool, Mathf.Lerp(PoolAlpha, FocusPoolAlpha, close));
            foreach (var l in lamps)
            {
                var target = Vector3.Lerp(l.Target + l.Side * (Mathf.Sin(now * 0.45f + l.Phase) * LampSway), FocusAt(now), close);
                var d = target - l.Lens;
                float length = d.magnitude, radius = length * spread;
                l.Beam.localPosition = l.Lens;
                var face = eye.HasValue ? Vector3.ProjectOnPlane(node.InverseTransformPoint(eye.Value) - l.Lens, d) : Vector3.zero;
                l.Beam.localRotation = face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face, -d) : Quaternion.FromToRotation(Vector3.down, d);
                l.Beam.localScale = new Vector3(radius * 1.3f, length, 1f);
                l.Pool.localPosition = target + Vector3.up * 0.008f;
                float wide = radius * Mathf.Lerp(1.05f, 2.1f, close);
                l.Pool.localScale = new Vector3(wide, 1f, wide);
            }
        }

        private static void Fade(Material material, float alpha)
        {
            if (material == null) return;
            var c = material.color;
            if (Mathf.Approximately(c.a, alpha)) return;
            c.a = alpha;
            material.color = c;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", c);
        }

        // ── 재질 ─────────────────────────────────────────

        private void MakeMaterials()
        {
            var swatch = Own(new Texture2D(Inks.Length, 1, TextureFormat.RGBA32, false) { name = "BrickStage_Ink", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave });
            swatch.SetPixels(Inks);
            swatch.Apply(false, true);

            floor = Own(Calm("BrickStage_Floor", Picture("Floor"), MoonlitStone));
            paint = Own(Calm("BrickStage_Paint", swatch, MoonlitStone));
            if (paint.HasProperty("_SideGrid")) paint.SetFloat("_SideGrid", 0.3f);
            cloth = Own(Calm("BrickStage_Cloth", Picture("Cloth"), new Color(1.08f, 1.1f, 1.2f)));
            //  그림에 이미 명암이 그려져 있어 빛은 옅게만 더한다.
            gateSkin = Own(Calm("BrickStage_Gate", Picture("Gate"), new Color(1.06f, 1.08f, 1.16f)));
            if (gateSkin.HasProperty("_ShadowColor")) gateSkin.SetColor("_ShadowColor", BrickWallLook.Hex("#c3c6ee"));
            //  1보다 밝게: 블룸이 켜져 있으면 등과 도깨비불만 은은히 번진다.
            bright = Own(BrickWallLook.Unlit("BrickStage_Bright", new Color(1.45f, 1.45f, 1.45f), swatch));
            board = Own(BrickWallLook.Unlit("BrickStage_Board", new Color(1.08f, 1.08f, 1.08f), Picture("Board")));
            sky = Own(BrickWallLook.Unlit("BrickStage_Sky", Color.white, Picture("Sky")));
            moon = Glowing("BrickStage_Moon", Color.white, MoonPicture());
            beam = Glowing("BrickStage_Beam", new Color(1f, 0.95f, 0.84f, BeamAlpha), BrickWallLook.BeamTexture());
            if (beam.HasProperty("_Cull")) beam.SetFloat("_Cull", 0f);
            Additive(beam);
            pool = Glowing("BrickStage_Pool", new Color(1f, 0.93f, 0.78f, PoolAlpha), BrickWallLook.PoolTexture());
            beamMesh = Own(BrickWallLook.BeamMesh(0.3f));
            poolMesh = Own(BrickWallLook.DiscMesh(1f, 32));
            gateMesh = Resources.Load<Mesh>(Folder + "Gate");
        }

        //  겹친 빛이 회색 막이 되지 않고 더 밝아지게 한다.
        internal static void Additive(Material material)
        {
            if (material.HasProperty("_DstBlend")) material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        }

        private Material Glowing(string name, Color color, Texture2D map)
        {
            var m = Own(CardRushDraw.Transparent(name, color));
            Own(map);
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", map);
            m.mainTexture = map;
            return m;
        }

        //  보름달: 옅은 얼룩 몇 개와 가장자리 달무리.
        private static Texture2D MoonPicture()
        {
            const int Size = 192;
            var px = new Color[Size * Size];
            Color face = BrickWallLook.Hex("#fbf7e6"), spot = BrickWallLook.Hex("#dfe0e6"), halo = BrickWallLook.Hex("#bcd2ff");
            var spots = new[] { new Vector3(-0.2f, 0.18f, 0.17f), new Vector3(0.16f, 0.06f, 0.12f), new Vector3(-0.05f, -0.22f, 0.14f), new Vector3(0.26f, -0.2f, 0.08f), new Vector3(0.12f, 0.33f, 0.07f) };
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    var p = new Vector2((x + 0.5f) / Size * 2f - 1f, (y + 0.5f) / Size * 2f - 1f);
                    float r = p.magnitude, disc = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.54f, 0.57f, r));
                    float stain = 0f;
                    foreach (var s in spots) stain = Mathf.Max(stain, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(s.z * 0.7f, s.z, Vector2.Distance(p, s))));
                    float ring = Mathf.Clamp01((1f - r) / 0.45f);
                    var c = Color.Lerp(halo, Color.Lerp(face, spot, stain), disc);
                    c.a = Mathf.Max(disc, ring * ring * 0.4f);
                    px[y * Size + x] = c;
                }
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true) { name = "BrickStage_Moon", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            tex.SetPixels(px);
            tex.Apply(true, true);
            return tex;
        }

        // ── 바닥과 하늘 ───────────────────────────────────

        private static Mesh FloorMesh(float radius)
        {
            const int Segments = 64;
            var b = new BrickWallLook.Builder();
            int c = b.Vertex(Vector3.zero, Vector3.up, Vector2.zero);
            for (int i = 0; i <= Segments; i++)
            {
                var at = Around(i * 2f * Mathf.PI / Segments, radius);
                b.Vertex(at, Vector3.up, new Vector2(at.x, at.z) / FloorTile);
            }
            for (int i = 0; i < Segments; i++) b.Tri(c, c + 1 + i, c + 2 + i, Vector3.up);
            return b.Build("BrickStage_Floor");
        }

        //  언덕과 마을을 그린 띠를 둥글게 두르고 위는 하늘색, 바닥은 가까운 언덕색으로 막는다.
        private static Mesh SkyMesh(float groundFrom)
        {
            const int Segments = 64, Repeats = 4;
            var b = new BrickWallLook.Builder();
            for (int i = 0; i < Segments; i++)
            {
                float a0 = i * 2f * Mathf.PI / Segments, a1 = (i + 1) * 2f * Mathf.PI / Segments;
                float u0 = i * (float)Repeats / Segments, u1 = (i + 1f) * Repeats / Segments;
                Vector3 d0 = Around(a0, 1f), d1 = Around(a1, 1f), inward = -(d0 + d1);
                int s = b.Vertex(d0 * SkyRadius + Vector3.up * SkyBottom, -d0, new Vector2(u0, 0.005f));
                b.Vertex(d1 * SkyRadius + Vector3.up * SkyBottom, -d1, new Vector2(u1, 0.005f));
                b.Vertex(d1 * SkyRadius + Vector3.up * SkyTop, -d1, new Vector2(u1, 0.99f));
                b.Vertex(d0 * SkyRadius + Vector3.up * SkyTop, -d0, new Vector2(u0, 0.99f));
                b.Quad(s, s + 1, s + 2, s + 3, inward);
                int t = b.Vertex(d0 * SkyRadius + Vector3.up * SkyTop, Vector3.down, new Vector2(0.5f, 0.99f));
                b.Vertex(d1 * SkyRadius + Vector3.up * SkyTop, Vector3.down, new Vector2(0.5f, 0.99f));
                b.Vertex(Vector3.up * (SkyTop + 8f), Vector3.down, new Vector2(0.5f, 0.99f));
                b.Tri(t, t + 1, t + 2, Vector3.down + inward * 0.1f);
                int g = b.Vertex(d0 * groundFrom, Vector3.up, new Vector2(0.5f, 0.03f));
                b.Vertex(d1 * groundFrom, Vector3.up, new Vector2(0.5f, 0.03f));
                b.Vertex(d1 * SkyRadius, Vector3.up, new Vector2(0.5f, 0.03f));
                b.Vertex(d0 * SkyRadius, Vector3.up, new Vector2(0.5f, 0.03f));
                b.Quad(g, g + 1, g + 2, g + 3, Vector3.up);
            }
            return b.Build("BrickStage_Sky");
        }

        private void BuildMoon(Transform root, float rt)
        {
            var eye = new Vector3(0f, BrickWallCameraPose.Height, rt + BrickWallCameraPose.Back);
            var at = eye + new Vector3(0.415f, 0.1f, -1f) * 33f;
            var b = new BrickWallLook.Builder();
            const float Half = 2.0f;
            var face = (eye - at).normalized;
            var right = Vector3.Cross(Vector3.up, face).normalized;
            var up = Vector3.Cross(face, right);
            AddCard(b, at, right * Half, up * Half, face, new Rect(0f, 0f, 1f, 1f));
            Put("Moon", root, Keep(b.Build("BrickStage_Moon")), moon, false);
        }

        // ── 경기장 ───────────────────────────────────────

        private static void AddLines(BrickWallLook.Builder b, float rt, int n)
        {
            b.Swatch = At(Ink.White);
            float outer = rt + 2f, y = 0.006f;
            AddRing(b, outer, outer + 0.1f, y);
            AddRing(b, 1.12f, 1.19f, y);
            if (n < 2) return;
            for (int k = 0; k < n; k++)
            {
                float a = (k + 0.5f) * 2f * Mathf.PI / n;
                Vector3 along = Around(a, 1f), side = Vector3.Cross(Vector3.up, along) * 0.045f, lift = Vector3.up * y;
                int s = b.Vertex(along * 1.19f - side + lift, Vector3.up, default);
                b.Vertex(along * 1.19f + side + lift, Vector3.up, default);
                b.Vertex(along * outer + side + lift, Vector3.up, default);
                b.Vertex(along * outer - side + lift, Vector3.up, default);
                b.Quad(s, s + 1, s + 2, s + 3, Vector3.up);
            }
        }

        private static void AddRing(BrickWallLook.Builder b, float inner, float outer, float y)
        {
            const int Segments = 72;
            for (int i = 0; i < Segments; i++)
            {
                Vector3 d0 = Around(i * 2f * Mathf.PI / Segments, 1f), d1 = Around((i + 1) * 2f * Mathf.PI / Segments, 1f), lift = Vector3.up * y;
                int s = b.Vertex(d0 * inner + lift, Vector3.up, default);
                b.Vertex(d1 * inner + lift, Vector3.up, default);
                b.Vertex(d1 * outer + lift, Vector3.up, default);
                b.Vertex(d0 * outer + lift, Vector3.up, default);
                b.Quad(s, s + 1, s + 2, s + 3, Vector3.up);
            }
        }

        private static void AddCup(BrickWallLook.Builder b)
        {
            Drum(b, Ink.StoneDark, Vector3.zero, 0.72f, 0.78f, 0.14f, 20);
            Drum(b, Ink.Stone, Vector3.up * 0.14f, 0.54f, 0.58f, 0.2f, 20);
            Drum(b, Ink.Gold, Vector3.up * 0.34f, 0.1f, 0.2f, 0.1f, 12);
            Drum(b, Ink.Gold, Vector3.up * 0.44f, 0.05f, 0.07f, 0.16f, 10);
            Drum(b, Ink.Gold, Vector3.up * 0.6f, 0.25f, 0.1f, 0.3f, 16);
        }

        private static void AddStands(BrickWallLook.Builder b, float r0)
        {
            var line = new List<(Vector2 at, Ink ink)> { (new Vector2(r0, 0f), Ink.StoneDark) };
            for (int k = 0; k < StandRows; k++)
            {
                float top = RowHeight(k) - BrickWallArenaDecor.CourtY, r = r0 + k * StandStep;
                line.Add((new Vector2(r, top - 0.07f), Ink.StoneLight));
                line.Add((new Vector2(r, top), Ink.Stone));
                line.Add((new Vector2(r + StandStep, top), Ink.StoneDark));
            }
            float back = r0 + StandRows * StandStep, wall = line[line.Count - 1].at.y + 0.38f;
            line.Add((new Vector2(back, wall), Ink.StoneLight));
            line.Add((new Vector2(back + 0.22f, wall), Ink.StoneDeep));
            line.Add((new Vector2(back + 0.22f, 0f), Ink.StoneDeep));

            const int Segments = 60;
            float from = CameraGap, sweep = 2f * (Mathf.PI - CameraGap);
            for (int k = 0; k < line.Count - 1; k++)
            {
                Vector2 p0 = line[k].at, p1 = line[k + 1].at, d = (p1 - p0).normalized;
                b.Swatch = At(line[k].ink);
                for (int i = 0; i < Segments; i++)
                {
                    Vector3 r0d = Around(from + sweep * i / Segments, 1f), r1d = Around(from + sweep * (i + 1) / Segments, 1f);
                    Vector3 N(Vector3 dir) => (dir * -d.y + Vector3.up * d.x).normalized;
                    int s = b.Vertex(r0d * p0.x + Vector3.up * p0.y, N(r0d), default);
                    b.Vertex(r1d * p0.x + Vector3.up * p0.y, N(r1d), default);
                    b.Vertex(r1d * p1.x + Vector3.up * p1.y, N(r1d), default);
                    b.Vertex(r0d * p1.x + Vector3.up * p1.y, N(r0d), default);
                    b.Quad(s, s + 1, s + 2, s + 3, N((r0d + r1d).normalized));
                }
            }
            //  카메라 쪽 끊긴 양 끝을 단마다 막는다.
            b.Swatch = At(Ink.StoneDark);
            for (int side = -1; side < 2; side += 2)
            {
                var along = Around(side * CameraGap, 1f);
                var face = Vector3.Cross(Vector3.up, along) * -side;
                for (int k = 0; k < StandRows; k++)
                {
                    float a = r0 + k * StandStep, c = a + StandStep, top = RowHeight(k) - BrickWallArenaDecor.CourtY;
                    int s = b.Vertex(along * a, face, default);
                    b.Vertex(along * c, face, default);
                    b.Vertex(along * c + Vector3.up * top, face, default);
                    b.Vertex(along * a + Vector3.up * top, face, default);
                    b.Quad(s, s + 1, s + 2, s + 3, face);
                }
            }
        }

        //  관중석 앞 돌난간. 기둥 사이마다 리그 깃발, 네 번째 기둥마다 도깨비불.
        private void AddRail(BrickWallLook.Builder b, BrickWallLook.Builder flags, Transform root, float r)
        {
            const float Height = 0.78f;
            int count = Mathf.RoundToInt(2f * (Mathf.PI - CameraGap) * r / 1.25f);
            float step = 2f * (Mathf.PI - CameraGap) / count;
            var fires = new[] { new BrickWallLook.Builder(), new BrickWallLook.Builder() };
            int lit = 0;
            for (int i = 0; i <= count; i++)
            {
                float a = CameraGap + i * step;
                if (!NearGate(a))
                {
                    var foot = Around(a, r);
                    var turn = Facing(a);
                    Block(b, Ink.Stone, foot + Vector3.up * Height * 0.5f, turn, new Vector3(0.24f, Height, 0.24f));
                    Block(b, Ink.StoneLight, foot + Vector3.up * (Height + 0.04f), turn, new Vector3(0.34f, 0.1f, 0.34f));
                    if (i % 4 == 1)
                    {
                        Drum(b, Ink.StoneDark, foot + Vector3.up * (Height + 0.09f), 0.15f, 0.08f, 0.1f, 8);
                        AddFlame(fires[lit++ % 2], new Vector3(foot.x, 0.08f, foot.z));
                    }
                }
                float mid = a + step * 0.5f;
                if (i == count || NearGate(mid)) continue;
                float width = step * r;
                Block(b, Ink.StoneLight, Around(mid, r) + Vector3.up * (Height - 0.1f), Facing(mid), new Vector3(width, 0.14f, 0.2f));
                Block(b, Ink.StoneDark, Around(mid, r) + Vector3.up * 0.3f, Facing(mid), new Vector3(width, 0.6f, 0.1f));
                AddBanner(flags, Around(mid, r - 0.13f) + Vector3.up * (Height - 0.06f), -Around(mid, 1f), 0.5f, 0.66f, i % 2);
            }
            for (int i = 0; i < 2; i++)
            {
                if (fires[i].Count == 0) continue;
                flames[i] = Put("Flames", root, Keep(fires[i].Build("BrickStage_Flames")), bright, false);
                //  불 밑동을 축으로 늘었다 줄었다 하게 높이는 위치로 준다.
                flames[i].localPosition = Vector3.up * (BrickWallArenaDecor.CourtY + Height + 0.1f);
            }
        }

        private static bool NearGate(float a)
        {
            float d = a - GateAngle;
            return Mathf.Abs(Mathf.Atan2(Mathf.Sin(d), Mathf.Cos(d))) < GateHalfAngle;
        }

        private static void AddFlame(BrickWallLook.Builder b, Vector3 foot)
        {
            void Drop(Ink ink, float size, float push)
            {
                var shape = new[] { new Vector2(0f, 0f), new Vector2(0.1f, 0.06f), new Vector2(0.125f, 0.14f), new Vector2(0.07f, 0.27f), new Vector2(0f, 0.42f) };
                b.Swatch = At(ink);
                const int Sides = 8;
                for (int k = 0; k < shape.Length - 1; k++)
                    for (int i = 0; i < Sides; i++)
                    {
                        Vector3 d0 = Around(i * 2f * Mathf.PI / Sides, 1f), d1 = Around((i + 1) * 2f * Mathf.PI / Sides, 1f), base0 = foot + Vector3.up * push;
                        int s = b.Vertex(base0 + (d0 * shape[k].x + Vector3.up * shape[k].y) * size, d0, default);
                        b.Vertex(base0 + (d1 * shape[k].x + Vector3.up * shape[k].y) * size, d1, default);
                        b.Vertex(base0 + (d1 * shape[k + 1].x + Vector3.up * shape[k + 1].y) * size, d1, default);
                        b.Vertex(base0 + (d0 * shape[k + 1].x + Vector3.up * shape[k + 1].y) * size, d0, default);
                        b.Quad(s, s + 1, s + 2, s + 3, d0 + d1);
                    }
            }
            Drop(Ink.Flame, 1f, 0f);
            //  속불은 카메라 쪽으로 살짝 내밀어 겉불 앞에 보이게 한다.
            foot += -new Vector3(foot.x, 0f, foot.z).normalized * 0.075f;
            Drop(Ink.FlameCore, 0.55f, 0.03f);
        }

        //  돌탑 위 조명판. 앞면에 긴 깃발을 건다.
        private void AddTower(BrickWallLook.Builder b, BrickWallLook.Builder glow, BrickWallLook.Builder flags, float r, float a)
        {
            Vector3 foot = Around(a, r), inward = -Around(a, 1f);
            var turn = Facing(a);
            Block(b, Ink.StoneDark, foot + Vector3.up * 0.3f, turn, new Vector3(1.75f, 0.6f, 1.75f));
            Block(b, Ink.Stone, foot + Vector3.up * TowerHeight * 0.5f, turn, new Vector3(1.4f, TowerHeight, 1.4f));
            Block(b, Ink.StoneLight, foot + Vector3.up * TowerHeight, turn, new Vector3(1.85f, 0.2f, 1.85f));
            for (int x = -1; x < 2; x += 2)
                for (int z = -1; z < 2; z += 2)
                    Block(b, Ink.Stone, foot + Vector3.up * (TowerHeight + 0.2f) + turn * new Vector3(x * 0.72f, 0f, z * 0.72f), turn, new Vector3(0.36f, 0.26f, 0.36f));
            AddBanner(flags, foot + inward * 0.72f + Vector3.up * (TowerHeight - 0.14f), inward, 0.95f, 1.5f, 0);

            var tilt = Quaternion.LookRotation((inward * 1f + Vector3.down * 0.28f).normalized, Vector3.up);
            var panel = foot + Vector3.up * PanelY;
            Block(b, Ink.Iron, panel - tilt * Vector3.forward * 0.1f, tilt, new Vector3(1.9f, 0.94f, 0.12f));
            for (int x = -1; x < 2; x += 2) Block(b, Ink.Iron, foot + Vector3.up * (TowerHeight + 0.4f) + turn * new Vector3(x * 0.5f, 0f, 0f), turn, new Vector3(0.08f, 0.8f, 0.08f));
            glow.Swatch = At(Ink.Lamp);
            for (int y = 0; y < 2; y++)
                for (int x = 0; x < 4; x++)
                    AddDisc(glow, panel + tilt * new Vector3((x - 1.5f) * 0.44f, (y - 0.5f) * 0.42f, 0f), tilt * Vector3.forward, 0.175f);
        }

        private static void AddDisc(BrickWallLook.Builder b, Vector3 at, Vector3 face, float radius)
        {
            const int Sides = 12;
            var turn = Quaternion.LookRotation(face);
            int c = b.Vertex(at, face, default);
            for (int i = 0; i <= Sides; i++)
            {
                float a = i * 2f * Mathf.PI / Sides;
                b.Vertex(at + turn * new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radius, face, default);
            }
            for (int i = 0; i < Sides; i++) b.Tri(c, c + 1 + i, c + 2 + i, face);
        }

        private void BuildGate(Transform root, float rt)
        {
            gate = CardRushDraw.Node("GateGroup", root).transform;
            gate.localPosition = Around(GateAngle, rt + GateOut) + Vector3.up * BrickWallArenaDecor.CourtY;
            gate.localRotation = Facing(GateAngle);
            if (gateMesh != null) Put("Gate", gate, gateMesh, gateSkin, false);

            const float Width = 2.5f, Height = 1.14f, Y = GateTop + 0.1f + Height * 0.5f;
            var frame = new BrickWallLook.Builder();
            var back = new Vector3(0f, Y, -0.24f);
            Block(frame, Ink.Wood, back, Quaternion.identity, new Vector3(Width + 0.2f, Height + 0.2f, 0.16f));
            for (int x = -1; x < 2; x += 2)
            {
                Block(frame, Ink.StoneDark, back + new Vector3(x * (Width * 0.5f + 0.14f), 0f, 0.02f), Quaternion.identity, new Vector3(0.18f, Height + 0.34f, 0.26f));
                Block(frame, Ink.Wood, new Vector3(x * 0.8f, GateTop - 0.2f, -0.28f), Quaternion.identity, new Vector3(0.16f, 0.9f, 0.16f));
            }
            Block(frame, Ink.StoneLight, back + Vector3.up * (Height * 0.5f + 0.12f), Quaternion.identity, new Vector3(Width + 0.7f, 0.12f, 0.34f));
            Put("BoardFrame", gate, Keep(frame.Build("BrickStage_BoardFrame")), paint, false);

            var screen = new BrickWallLook.Builder();
            AddCard(screen, back + Vector3.forward * 0.09f, Vector3.left * (Width * 0.5f), Vector3.up * (Height * 0.5f), Vector3.forward, new Rect(0f, 0f, 1f, 1f));
            Put("Board", gate, Keep(screen.Build("BrickStage_Board")), board, false);
            gate.gameObject.SetActive(!gateHidden);
        }

        private void BuildBeams(Transform root, float rt)
        {
            for (int i = 0; i < TowerAngles.Length; i++)
            {
                float a = TowerAngles[i];
                //  건너편 바닥만 비춘다 — 내 쪽에 가까운 탑은 안쪽으로 튼다.
                float aim = a + Mathf.Sign(a) * (Mathf.Abs(a) < 2f ? 0.4f : -0.3f);
                lamps.Add(new Lamp
                {
                    Lens = Around(a, rt + TowerOut - 0.1f) + Vector3.up * PanelY,
                    Target = Around(aim, rt * (i % 2 == 0 ? 0.55f : 0.8f)) + Vector3.up * BrickWallArenaDecor.CourtY,
                    Side = Vector3.Cross(Vector3.up, Around(a, 1f)),
                    Phase = i * 1.7f,
                    Beam = Put("LampBeam", root, beamMesh, beam, false),
                    Pool = Put("LampPool", root, poolMesh, pool, false),
                });
            }
        }

        // ── 도우미 ───────────────────────────────────────

        private static Vector3 Around(float angle, float radius) => new Vector3(Mathf.Sin(angle) * radius, 0f, Mathf.Cos(angle) * radius);

        //  그 방향에서 경기장 가운데를 보는 회전.
        private static Quaternion Facing(float angle) => Quaternion.LookRotation(-Around(angle, 1f), Vector3.up);

        private static Vector2 At(Ink ink) => new Vector2(((int)ink + 0.5f) / Inks.Length, 0.5f);

        private static void Block(BrickWallLook.Builder b, Ink ink, Vector3 at, Quaternion turn, Vector3 size)
        {
            b.Swatch = At(ink);
            BrickWallLook.AddBox(b, Matrix4x4.TRS(at, turn, Vector3.one), size);
        }

        private static void Drum(BrickWallLook.Builder b, Ink ink, Vector3 foot, float top, float bottom, float height, int sides)
        {
            b.Swatch = At(ink);
            BrickWallLook.AddCylinder(b, Matrix4x4.Translate(foot + Vector3.up * height * 0.5f), top, bottom, height, sides);
        }

        //  네모 한 장. uv는 그림 안의 칸.
        private static void AddCard(BrickWallLook.Builder b, Vector3 at, Vector3 right, Vector3 up, Vector3 face, Rect uv)
        {
            b.Swatch = null;
            int s = b.Vertex(at - right - up, face, new Vector2(uv.xMin, uv.yMin));
            b.Vertex(at + right - up, face, new Vector2(uv.xMax, uv.yMin));
            b.Vertex(at + right + up, face, new Vector2(uv.xMax, uv.yMax));
            b.Vertex(at - right + up, face, new Vector2(uv.xMin, uv.yMax));
            b.Quad(s, s + 1, s + 2, s + 3, face);
        }

        //  위 끝이 top인 깃발. 아래는 제비 꼬리로 갈라진다. 그림은 두 칸(0 남색, 1 노랑).
        private static void AddBanner(BrickWallLook.Builder b, Vector3 top, Vector3 face, float width, float height, int cell)
        {
            face = face.normalized;
            //  앞에서 보아 오른쪽
            var right = Vector3.Cross(face, Vector3.up).normalized * (width * 0.5f);
            b.Swatch = null;
            float u0 = cell * 0.5f + 0.004f, u1 = u0 + 0.492f, um = (u0 + u1) * 0.5f;
            var down = Vector3.down * height;
            int s = b.Vertex(top - right, face, new Vector2(u0, 0.995f));
            b.Vertex(top + right, face, new Vector2(u1, 0.995f));
            b.Vertex(top + right + down, face, new Vector2(u1, 0.005f));
            b.Vertex(top + down * 0.78f, face, new Vector2(um, 0.22f));
            b.Vertex(top - right + down, face, new Vector2(u0, 0.005f));
            b.Tri(s, s + 1, s + 3, face);
            b.Tri(s + 1, s + 2, s + 3, face);
            b.Tri(s, s + 3, s + 4, face);
        }

        private static Transform Put(string name, Transform parent, Mesh mesh, Material material, bool shadowed)
        {
            bool raised = name != "Moon" && !name.StartsWith("Lamp") && parent.name != "GateGroup";
            var go = BrickWallLook.MeshObject(name, parent, mesh, material, raised ? Vector3.up * BrickWallArenaDecor.CourtY : Vector3.zero, Quaternion.identity, Vector3.one);
            BrickWallLook.SetMaterial(go.GetComponent<Renderer>(), mesh, material);
            BrickWallLook.ShadowsOn(go, false, shadowed);
            return go.transform;
        }

        private T Own<T>(T o) where T : UnityEngine.Object
        {
            if (!o.name.StartsWith("BrickStage")) o.name = "BrickStage_" + o.name;
            owned.Add(o);
            return o;
        }

        private Mesh Keep(Mesh mesh)
        {
            meshes.Add(mesh);
            return mesh;
        }

        private void Clear()
        {
            if (node != null) BrickWallLook.Kill(node.gameObject);
            lamps.Clear();
            node = gate = null;
            flames[0] = flames[1] = null;
            foreach (var m in meshes) BrickWallLook.Kill(m);
            meshes.Clear();
        }

        public void Dispose()
        {
            Clear();
            foreach (var o in owned) BrickWallLook.Kill(o);
            owned.Clear();
            paint = null;
        }
    }
}
