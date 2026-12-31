using System.Collections.Generic;
using System.IO;
using System.Linq;
using LOP.MapTools;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using GP = LOP.MapTools.GrandPrixCourse;
using Course = LOP.EditorTools.FlappyGrandPrixCourseBuilder;

namespace LOP.EditorTools
{
    /// <summary>
    /// 광산 그랑프리의 옷(그림 전용 — 콜라이더 없음). 판정은 <see cref="FlappyGrandPrixCourseBuilder"/>가 세운다.
    /// 부품은 <c>Tools/Blender/grand_prix_parts.py</c>가 판정 크기에 맞춰 뽑은 FBX이고, 색은 팔레트 그림 한 장이다.
    ///
    /// <para><b>움직이는 그림은 움직이는 Transform의 자식</b>으로 두고 정적 배칭을 걸지 않는다. 클라 연출(<c>FlappyGrandPrixFx</c>)이
    /// 찾는 것은 이름 앞머리로 약속한다(<see cref="LOP.FlappyGrandPrixFx"/>).</para>
    /// </summary>
    internal static partial class FlappyGrandPrixDressing
    {
        private const string CrowdPrefix = LOP.FlappyGrandPrixFx.CrowdPrefix, BeaconPrefix = LOP.FlappyGrandPrixFx.BeaconPrefix, SpinPrefix = LOP.FlappyGrandPrixFx.SpinPrefix;
        private const string ModelDir = "Assets/Art/Models/MineGrandPrix", MaterialDir = "Assets/Art/Materials/MineGrandPrix", TextureDir = "Assets/Art/Textures/MineGrandPrix";

        //  바위 앞면(카메라 쪽 z)과 뒷면. 새는 z 0에서 나니 뒷모서리가 z 0이면 그려진 선이 곧 판정선이다.
        private const float RockFront = -1.25f, RockDepth = 46f, ChunkLength = 40f, RimWidth = 0.1f;
        private const float HoleFront = RockFront - 0.2f;   // 바위에 박힌 돌·광맥보다 앞 — 구멍 위에 광맥이 떠 보이지 않게
        private const float BackdropZ = 17f, FarZ = 12f, StandZ = 3.2f;

        //  막마다 공기 색(x, 위, 아래) — 출발과 결승만 지상의 햇빛, 그 사이는 등불 켠 흙빛 굴이다.
        //  굴은 새·열차·장애물보다 어둡게 둔다. 밝은 흙색이면 주황 물건이 배경에 묻힌다.
        private static readonly (float x, string top, string bottom)[] Air =
        {
            (0f, "ffe9bf", "ffc9a0"), (24f, "ffe9bf", "ffc9a0"), (46f, "351e17", "24140f"), (478f, "351e17", "24140f"),
            (500f, "fff0c9", "f7c79a"), (512f, "d6f1ff", "ffe9bf"), (600f, "d6f1ff", "ffe9bf"),
        };
        //  땅속 소품(버팀목·등불·먼 바위)이 서는 구간.
        private const float CaveFrom = 40f, CaveTo = 490f;

        private static Dictionary<string, GameObject> models;
        private static Dictionary<string, Material> materials;
        private static int parts;

        internal static string Dress(Transform root)
        {
            models = AssetDatabase.FindAssets("t:Model", new[] { ModelDir }).Select(AssetDatabase.GUIDToAssetPath)
                .ToDictionary(Path.GetFileNameWithoutExtension, AssetDatabase.LoadAssetAtPath<GameObject>);
            if (models.Count == 0) { return $"옷 없음({ModelDir}에 부품이 없다)"; }
            Materials();
            parts = 0;
            Transform still = Course.Child(root, "Look", Vector3.zero);

            Rock(still, Course.FloorLine(), up: false);
            Rock(still, Course.CeilingLine(), up: true);
            Backdrop(still);
            Pipes(still);
            RailsAndTies(still);
            Stands(root);
            Signs(still);
            Landmarks(still, root);

            foreach (var m in root.GetComponentsInChildren<LOP.FlappyCycleMover>())
            {
                if (m.name.StartsWith("Pad_")) { Put("Pad", m.Body, Vector3.zero); }
                else if (m.name.StartsWith("Shaft_")) { Shaft(m, still); }
                else { Digger(m); }
            }
            foreach (var r in root.GetComponentsInChildren<LOP.FlappyRockfall>()) { Rockfall(r, still); }
            TrainExit(still);
            foreach (var m in root.GetComponentsInChildren<LOP.FlappyPathMover>())
            {
                Put(m.name.StartsWith("Loco") ? "Loco" : m.name.StartsWith("Car") ? "OreCar" : m.name.StartsWith("TubHanging") ? "TubHanging" : "Tub", m.transform, Vector3.zero);
            }
            foreach (Transform t in still.GetComponentsInChildren<Transform>())
            {
                if (t.name.StartsWith(SpinPrefix) == false && t.name.StartsWith(BeaconPrefix) == false && t.GetComponentInParent<Animator>() == null)
                {
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
                }
            }
            foreach (Transform t in still.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith(SpinPrefix)))
            {
                foreach (Transform c in t.GetComponentsInChildren<Transform>()) { GameObjectUtility.SetStaticEditorFlags(c.gameObject, 0); }
            }
            AssetDatabase.SaveAssets();
            return $"부품 {parts}개";
        }

        // ── 바위 ──
        private static void Rock(Transform parent, List<Vector2> line, bool up)
        {
            float side = up ? 1f : -1f;
            string name = up ? "CeilingRock" : "FloorRock";
            for (float from = line[0].x; from < line[line.Count - 1].x - 0.01f; from += ChunkLength)
            {
                List<Vector2> p = Cut(line, from, Mathf.Min(from + ChunkLength, line[line.Count - 1].x));
                float midX = (p[0].x + p[p.Count - 1].x) * 0.5f, midY = p.Average(q => q.y);
                var origin = new Vector3(midX, midY, 0f);
                var face = new Quads();
                var rim = new Quads();
                var ledge = new Quads();
                Quads dark0 = new Quads(), lip = new Quads(), wall = new Quads();
                for (int i = 0; i + 1 < p.Count; i++)
                {
                    Vector3 a = (Vector3)p[i] - origin, b = (Vector3)p[i + 1] - origin;
                    Vector3 n = Vector3.Cross(b - a, Vector3.forward).normalized;
                    if (n.y * side < 0f) { n = -n; }     // 바위 속 쪽
                    Vector3 z = Vector3.forward * RockFront, deep = Vector3.up * side * RockDepth;
                    if (TubTunnel((p[i].x + p[i + 1].x) * 0.5f, up, out _))
                    {
                        Tunnel(face, dark0, lip, wall, p[i], p[i + 1], up, origin);
                    }
                    else { face.Add(a + z, b + z, b + z + deep, a + z + deep, Vector3.back); }
                    //  앞면 가장자리의 밝은 띠와 안쪽 면(윗면). 윗면 뒷모서리(z 0)가 판정선이다.
                    Vector3 lift = Vector3.back * 0.02f;
                    float slant = 1f / Mathf.Max(0.35f, Mathf.Abs(n.y));
                    Vector3 w = Vector3.up * side * RimWidth * Mathf.Min(2f, slant);
                    rim.Add(a + z + lift, b + z + lift, b + z + lift + w, a + z + lift + w, Vector3.back);
                    ledge.Add(a + z, b + z, b, a, -n);
                    //  판정선(z 0)을 밝은 줄로 — 새가 닿는 곳은 앞 모서리가 아니라 여기다.
                    Vector3 up3 = -n * 0.015f, line3 = Vector3.back * 0.22f;
                    rim.Add(a + line3 + up3, b + line3 + up3, b + up3, a + up3, -n);
                }
                Mesh(parent, $"{name}_{from:F0}", face, "Rock", origin);
                if (dark0.Any)
                {
                    Mesh(parent, $"{name}Tunnel_{from:F0}", dark0, "Hole", origin);
                    Mesh(parent, $"{name}TunnelLip_{from:F0}", lip, "Ledge", origin);
                    Mesh(parent, $"{name}TunnelWall_{from:F0}", wall, "Timber", origin);
                }
                Mesh(parent, $"{name}Rim_{from:F0}", rim, "Rim", origin);
                Mesh(parent, $"{name}Ledge_{from:F0}", ledge, "Ledge", origin);

                //  바위 면을 채우는 둥근 돌과 광맥. 자리는 x로 정해 굽기마다 같다.
                Quads stones = new Quads(), mint = new Quads(), gold = new Quads(), shine = new Quads();
                float seed = up ? 91f : 0f;
                for (float x = p[0].x + 1.5f; x < p[p.Count - 1].x - 1.5f; x += 3.1f)
                {
                    for (int k = 0; k < 6; k++)
                    {
                        float h = Hash(x * 3.7f + k * 17.3f + seed), h2 = Hash(x * 1.9f + k * 7.7f + 5f + seed);
                        float r = 1.25f + h2 * 0.95f, cx = x + (h - 0.5f) * 1.8f, cy = Edge(cx, r * 1.3f, up) + side * (r * 0.95f + 0.3f + k * 2.3f);
                        if (OnTunnel(cx, cy, r * 1.35f) || Seen(cx, cy, r * 1.3f, RockFront) == false) { continue; }
                        Stone(stones, new Vector3(cx, cy, RockFront - 0.03f - 0.012f * (int)(h * 7f)) - origin, r, h * 50f);
                    }
                }
                //  큰 돌이 못 닿는 가장자리는 잔돌로 메운다.
                for (float x = p[0].x + 0.8f; x < p[p.Count - 1].x - 0.8f; x += 1.15f)
                {
                    float h = Hash(x * 6.1f + seed), r = 0.38f + 0.34f * Hash(x * 2.9f + seed), cy = Edge(x, r * 1.3f, up) + side * (r + 0.2f + h * 0.35f);
                    if (h < 0.25f || OnTunnel(x, cy, r * 1.35f) || Seen(x, cy, r * 1.3f, RockFront) == false) { continue; }
                    Stone(stones, new Vector3(x, cy, RockFront - 0.024f) - origin, r, h * 50f);
                }
                for (float x = p[0].x + 1.5f; x < p[p.Count - 1].x - 1.5f; x += 3.1f)
                {
                    float edge = Edge(x, 1.5f, up);
                    if (Hash(x * 5.3f + seed) < 0.42f)
                    {
                        Quads ore = Hash(x * 2.3f + seed) < 0.5f ? mint : gold;
                        var c = new Vector3(x + 1.2f, edge + side * (1.5f + Hash(x + seed) * 1.6f), RockFront - 0.13f) - origin;
                        if (OnTunnel(x + 1.2f, c.y + origin.y, 1.1f)) { continue; }
                        for (int g = 0; g < 4; g++)
                        {
                            float a = (g * 90f + Hash(x + g) * 60f) * Mathf.Deg2Rad, r = 0.26f + Hash(x * 7f + g) * 0.22f;
                            Vector3 at = c + new Vector3(Mathf.Cos(a) * 0.62f, Mathf.Sin(a) * 0.5f, -0.01f * g);
                            Gem(ore, at, r);
                            Gem(shine, at + new Vector3(-0.22f * r, 0.3f * r, -0.005f), r * 0.38f);
                        }
                    }
                }
                if (stones.Any) { Mesh(parent, $"{name}Stones_{from:F0}", stones, "RockStone", origin); }
                if (mint.Any) { Mesh(parent, $"{name}OreMint_{from:F0}", mint, "OreMint", origin); }
                if (gold.Any) { Mesh(parent, $"{name}OreGold_{from:F0}", gold, "OreGold", origin); }
                if (shine.Any) { Mesh(parent, $"{name}OreShine_{from:F0}", shine, "OreShine", origin); }
            }
        }

        // ── 광차 굴 ──
        //  광차는 바위 속에 들어갔다가 다시 나온다. 바위가 가리면 갑자기 튀어나오므로, 지나는 길만큼 앞면을 파내 속을 보인다. 그림만이고 판정은 그대로다.
        //  처음으로 되돌아가는 자리(왼쪽 끝과 507.5 m 뒤)는 파지 않는다 — 사라지고 나타나는 순간이 보인다.
        private const float TunnelFrom = 466f, TunnelTo = 507.5f, TunnelBack = 1.4f;

        /// <summary>x에서 파낸 띠의 두 높이(near = 통로 쪽). 바위 속으로 들어간 데가 없으면 false.</summary>
        internal static bool TubTunnel(float x, bool up, out (float near, float far) band)
        {
            band = default;
            if (x < TunnelFrom || x > TunnelTo) { return false; }
            float side = up ? 1f : -1f, near = float.MaxValue, far = float.MinValue, edge = side * (float)(up ? GP.Ceil(x) : GP.Floor(x));
            for (int i = 0; i < GP.TubCount; i++)
            {
                if (GP.TubHangs(i) != up) { continue; }
                for (float d = -1.6f; d <= 1.61f; d += 0.4f)
                {
                    float y = side * (float)GP.TubY(i, x + d);
                    near = Mathf.Min(near, y - GP.TubRadius - 0.4f);
                    far = Mathf.Max(far, y + 2.1f);
                }
            }
            if (far < edge + 0.3f) { return false; }
            band = (side * Mathf.Max(near, edge), side * far);
            return true;
        }

        private static bool OnTunnel(float x, float y, float r)
        {
            foreach (bool up in new[] { false, true })
            {
                for (float d = -r; d <= r + 0.01f; d += r * 0.5f)
                {
                    if (TubTunnel(x + d, up, out var q) && y + r > Mathf.Min(q.near, q.far) && y - r < Mathf.Max(q.near, q.far)) { return true; }
                }
            }
            return false;
        }

        //  바위 앞면 한 칸을 위아래로 나눠 굴 자리를 비우고, 뒤를 어둡게 막고, 파낸 테두리를 밝게 두른다.
        private static void Tunnel(Quads face, Quads back, Quads lip, Quads wall, Vector2 a, Vector2 b, bool up, Vector3 origin)
        {
            float side = up ? 1f : -1f;
            if (TubTunnel(a.x, up, out var p) == false) { p = (a.y, a.y); }
            if (TubTunnel(b.x, up, out var q) == false) { q = (b.y, b.y); }
            Vector3 P(float x, float y, float z) => new Vector3(x, y, z) - origin;
            void Strip(Quads to, float ya0, float yb0, float ya1, float yb1, float z) => to.Add(P(a.x, ya0, z), P(b.x, yb0, z), P(b.x, yb1, z), P(a.x, ya1, z), Vector3.back);
            Strip(face, a.y, b.y, p.near, q.near, RockFront);
            Strip(face, p.far, q.far, a.y + side * RockDepth, b.y + side * RockDepth, RockFront);
            //  뒷면은 통로 쪽을 조금 물린다 — 같은 높이면 카메라가 비스듬할 때 바닥선 위로 비어져 나온다.
            float tuckA = Mathf.Min(0.75f, Mathf.Abs(p.far - p.near)) * side, tuckB = Mathf.Min(0.75f, Mathf.Abs(q.far - q.near)) * side;
            Strip(back, p.near + tuckA, q.near + tuckB, p.far, q.far, TunnelBack);
            //  안쪽 벽 — 비스듬히 보면 앞면과 뒷면 사이가 비어 보인다.
            wall.Add(P(a.x, p.far, RockFront), P(b.x, q.far, RockFront), P(b.x, q.far, TunnelBack), P(a.x, p.far, TunnelBack), Vector3.down * side);
            wall.Add(P(a.x, p.near, RockFront), P(b.x, q.near, RockFront), P(b.x, q.near + tuckB, TunnelBack), P(a.x, p.near + tuckA, TunnelBack), Vector3.up * side);
            if (b.x > TunnelTo - 0.01f) { wall.Add(P(b.x, q.near, RockFront), P(b.x, q.far, RockFront), P(b.x, q.far, TunnelBack), P(b.x, q.near, TunnelBack), Vector3.left); }
            const float w = 0.16f;
            float slant = w * Mathf.Min(6f, Mathf.Sqrt(1f + Mathf.Pow((q.far - p.far) / (b.x - a.x), 2f)));
            Strip(lip, p.far, q.far, p.far + side * slant, q.far + side * slant, RockFront - 0.04f);
            if (side * (p.near - a.y) > 0.05f && side * (q.near - b.y) > 0.05f)
            {
                slant = w * Mathf.Min(6f, Mathf.Sqrt(1f + Mathf.Pow((q.near - p.near) / (b.x - a.x), 2f)));
                Strip(lip, p.near, q.near, p.near - side * slant, q.near - side * slant, RockFront - 0.04f);
            }
        }

        //  이 높이가 코스를 나는 동안 한 번이라도 화면에 드나 — 안 보이는 그림은 맵 용량만 키운다.
        private static bool Seen(float x, float y, float reach, float z)
        {
            for (float d = -26f; d <= 26f; d += 2f)
            {
                float away = 23f + (float)GP.CameraExtra(x + d) + z, half = away * 0.27f;     // 세로 화각 30도의 절반
                if (Mathf.Abs(d) < half * 2.4f + reach + 4f && Mathf.Abs(y - (float)GP.CameraY(x + d)) < half + reach + 1.5f) { return true; }
            }
            return false;
        }

        //  x 둘레에서 바위 쪽으로 가장 물러난 통로 선 — 여기부터 재면 돌이 통로로 비어져 나오지 않는다.
        private static float Edge(float x, float reach, bool up)
        {
            float edge = up ? float.MinValue : float.MaxValue;
            for (float d = -reach; d <= reach + 0.01f; d += reach * 0.25f)
            {
                edge = up ? Mathf.Max(edge, (float)GP.Ceil(x + d)) : Mathf.Min(edge, (float)GP.Floor(x + d));
            }
            return edge;
        }

        //  둥근 돌 한 덩이. 면은 납작하고 법선만 가장자리로 갈수록 눕혀 둥근 명암을 낸다.
        private static void Stone(Quads q, Vector3 c, float r, float seed)
        {
            int sides = r < 0.8f ? 12 : 20;
            var ring = new List<Vector3>();
            float turn = Hash(seed + 3f) * 0.5f - 0.25f;
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides, wide = 1.22f + 0.2f * Hash(seed + 9f);
                float d = r * (1f + 0.06f * Mathf.Sin(a * 3f + seed) + 0.03f * Mathf.Sin(a * 4f + seed * 2f));
                ring.Add(Quaternion.Euler(0f, 0f, turn * Mathf.Rad2Deg) * new Vector3(Mathf.Cos(a) * d * wide, Mathf.Sin(a) * d * 0.94f));
            }
            q.Dome(c, ring);
        }

        private static void Gem(Quads q, Vector3 c, float r)
        {
            var ring = new List<Vector3>();
            foreach (var (x, y) in new[] { (0f, 1f), (0.75f, 0.45f), (0.6f, -0.6f), (0f, -1f), (-0.6f, -0.6f), (-0.75f, 0.45f) }) { ring.Add(c + new Vector3(x, y) * r); }
            q.Fan(c, ring, Vector3.back);
        }

        private static List<Vector2> Cut(List<Vector2> line, float x0, float x1)
        {
            float At(float x)
            {
                int i = 1;
                while (i < line.Count - 1 && line[i].x < x) { i++; }
                return Mathf.Lerp(line[i - 1].y, line[i].y, (x - line[i - 1].x) / (line[i].x - line[i - 1].x));
            }
            var p = new List<Vector2> { new Vector2(x0, At(x0)) };
            p.AddRange(line.Where(q => q.x > x0 + 1e-3f && q.x < x1 - 1e-3f));
            //  굴을 파는 데는 촘촘히 — 곧은 비탈은 점이 드물어 굴이 뚝뚝 잘린다.
            for (float x = TunnelFrom; x <= TunnelTo; x += 0.25f)
            {
                if (x > x0 + 1e-3f && x < x1 - 1e-3f && p.All(q => Mathf.Abs(q.x - x) > 0.05f)) { p.Add(new Vector2(x, At(x))); }
            }
            p.Sort((a, b) => a.x.CompareTo(b.x));
            p.Add(new Vector2(x1, At(x1)));
            return p;
        }

        // ── 배경 ──
        private static void Backdrop(Transform parent)
        {
            const float step = 2f, half = 13f, beyond = 60f;
            float from = -Course.EndMargin - 30f, to = GP.Length + Course.EndMargin + 30f;
            var sky = new Quads();
            for (float x = from; x < to; x += step)
            {
                float y0 = (float)GP.CameraY(x), y1 = (float)GP.CameraY(x + step), u0 = (x - from) / (to - from), u1 = (x + step - from) / (to - from);
                (float dy, float v)[] rows = { (-beyond, 0f), (-half, 0f), (half, 1f), (beyond, 1f) };
                for (int r = 0; r < 3; r++)
                {
                    sky.Add(new Vector3(x, y0 + rows[r].dy, BackdropZ), new Vector3(x + step, y1 + rows[r].dy, BackdropZ), new Vector3(x + step, y1 + rows[r + 1].dy, BackdropZ),
                            new Vector3(x, y0 + rows[r + 1].dy, BackdropZ), Vector3.back,
                            new Vector2(u0, rows[r].v), new Vector2(u1, rows[r].v), new Vector2(u1, rows[r + 1].v), new Vector2(u0, rows[r + 1].v));
                }
            }
            Mesh(parent, "Air", sky, "Air", Vector3.zero);

            //  먼 바위 — 위아래에서 뾰족하게 나온 동굴 벽.
            Transform far = Course.Child(parent, "Far", Vector3.zero);
            var teeth = new Quads();
            for (float x = 46f; x < 478f; x += 5.2f)     // 햇빛이 드는 출발·결승 하늘에는 안 세운다
            {
                float h = Hash(x), h2 = Hash(x + 40f), y = (float)GP.CameraY(x);
                Tooth(teeth, new Vector3(x, y - 24f, FarZ + 3f), 5f, 14f + h * 7f);
                Tooth(teeth, new Vector3(x + 2.4f, y + 24f, FarZ + 3f), 4.6f, -(13f + h2 * 7f));
            }
            Mesh(far, "Teeth", teeth, "Far", Vector3.zero);
            Workings(parent);
        }

        //  밑변이 넓고 끝이 뭉툭한 바위 이빨. height가 음수면 아래로 매달린다.
        private static void Tooth(Quads q, Vector3 root, float half, float height)
            => q.Add(root + Vector3.left * half, root + Vector3.right * half, root + new Vector3(half * 0.28f, height), root + new Vector3(-half * 0.4f, height * 0.94f), Vector3.back);

        // ── 파이프 ──
        private static void Pipes(Transform parent)
        {
            foreach (GP.Pipe p in GP.Pipes())
            {
                Transform t = Course.Child(parent, $"PipeLook_{p.X:F1}", new Vector3(p.X, 0f, 0f));
                if (p.HasLow) { One(p.Low, -1f, (float)GP.Floor(p.X)); }
                One(p.High, 1f, (float)GP.Ceil(p.X));

                void One(float end, float dir, float wall)
                {
                    //  통로 벽 속까지만 — 벽이 기울어 있으니 넉넉히 묻는다.
                    float length = Mathf.Max(1.5f, (wall - end) * dir + 4f);
                    var flip = new Vector3(1f, -dir, 1f);
                    Put("PipeLip", t, new Vector3(0f, end, 0f), flip);
                    Put("PipeBody", t, new Vector3(0f, end + dir * 0.3f, 0f), new Vector3(1.29f, dir * (length - 0.3f), 1.29f));   // 몸통 반지름 0.8 → 1.03: 판정(1.1)과 테에 맞춘다
                    for (float d = 2.6f; d < length - 0.4f; d += 3.1f) { Put("PipeRib", t, new Vector3(0f, end + dir * d, 0f), new Vector3(1.19f, 1f, 1.19f)); }
                }
            }
        }

        // ── 레일 ──
        private static void RailsAndTies(Transform parent)
        {
            Transform t = Course.Child(parent, "Rails", Vector3.zero);
            Rail(t, "TrainRail", GP.Rail, 124f, 294f);
            for (float x = 124.5f; x < 292f; x += 1.2f) { Put("Tie", t, new Vector3(x, (float)GP.Rail(x) - 0.06f, 0f), Vector3.one, Slope(GP.Rail, x)); }
            for (float x = 150f; x < 288f; x += 3f) { Put("Trestle", t, new Vector3(x, (float)GP.Rail(x) - 0.3f, 0f)); }
            //  광차 비탈의 레일은 바닥선 위 그림이다 — 광차가 드나드는 급강하(472~478)에서는 끊긴다.
            foreach (var (a, b) in new[] { (455f, 470.5f), (479.5f, 507f) })
            {
                Rail(t, $"TubRail_{a:F0}", x => GP.Floor(x) + 0.12, a, b);
                for (float x = a; x < b; x += 1.2f) { Put("Tie", t, new Vector3(x, (float)GP.Floor(x) + 0.06f, 0f), Vector3.one, Slope(GP.Floor, x)); }
            }
        }

        private static void Rail(Transform parent, string name, System.Func<double, double> y, float from, float to)
        {
            var q = new Quads();
            const float w = 0.07f, h = 0.12f;
            for (float x = from; x < to; x += 0.5f)
            {
                foreach (float z in new[] { -0.72f, 0.72f })
                {
                    Vector3 a = new Vector3(x, (float)y(x), z), b = new Vector3(x + 0.5f, (float)y(x + 0.5f), z), d = Vector3.forward * w, u = Vector3.up * h;
                    q.Add(a - d - u, b - d - u, b - d, a - d, Vector3.back);
                    q.Add(a - d, b - d, b + d, a + d, Vector3.up);
                }
            }
            Mesh(parent, name, q, "RailMetal", Vector3.zero);
        }

        private static float Slope(System.Func<double, double> y, float x) => Mathf.Atan2((float)(y(x + 0.5) - y(x - 0.5)), 1f) * Mathf.Rad2Deg;

        // ── 굴착기(원뿔 드릴) ──
        //  앞뒤로 납작하게 눌러 그린다 — 둥근 채로 두면 앞으로 나온 배가 바위를 덮고, 원근 때문에 판정보다 커 보인다.
        private const float DrillFlat = 0.18f, BigDrillDegrees = -150f, SmallDrillDegrees = -260f;

        private static void Digger(LOP.FlappyCycleMover m)
        {
            foreach (Transform drill in m.Wheels)
            {
                bool big = drill.name == "Drill";
                Transform shape = drill.Find("Shape");
                GameObject bit = Put(big ? "DrillBit" : "DrillBitSmall", shape, Vector3.zero), body = Put(big ? "DrillBase" : "DrillBaseSmall", shape, Vector3.zero);
                bit.name = LOP.FlappyGrandPrixFx.DrillPrefix + (big ? $"Big_{BigDrillDegrees:F0}" : $"Small_{SmallDrillDegrees:F0}");
                foreach (GameObject part in new[] { bit, body }) { part.GetComponent<MeshRenderer>().sharedMaterial = materials["PaletteDrill"]; }
                if (big == false) { continue; }
                foreach (float x in new[] { -3.1f, 3.1f }) { Beacon(shape, $"{m.name}_{x:F0}", new Vector3(x, GP.BigDrill.Length + 3.8f, -1.15f)); }
            }
        }

        // ── 승강기 ──
        private static void Shaft(LOP.FlappyCycleMover m, Transform still)
        {
            GP.Shaft s = GP.Shafts.First(q => Mathf.Abs(q.X - m.transform.position.x) < 0.1f);
            foreach (Transform cage in m.Body)
            {
                Put(s.Up ? "LiftUp" : "LiftDown", cage, Vector3.zero);
                Put("Rope", cage, new Vector3(0f, GP.SlabTop - 0.05f, 0.1f), new Vector3(1f, s.Spacing - GP.SlabTop + GP.SlabBottom + 0.1f, 1f));
                foreach (float x in new[] { -s.HalfWidth + 0.05f, s.HalfWidth - 0.05f }) { Beacon(cage, $"{m.name}_{cage.name}_{x:F0}", new Vector3(x, 0.2f, -0.85f)); }
            }
            float mid = (float)GP.Mid(s.X), edge = s.HalfWidth + 0.35f;
            Transform t = Course.Child(still, $"ShaftLook_{s.X:F0}", new Vector3(s.X, mid, 0f));
            Quad(t, "Well", s.Up ? "WellUp" : "WellDown", new Vector3(0f, 0f, 2.4f), new Vector2(edge * 2f, 30f), new Rect(0, 0, 1, 1));
            var guide = new Quads();
            foreach (float x in new[] { -edge, edge })
            {
                guide.Add(new Vector3(x - 0.14f, -15f, 1.1f), new Vector3(x + 0.14f, -15f, 1.1f), new Vector3(x + 0.14f, 15f, 1.1f), new Vector3(x - 0.14f, 15f, 1.1f), Vector3.back);
                for (float y = -14.4f; y < 15f; y += 1.2f)
                {
                    guide.Add(new Vector3(x - 0.26f, y, 1.08f), new Vector3(x + 0.26f, y, 1.08f), new Vector3(x + 0.26f, y + 0.12f, 1.08f), new Vector3(x - 0.26f, y + 0.12f, 1.08f), Vector3.back);
                }
            }
            Mesh(t, "Guides", guide, "Guide", new Vector3(s.X, mid, 0f), local: true);
            Transform spin = Course.Child(t, $"{SpinPrefix}Sheave_{(s.Up ? "+" : "-")}150_{s.X:F0}", new Vector3(0f, 6.2f, 1.6f));
            Put("Sheave", spin, Vector3.zero, Vector3.one * 1.5f);
        }

        // ── 낙석 ──
        private static void Rockfall(LOP.FlappyRockfall r, Transform still)
        {
            Put("Boulder", r.Rock, Vector3.zero, Vector3.one * (r.Size * 0.5f)).name = "Look";   // 낙석 예고(FlappyRockfallWarnFx)가 이 이름을 복사해 쓴다
            float x = r.transform.position.x, half = r.Size * 0.5f + 0.35f;
            foreach (float s in new[] { -1f, 1f })
            {
                float px = x + s * (half + 0.25f);
                Put("ChuteRim", still, new Vector3(px, (float)GP.Ceil(px), RockFront + 1.0f));
            }
            //  천장 구멍 — 바위 앞면에 어두운 굴뚝을 그려, 돌이 어디서 나오는지 보인다.
            var hole = new Quads();
            float y0 = (float)GP.Ceil(x - half), y1 = (float)GP.Ceil(x + half);
            hole.Add(new Vector3(x - half, y0, HoleFront), new Vector3(x + half, y1, HoleFront), new Vector3(x + half, y1 + 5f, HoleFront), new Vector3(x - half, y0 + 5f, HoleFront), Vector3.back);
            Mesh(still, $"Chute_{x:F0}", hole, "Hole", Vector3.zero);
            Beacon(r.transform, r.name, new Vector3(half + 1.1f, 0.55f, RockFront - 0.2f));
        }

        //  열차가 빠져나가는 바닥 갱도 — 없으면 열차가 맨바닥을 뚫고 들어가는 것처럼 보인다. 몸이 닿는 바닥은 그대로다.
        private static void TrainExit(Transform still)
        {
            const float from = 291.2f, to = 295f, front = HoleFront;
            float y0 = (float)GP.Floor(from), y1 = (float)GP.Floor(to);
            var hole = new Quads();
            hole.Add(new Vector3(from, y0 - 5f, front), new Vector3(to, y1 - 5f, front), new Vector3(to, y1, front), new Vector3(from, y0, front), Vector3.back);
            hole.Add(new Vector3(from, y0 + 0.03f, front), new Vector3(to, y1 + 0.03f, front), new Vector3(to, y1 + 0.03f, 0.2f), new Vector3(from, y0 + 0.03f, 0.2f), Vector3.up);
            Mesh(still, "TrainExit", hole, "Hole", Vector3.zero);
        }

        // ── 관중·중계 ──
        private static void Stands(Transform root)
        {
            const float gap = 0.98f, size = 0.8f;
            string[] fans = { "FanRed", "FanBlue", "FanGreen" };
            foreach (var (name, x0, count, dy, rows) in new[] { ("start", 1f, 15, -1.9f, 2), ("cave", 286f, 9, 2.6f, 1), ("lift", 366f, 6, 1.6f, 1), ("end", 522f, 22, -4.6f, 2) })
            {
                float y0 = (float)GP.Mid(x0 + count * 0.5f) + dy;
                for (int r = 0; r < rows; r++)
                {
                    float y = y0 + r * 1.35f, z = StandZ + r * 0.9f;
                    Transform row = Course.Child(root, $"Stand_{name}_{r}", new Vector3(x0, y, z));
                    for (float x = 1.5f; x < count * gap + 1f; x += 3f) { Put("Stand", row, new Vector3(x - 0.5f, 0f, 0f)); }
                    for (int i = 0; i < count; i++)
                    {
                        Transform fan = Course.Child(row, $"{CrowdPrefix}{name}_{r}_{i}", new Vector3(i * gap + (r % 2) * 0.45f, 0f, -0.1f));
                        Put(fans[(i * 2 + r + (int)(Hash(i + r * 9) * 3)) % 3], fan, Vector3.zero, Vector3.one * size);
                    }
                }
            }
        }

        private static void Signs(Transform parent)
        {
            Transform t = Course.Child(parent, "Signs", Vector3.zero);
            Rect down = Cell(0, 512, 512, 160), upward = Cell(512, 512, 512, 160), dive = Cell(0, 672, 512, 160), sink = Cell(512, 672, 512, 160);
            Vector2 small = new Vector2(4.2f, 1.31f);
            Arrow(26f, -2.4f, sink);
            Arrow(170f, (float)GP.Rail(170) + 5.9f, down);
            Arrow(178.5f, (float)GP.Rail(178.5) + 5.9f, down);
            Arrow(207f, (float)GP.Rail(207) - 3.4f, upward, 0.3f);
            Arrow(300f, (float)GP.Mid(300) + 3.6f, down);
            Arrow(325f, (float)GP.Mid(325) + 4.6f, upward);
            Arrow(463f, (float)GP.Ceil(463) + 2.6f, dive, RockFront - 0.22f);
            Quad(t, "Title", "Signs", new Vector3(5.2f, 4.6f, 2.4f), new Vector2(12f, 2.25f), Cell(0, 0, 1024, 192));

            void Arrow(float x, float y, Rect cell, float z = 2.2f) => Quad(t, $"Sign_{x:F0}", "Signs", new Vector3(x, y, z), small, cell);
        }

        private static void Landmarks(Transform still, Transform root)
        {
            Transform t = Course.Child(still, "Landmarks", Vector3.zero);
            Put("Booth", t, new Vector3(133f, -23.2f, 2.4f));
            Quad(t, "BoothSign", "Signs", new Vector3(133f, -23.2f + 2.76f, 1.5f), new Vector2(5.4f, 0.675f), Cell(0, 192, 1024, 128));

            float gate = (float)GP.Floor(GP.Length);
            Put("Arch", t, new Vector3(GP.Length, gate, 0f));
            Quad(t, "ArchSign", "Signs", new Vector3(GP.Length, gate + 10.25f, 0.05f), new Vector2(3.4f, 1.02f), Cell(0, 320, 640, 192));
            //  결승선: 반투명 줄무늬.
            var line = new Quads();
            for (int i = 0; i < 10; i++) { Box(line, new Vector3(GP.Length, gate + 0.3f + i * 0.9f, 0.3f), 0.25f, 0.24f); }
            Mesh(t, "FinishStripe", line, "FinishStripe", Vector3.zero);

            float tower = (float)GP.Floor(518);
            Put("Headframe", t, new Vector3(516f, tower, 5f));
            Transform spin = Course.Child(t, $"{SpinPrefix}Headframe_+75_0", new Vector3(516f, tower + 10.6f, 4.6f));
            Put("Sheave", spin, Vector3.zero, Vector3.one * 2.1f);

            Bunting(t, -9f, 26f, x => 6.9f);
            Bunting(t, 520f, 552f, x => (float)GP.Mid(534) + 7.0f);
            foreach (var (x, y) in new[] { (22f, 5.4f), (541f, (float)GP.Mid(534) + 8.2f) })
            {
                var sun = new Quads();
                RoundedBox(sun, new Vector3(x, y, FarZ + 3f), 2.6f, 2.6f, 2.6f);
                Mesh(t, $"Sun_{x:F0}", sun, "Sun", Vector3.zero);
            }
        }

        private static void Bunting(Transform parent, float from, float to, System.Func<float, float> height)
        {
            var rope = new Quads();
            float Y(float x) => height(x) - Mathf.Abs(Mathf.Sin((x - from) * 0.32f)) * 1.1f + 0.4f;
            int i = 0;
            for (float x = from; x < to; x += 1.1f, i++)
            {
                rope.Add(new Vector3(x, Y(x) - 0.05f, 1.6f), new Vector3(x + 1.1f, Y(x + 1.1f) - 0.05f, 1.6f), new Vector3(x + 1.1f, Y(x + 1.1f), 1.6f), new Vector3(x, Y(x), 1.6f), Vector3.back);
                Put("Flag", parent, new Vector3(x + 0.55f, Y(x + 0.55f), 1.5f)).GetComponentInChildren<MeshRenderer>().sharedMaterial = materials[$"Flag{i % 4}"];
            }
            Mesh(parent, $"Bunting_{from:F0}", rope, "Guide", Vector3.zero);
        }

        // ── 재질 ──
        private static void Materials()
        {
            Directory.CreateDirectory(MaterialDir);
            materials = new Dictionary<string, Material>();
            Texture2D palette = Texture(TextureDir + "/grand_prix_palette.png", FilterMode.Point, false);
            Texture2D signs = Texture(TextureDir + "/grand_prix_signs.png", FilterMode.Trilinear, true);
            Texture2D air = Paint(TextureDir + "/grand_prix_air.png", 1024, 32, AirAt);
            Texture2D glow = Paint(TextureDir + "/grand_prix_glow.png", 64, 64, (u, v) =>
            {
                float r = Mathf.Clamp01(Vector2.Distance(new Vector2(u, v), Vector2.one * 0.5f) * 2f);
                return new Color(1f, 1f, 1f, Mathf.Pow(1f - r, 1.4f));
            });

            Toon("Palette", Color.white, palette);
            Toon("PaletteDrill", Color.white, palette);
            materials["PaletteDrill"].SetFloat("_DepthScale", DrillFlat);
            materials["PaletteDrill"].SetColor("_ShadowColor", Hex("b4a8b6"));
            //  위 드릴은 옆면이 아래를 봐서 그대로면 통째로 그늘이다 — 밝은 단을 넓혀 쇠가 하얗게 보이게 한다.
            materials["PaletteDrill"].SetFloat("_MidThreshold", 0.24f);
            materials["PaletteDrill"].SetFloat("_LightThreshold", 0.42f);
            materials["PaletteDrill"].SetFloat("_Softness", 0.2f);   // 쇠의 둥근 면이 부드럽게 어두워지게
            Toon("Rock", Hex("5c2f22"));
            Toon("RockStone", Hex("b4633f"));
            foreach (string stone in new[] { "Rock", "RockStone" })
            {
                materials[stone].SetColor("_ShadowColor", Hex("a5807c"));
                materials[stone].SetFloat("_Softness", 0.2f);
                materials[stone].SetFloat("_RimStrength", 0f);
            }
            Toon("OreMint", Hex("64cdb9")); Toon("OreGold", Hex("eab85c"));
            Unlit("OreShine", Hex("fff6dc"));
            Toon("Ledge", Hex("8a4a35"));
            Toon("Flag0", Hex("ff8a3d")); Toon("Flag1", Hex("ffe45c")); Toon("Flag2", Hex("5fd3ff")); Toon("Flag3", Hex("ff8fb1"));
            Toon("Guide", Hex("5a6398"));
            Toon("RailMetal", Hex("fff0cf"));
            Unlit("Rim", Hex("ffe8c4"));
            Unlit("Hole", Hex("160f13"));
            Unlit("Beacon", Hex("7a2a30"));
            Unlit("Sun", Hex("fff6c8"));
            Unlit("Air", Color.white, air);
            Unlit("Signs", Color.white, signs);
            Unlit("Far", Hex("20110d"));
            Unlit("Timber", Hex("5a3022"));
            foreach (var (layer, color) in new[] { ("WorkFar", "301b15"), ("WorkMid", "44261c"), ("WorkNear", "5a3022"), ("WorkWheel", "774029") })
            {
                Toon(layer, Hex(color));
                materials[layer].SetColor("_ShadowColor", Hex("a08a90"));
                materials[layer].SetFloat("_RimStrength", 0f);
            }
            Unlit("Lamp", Hex("ffc96a"));
            Unlit("LampGlow", Hex("ff9a3c", 0.4f), glow);
            Unlit("WellUp", Hex("e8936a", 0.3f));
            Unlit("WellDown", Hex("5f7cc8", 0.32f));
            Unlit("FinishStripe", new Color(1f, 1f, 1f, 0.65f));
        }

        private static Color AirAt(float u, float v)
        {
            float from = -Course.EndMargin - 30f, x = Mathf.Lerp(from, GP.Length + Course.EndMargin + 30f, u);
            int i = 1;
            while (i < Air.Length - 1 && Air[i].x < x) { i++; }
            float t = Mathf.Clamp01((x - Air[i - 1].x) / (Air[i].x - Air[i - 1].x));
            return Color.Lerp(Color.Lerp(Hex(Air[i - 1].bottom), Hex(Air[i].bottom), t), Color.Lerp(Hex(Air[i - 1].top), Hex(Air[i].top), t), v);
        }

        private static void Toon(string name, Color color, Texture2D map = null)
        {
            Material m = Load(name, "LOP/Toon");
            m.SetColor("_BaseColor", color);
            m.SetTexture("_BaseMap", map);
            m.SetFloat("_OutlineWidth", 0f);
            m.SetShaderPassEnabled("SRPDefaultUnlit", false);   // 외곽선은 캐릭터만(ADR-0017)
            m.enableInstancing = true;
        }

        private static void Unlit(string name, Color color, Texture2D map = null)
        {
            Material m = Load(name, "Universal Render Pipeline/Unlit");
            m.SetColor("_BaseColor", color);
            m.SetTexture("_BaseMap", map);
            if (color.a >= 1f) { return; }
            m.SetFloat("_Surface", 1f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_ZWrite", 0);
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }

        private static Material Load(string name, string shader)
        {
            string path = $"{MaterialDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                AssetDatabase.CreateAsset(new Material(Shader.Find(shader)), path);
                m = AssetDatabase.LoadAssetAtPath<Material>(path);
            }
            EditorUtility.SetDirty(m);
            return materials[name] = m;
        }

        private static Texture2D Paint(string path, int width, int height, System.Func<float, float, Color> at)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            for (int y = 0; y < height; y++) { for (int x = 0; x < width; x++) { tex.SetPixel(x, y, at(x / (width - 1f), y / (height - 1f))); } }
            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            if (File.Exists(path) == false || File.ReadAllBytes(path).SequenceEqual(png) == false)
            {
                File.WriteAllBytes(path, png);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
            return Texture(path, FilterMode.Bilinear, false);
        }

        private static Texture2D Texture(string path, FilterMode filter, bool mipmaps)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer.filterMode != filter || importer.mipmapEnabled != mipmaps || importer.wrapMode != TextureWrapMode.Clamp || importer.textureCompression != TextureImporterCompression.Uncompressed)
            {
                importer.filterMode = filter;
                importer.mipmapEnabled = mipmaps;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.alphaIsTransparency = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Color Hex(string rgb, float alpha = 1f)
        {
            ColorUtility.TryParseHtmlString("#" + rgb, out Color c);
            c.a = alpha;
            return c;
        }

        // ── 도우미 ──
        private static GameObject Put(string part, Transform parent, Vector3 at, Vector3? scale = null, float degrees = 0f)
        {
            Transform t = Course.Child(parent, part, at);
            t.localRotation = Quaternion.Euler(0f, 0f, degrees);
            t.localScale = scale ?? Vector3.one;
            var source = models[part].GetComponentInChildren<MeshFilter>();
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
            var r = t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials.Select(m => materials[m.name == "Flag" ? "Flag0" : m.name]).ToArray();
            RenderOnly(r);
            parts++;
            return t.gameObject;
        }

        private static void Beacon(Transform parent, string name, Vector3 at) => Put("Beacon", parent, at).name = BeaconPrefix + name;

        private static void RenderOnly(Renderer r)
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private static GameObject Quad(Transform parent, string name, string material, Vector3 at, Vector2 size, Rect uv)
        {
            var q = new Quads();
            float w = size.x * 0.5f, h = size.y * 0.5f;
            q.Add(new Vector3(-w, -h), new Vector3(w, -h), new Vector3(w, h), new Vector3(-w, h), Vector3.back,
                  new Vector2(uv.xMin, uv.yMin), new Vector2(uv.xMax, uv.yMin), new Vector2(uv.xMax, uv.yMax), new Vector2(uv.xMin, uv.yMax));
            return Mesh(parent, name, q, material, at, local: true);
        }

        //  간판 그림(1024×1024, 위에서부터 잰 화소) → UV.
        private static Rect Cell(float x, float y, float w, float h) => new Rect(x / 1024f, 1f - (y + h) / 1024f, w / 1024f, h / 1024f);

        private static GameObject Mesh(Transform parent, string name, Quads quads, string material, Vector3 at, bool local = false)
        {
            var go = new GameObject(name) { layer = LayerMask.NameToLayer("Default") };
            go.transform.SetParent(parent, worldPositionStays: false);
            if (local && at.x == parent.position.x && at.y == parent.position.y) { go.transform.localPosition = Vector3.zero; }
            else { go.transform.localPosition = at; }
            go.AddComponent<MeshFilter>().sharedMesh = quads.ToMesh(name);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = materials[material];
            RenderOnly(r);
            return go;
        }

        private static void Box(Quads q, Vector3 c, float w, float h)
            => q.Add(c + new Vector3(-w, -h), c + new Vector3(w, -h), c + new Vector3(w, h), c + new Vector3(-w, h), Vector3.back);

        private static void RoundedBox(Quads q, Vector3 c, float halfW, float halfH, float r)
        {
            const int corner = 5;
            var ring = new List<Vector3>();
            for (int k = 0; k < 4; k++)
            {
                var o = new Vector3((k == 0 || k == 3 ? 1 : -1) * (halfW - r), (k < 2 ? 1 : -1) * (halfH - r));
                for (int i = 0; i <= corner; i++)
                {
                    float a = (k * 90f + i * 90f / corner) * Mathf.Deg2Rad;
                    ring.Add(c + o + new Vector3(Mathf.Cos(a), Mathf.Sin(a)) * r);
                }
            }
            q.Fan(c, ring, Vector3.back);
        }

        private static float Hash(float n) => Mathf.Repeat(Mathf.Sin(n * 127.1f) * 43758.547f, 1f);

        /// <summary>면을 모아 메시 하나로. 법선은 준 값을 쓰고, 도는 방향은 법선에 맞춘다.</summary>
        private sealed class Quads
        {
            private readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            private readonly List<Vector2> uv = new List<Vector2>();
            private readonly List<int> t = new List<int>();

            public bool Any => v.Count > 0;

            public void Add(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Vector2 ua = default, Vector2 ub = default, Vector2 uc = default, Vector2 ud = default)
            {
                int s = v.Count;
                v.AddRange(new[] { a, b, c, d });
                uv.AddRange(new[] { ua, ub, uc, ud });
                for (int i = 0; i < 4; i++) { n.Add(normal); }
                bool front = Vector3.Dot(Vector3.Cross(b - a, c - a), normal) > 0f;
                t.AddRange(front ? new[] { s, s + 1, s + 2, s, s + 2, s + 3 } : new[] { s, s + 2, s + 1, s, s + 3, s + 2 });
            }

            public void Fan(Vector3 center, List<Vector3> ring, Vector3 normal)
            {
                int s = v.Count;
                v.Add(center);
                v.AddRange(ring);
                for (int i = 0; i <= ring.Count; i++) { n.Add(normal); uv.Add(Vector2.zero); }
                bool front = Vector3.Dot(Vector3.Cross(ring[0] - center, ring[1] - center), normal) > 0f;
                for (int i = 0; i < ring.Count; i++)
                {
                    int p = s + 1 + i, q = s + 1 + (i + 1) % ring.Count;
                    t.AddRange(front ? new[] { s, p, q } : new[] { s, q, p });
                }
            }

            /// <summary>납작한 판을 둥글게 보이게 — 가운데는 앞을, 가장자리는 바깥을 보는 법선을 준다. ring은 가운데에서 잰 자리.</summary>
            public void Dome(Vector3 center, List<Vector3> ring)
            {
                int s = v.Count, m = ring.Count;
                (float at, float tilt)[] steps = { (0.5f, 0.28f), (0.8f, 0.8f), (1f, 1.35f) };
                v.Add(center); n.Add(Vector3.back); uv.Add(Vector2.zero);
                foreach (var (at, tilt) in steps)
                {
                    foreach (Vector3 p in ring)
                    {
                        v.Add(center + p * at);
                        n.Add(p.normalized * Mathf.Sin(tilt) + Vector3.back * Mathf.Cos(tilt));
                        uv.Add(Vector2.zero);
                    }
                }
                //  고리는 반시계로 돈다 — 카메라(−z)에서 보이는 쪽은 그 반대로 감는다.
                for (int i = 0; i < m; i++)
                {
                    int j = (i + 1) % m;
                    t.AddRange(new[] { s, s + 1 + j, s + 1 + i });
                    for (int k = 0; k + 1 < steps.Length; k++)
                    {
                        int a = s + 1 + k * m + i, b = s + 1 + k * m + j;
                        t.AddRange(new[] { a, b, b + m, a, b + m, a + m });
                    }
                }
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                if (v.Count > 65000) { m.indexFormat = IndexFormat.UInt32; }
                m.SetVertices(v);
                m.SetNormals(n);
                if (uv.Exists(p => p != Vector2.zero)) { m.SetUVs(0, uv); }
                m.SetTriangles(t, 0);
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
