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
    /// 앞에 서는 물건과 배경은 그림 판(Props·Workings)이고, 도는 드릴 날처럼 입체여야 하는 것만 <c>Tools/Blender/grand_prix_parts.py</c>의 FBX다.
    ///
    /// <para><b>움직이는 그림은 움직이는 Transform의 자식</b>으로 두고 정적 배칭을 걸지 않는다. 클라 연출(<c>FlappyGrandPrixFx</c>)이
    /// 찾는 것은 이름 앞머리로 약속한다(<see cref="LOP.FlappyGrandPrixFx"/>).</para>
    /// </summary>
    internal static partial class FlappyGrandPrixDressing
    {
        private const string CrowdPrefix = LOP.FlappyGrandPrixFx.CrowdPrefix, BeaconPrefix = LOP.FlappyGrandPrixFx.BeaconPrefix, SpinPrefix = LOP.FlappyGrandPrixFx.SpinPrefix;
        private const string ModelDir = "Assets/Art/Models/MineGrandPrix", MaterialDir = "Assets/Art/Materials/MineGrandPrix", TextureDir = "Assets/Art/Textures/MineGrandPrix";

        //  바위 앞면(카메라 쪽 z)과 뒷면. 새는 z 0에서 나니 뒷모서리가 z 0이면 그려진 선이 곧 판정선이다.
        private const float RockFront = -1.25f, RockDepth = 46f, ChunkLength = 40f, RimWidth = 0.1f, RockTile = 12f;
        private const float HoleFront = RockFront - 0.2f;   // 바위에 박힌 돌·광맥보다 앞 — 구멍 위에 광맥이 떠 보이지 않게
        private const float BackdropZ = 17f, FarZ = 12f, StandZ = 3.2f;

        //  막마다 공기 색(x, 위, 아래) — 출발과 결승만 지상의 햇빛, 그 사이는 등불 켠 흙빛 굴이다.
        //  굴은 새·열차·장애물보다 어둡게 둔다. 밝은 흙색이면 주황 물건이 배경에 묻힌다.
        private static readonly (float x, string top, string bottom)[] Air =
        {
            (0f, "ffe9bf", "ffc9a0"), (24f, "ffe9bf", "ffc9a0"), (46f, "2b1812", "1c0e0a"), (478f, "2b1812", "1c0e0a"),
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
                if (m.name.StartsWith("Pad_")) { Pad(m.Body); }
                else if (m.name.StartsWith("Shaft_")) { Shaft(m, still); }
                else { Digger(m); }
            }
            foreach (var r in root.GetComponentsInChildren<LOP.FlappyRockfall>()) { Rockfall(r, still); }
            ShaftRopes(still);
            TrainExit(still);
            foreach (var m in root.GetComponentsInChildren<LOP.FlappyPathMover>()) { Runner(m); }
            foreach (Transform t in still.GetComponentsInChildren<Transform>())
            {
                if (t.name.StartsWith(SpinPrefix) == false && t.name.StartsWith(BeaconPrefix) == false && t.name.StartsWith(LOP.FlappyGrandPrixFx.WavePrefix) == false && t.GetComponentInParent<Animator>() == null)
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
                var face = new Quads { Tile = RockTile, Origin = origin };
                var shade = new Quads();
                var rim = new Quads();
                var ledge = new Quads();
                for (int i = 0; i + 1 < p.Count; i++)
                {
                    Vector3 a = (Vector3)p[i] - origin, b = (Vector3)p[i + 1] - origin;
                    Vector3 n = Vector3.Cross(b - a, Vector3.forward).normalized;
                    if (n.y * side < 0f) { n = -n; }     // 바위 속 쪽
                    Vector3 z = Vector3.forward * RockFront, deep = Vector3.up * side * RockDepth;
                    face.Add(a + z, b + z, b + z + deep, a + z + deep, Vector3.back);
                    //  앞면 가장자리의 밝은 띠와 안쪽 면(윗면). 윗면 뒷모서리(z 0)가 판정선이다.
                    Vector3 lift = Vector3.back * 0.02f;
                    float slant = 1f / Mathf.Max(0.35f, Mathf.Abs(n.y));
                    Vector3 w = Vector3.up * side * RimWidth * Mathf.Min(2f, slant);
                    rim.Add(a + z + lift, b + z + lift, b + z + lift + w, a + z + lift + w, Vector3.back);
                    ledge.Add(a + z, b + z, b, a, -n);
                    //  가장자리 바로 안쪽의 그늘 — 테두리가 바위에서 떠 보이게 한다.
                    Vector3 inward = Vector3.up * side * 2.2f, near = z + Vector3.back * 0.01f;
                    shade.Add(a + near, b + near, b + near + inward, a + near + inward, Vector3.back, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
                    //  판정선(z 0)을 밝은 줄로 — 새가 닿는 곳은 앞 모서리가 아니라 여기다.
                    Vector3 up3 = -n * 0.015f, line3 = Vector3.back * 0.22f;
                    rim.Add(a + line3 + up3, b + line3 + up3, b + up3, a + up3, -n);
                }
                Mesh(parent, $"{name}_{from:F0}", face, "Rock", origin);
                if (shade.Any) { Mesh(parent, $"{name}Shade_{from:F0}", shade, "RockShade", origin); }
                Mesh(parent, $"{name}Rim_{from:F0}", rim, "Rim", origin);
                Mesh(parent, $"{name}Ledge_{from:F0}", ledge, "Ledge", origin);

                //  바위에 박힌 보석. 자리는 x로 정해 굽기마다 같다.
                var gems = new Quads();
                float seed = up ? 91f : 0f;
                for (float x = p[0].x + 1.5f; x < p[p.Count - 1].x - 1.5f; x += 3.1f)
                {
                    if (Hash(x * 5.3f + seed) > 0.42f || InMouth(x + 1.2f, up)) { continue; }
                    float size = 1.5f + 0.8f * Hash(x * 7f + seed), cx = x + 1.2f, cy = Edge(cx, size * 0.6f, up) + side * (size * 0.55f + 0.5f + Hash(x + seed) * 1.6f);
                    float turn = ((up ? 180f : 0f) + (Hash(x * 1.3f + seed) - 0.5f) * 50f) * Mathf.Deg2Rad;
                    Vector3 c = new Vector3(cx, cy, RockFront - 0.05f) - origin, r = new Vector3(Mathf.Cos(turn), Mathf.Sin(turn)) * size * 0.5f, u = new Vector3(-r.y, r.x);
                    Rect art = Hash(x * 2.3f + seed) < 0.5f ? MintArt : GoldArt;
                    gems.Add(c - r - u, c + r - u, c + r + u, c - r + u, Vector3.back, new Vector2(art.xMin, art.yMin), new Vector2(art.xMax, art.yMin), new Vector2(art.xMax, art.yMax), new Vector2(art.xMin, art.yMax));
                }
                if (gems.Any) { Mesh(parent, $"{name}Gems_{from:F0}", gems, "RockGem", origin); }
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

            Outdoors(parent);
            Workings(parent);
        }

        // ── 레일 ──
        private static void RailsAndTies(Transform parent)
        {
            Transform t = Course.Child(parent, "Rails", Vector3.zero);
            Rail(t, "TrainRail", GP.Rail, 124f, 294f);
            for (float x = 124.5f; x < 292f; x += 1.2f) { Put("Tie", t, new Vector3(x, (float)GP.Rail(x) - 0.06f, 0f), Vector3.one, Slope(GP.Rail, x)); }
            var legs = new Quads();
            for (float x = 150f; x < 288f; x += 3f)
            {
                const float tall = 9f, half = tall * 138f / 557f * 0.5f;
                float y = (float)GP.Rail(x) - 0.25f - tall;
                Card(legs, TrestleArt, new Vector2(x - half, y), new Vector2(x + half, y), tall, 0.65f);
            }
            Mesh(t, "Trestles", legs, "WorkTrestle", Vector3.zero);
            //  광차 비탈: 열차와 같은 레일이 바닥에 깔리고 양 끝은 땅속으로 들어간다.
            //  길 가운데에 깔면 낮게 볼 때 바위 앞 모서리에 가린다. 그래서 앞쪽 레일이 모서리 바로 앞에 오게 당기고, 땅속으로 들어가는 데서만 도로 물린다.
            float Near(float x) => -0.65f * Mathf.Clamp01(1f - (float)(GP.Floor(x) + 0.12 - GP.TubRail(x)) / 0.15f);
            Rail(t, "TubRail", GP.TubRail, 452f, 509f, Near);
            for (float x = 452.5f; x < 509f; x += 1.2f) { Put("Tie", t, new Vector3(x, (float)GP.TubRail(x) - 0.06f, Near(x)), Vector3.one, Slope(GP.TubRail, x)); }
            Cableway(t);
            //  바위에서 나오는 자리의 경고등 — 나오기 전부터 깜박여, 그 위를 날던 선수가 갑자기 맞지 않게 한다.
            ExitLamp("Tub", GP.TubExitX, GP.TubExitLead, up: false);
            ExitLamp("TubHanging", GP.TubExitX, GP.TubExitLead, up: true);
            Portal(t, "CartIn", GP.CartIn.to, GP.CartIn.from, (float)GP.TubRail(GP.CartIn.to) + PortalHeight, up: false);
            Portal(t, "CartOut", GP.CartOut.from, GP.CartOut.to, (float)GP.TubRail(GP.CartOut.from) + PortalHeight, up: false);
            Portal(t, "BasketIn", GP.BasketIn.to, GP.BasketIn.from, -55.3f, up: true);
            Beacon(t, $"{LOP.FlappyGrandPrixFx.ExitLamp}Tub_{GP.CartExitLead:F0}", new Vector3(GP.CartOut.from + 0.1f, (float)GP.TubRail(GP.CartOut.from) + PortalHeight + 0.62f, RockFront - 0.3f));

            void ExitLamp(string coming, float x, float lead, bool up)
                => Beacon(t, $"{LOP.FlappyGrandPrixFx.ExitLamp}{coming}_{lead:F0}", new Vector3(x, up ? (float)GP.Ceil(x) + 0.6f : (float)GP.Floor(x) - 0.6f, RockFront - 0.2f));
        }

        //  갱도 틀 뒤로 광맥이 비치지 않게 비워 둘 자리.
        private static bool InMouth(float x, bool up)
            => up == false && new[] { GP.CartIn, GP.CartOut }.Any(m => x > m.from - 1.3f && x < m.to + 1.3f);

        private const float PortalHeight = 2.75f;

        //  바위에 붙은 나무 터널. 옆면을 널빤지로 막아, 입구로 들어간 것이 그대로 가려진다. 널빤지는 비탈 모양대로 잘린다.
        //  바닥에 서면 edge가 지붕 높이, 천장에 매달리면 edge가 밑판 높이다.
        private static void Portal(Transform parent, string name, float front, float back, float edge, bool up)
        {
            //  광차 바퀴와 바구니 테두리가 바위보다 앞으로 나와 있어 그보다 앞에 세운다.
            const float thick = 0.46f, board = 0.5f, z = RockFront - 0.55f;
            float dir = Mathf.Sign(front - back), rock = up ? 1f : -1f, left = Mathf.Min(front, back), right = Mathf.Max(front, back);
            float Edge(float x) => (float)(up ? GP.Ceil(x) : GP.Floor(x));
            float foot = Edge(front) + rock * 0.5f;
            var far = new Quads();
            Beam(far, new Vector2(front + dir * 0.3f, edge), new Vector2(front + dir * 0.3f, foot), thick * 0.8f, 1.5f);
            Painted(parent, $"{name}FarPost", far);
            var side = new Quads();
            const int strips = 24;
            for (int i = 0; i < strips; i++)
            {
                float u0 = i / (float)strips, u1 = (i + 1f) / strips, x0 = Mathf.Lerp(left, right, u0), x1 = Mathf.Lerp(left, right, u1);
                for (int n = 0; n < 12; n++)
                {
                    float y = up ? edge + n * board : edge - (n + 1) * board, end = y + board;
                    float a0 = up ? y : Mathf.Clamp(Edge(x0), y, end), a1 = up ? y : Mathf.Clamp(Edge(x1), y, end);
                    float b0 = up ? Mathf.Clamp(Edge(x0), y, end) : end, b1 = up ? Mathf.Clamp(Edge(x1), y, end) : end;
                    if (b0 - a0 < 1e-3f && b1 - a1 < 1e-3f) { break; }
                    Vector2 Uv(float u, float at) => new Vector2(StandArt.x + StandArt.width * Mathf.Lerp(0.2f, 0.8f, u), StandArt.y + StandArt.height * (at - y) / board);
                    side.Add(new Vector3(x0, a0, z), new Vector3(x1, a1, z), new Vector3(x1, b1, z), new Vector3(x0, b0, z), Vector3.back,
                        Uv(u0, a0), Uv(u1, a1), Uv(u1, b1), Uv(u0, b0));
                }
            }
            Painted(parent, $"{name}Side", side);
            var wood = new Quads();
            Beam(wood, new Vector2(front, edge), new Vector2(front, foot), thick, z - 0.02f);
            Beam(wood, new Vector2(front + dir * 0.6f, edge), new Vector2(back - dir * 0.9f, edge), thick, z - 0.04f);
            Painted(parent, $"{name}Frame", wood);
        }

        private static void Beam(Quads q, Vector2 a, Vector2 b, float thick, float z)
        {
            if (b.x < a.x) { (a, b) = (b, a); }
            Vector2 side = new Vector2(a.y - b.y, b.x - a.x).normalized * thick * 0.5f;
            Vector3 P(Vector2 p) => new Vector3(p.x, p.y, z);
            Rect art = StandArt;
            q.Add(P(a - side), P(b - side), P(b + side), P(a + side), Vector3.back,
                new Vector2(art.xMin, art.yMin), new Vector2(art.xMax, art.yMin), new Vector2(art.xMax, art.yMax), new Vector2(art.xMin, art.yMax));
        }

        //  비탈의 광차와 바구니가 바위로 드나드는 갱도. 꺼지는 발판과 같은 나무 틀을 바위에 박고, 열린 쪽에 널빤지 한 줄을 댄다.
        private static void Mouth(Transform parent, string name, (float from, float to) span, bool up)
        {
            const float deep = 2.5f, plank = 0.42f, over = 0.25f;
            float Edge(float x) => (float)(up ? GP.Ceil(x) : GP.Floor(x));
            int cells = Mathf.Max(2, Mathf.RoundToInt((span.to - span.from) / (deep * 0.72f)));
            var frame = new Quads();
            var lintel = new Quads();
            for (int i = 0; i < cells; i++)
            {
                float a = Mathf.Lerp(span.from, span.to, i / (float)cells), b = Mathf.Lerp(span.from, span.to, (i + 1f) / cells);
                float low = up ? 0.1f : -deep - 0.1f;
                Card(frame, PostArt, new Vector2(a, Edge(a) + low), new Vector2(b, Edge(b) + low), deep, HoleFront);
                float left = i == 0 ? a - over : a, right = i == cells - 1 ? b + over : b;
                float at = up ? 0f : -plank;
                //  휜 자리에서는 곧은 널빤지가 통로로 나오므로 나온 만큼 바위 쪽으로 물린다.
                float outside = 0f;
                for (int s = 1; s < 8; s++)
                {
                    float gap = Edge(Mathf.Lerp(left, right, s / 8f)) - Mathf.Lerp(Edge(left), Edge(right), s / 8f);
                    outside = Mathf.Max(outside, up ? gap : -gap);
                }
                at += up ? outside : -outside;
                Card(lintel, StandArt, new Vector2(left, Edge(left) + at), new Vector2(right, Edge(right) + at), plank, HoleFront - 0.05f);
            }
            Painted(parent, $"{name}Frame", frame);
            Painted(parent, $"{name}Lintel", lintel);
        }

        private static void Rail(Transform parent, string name, System.Func<double, double> y, float from, float to, System.Func<float, float> shift = null)
        {
            var q = new Quads();
            const float w = 0.07f, h = 0.12f;
            for (float x = from; x < to; x += 0.5f)
            {
                foreach (float z in new[] { -0.72f, 0.72f })
                {
                    Vector3 a = new Vector3(x, (float)y(x), z + (shift?.Invoke(x) ?? 0f)), b = new Vector3(x + 0.5f, (float)y(x + 0.5f), z + (shift?.Invoke(x + 0.5f) ?? 0f)), d = Vector3.forward * w, u = Vector3.up * h;
                    q.Add(a - d - u, b - d - u, b - d, a - d, Vector3.back);
                    q.Add(a - d, b - d, b + d, a + d, Vector3.up);
                }
            }
            Mesh(parent, name, q, "RailMetal", Vector3.zero);
        }

        //  바구니 도르래가 타는 줄과, 천장에서 내려와 줄을 밑에서 받치는 받침쇠. 도르래보다 뒤에 둔다.
        private static void Cableway(Transform parent)
        {
            Quads rope = new Quads(), edge = new Quads(), steel = new Quads();
            for (float x = 452f; x < 509f; x += 0.25f)
            {
                Strand(edge, x, 0.085f, 0.12f);
                Strand(rope, x, 0.05f, 0.1f);
            }
            for (float x = 461f; x < 500f; x += 6f)
            {
                if (GP.Cable(x) > GP.Ceil(x) - 0.5) { continue; }   // 바위 속을 지나는 자리
                float y = (float)GP.Cable(x), lean = Slope(GP.Cable, x) * Mathf.Deg2Rad;
                Box(steel, new Vector3(x, (y + (float)GP.Ceil(x)) * 0.5f + 0.1f, 0.14f), 0.11f, ((float)GP.Ceil(x) - y) * 0.5f + 0.25f);
                Vector3 along = new Vector3(Mathf.Cos(lean), Mathf.Sin(lean)) * 0.33f, up = new Vector3(-along.y, along.x) * 0.3f, c = new Vector3(x, y, 0.08f) - up * 1.4f;
                steel.Add(c - along - up, c + along - up, c + along + up, c - along + up, Vector3.back);
            }
            Mesh(parent, "TubCableEdge", edge, "CableEdge", Vector3.zero);
            Mesh(parent, "TubCable", rope, "Cable", Vector3.zero);
            Mesh(parent, "TubCableBrackets", steel, "ShaftRail", Vector3.zero);

            void Strand(Quads q, float x, float half, float z)
            {
                Vector3 a = new Vector3(x, (float)GP.Cable(x), z), b = new Vector3(x + 0.25f, (float)GP.Cable(x + 0.25f), z), up = Vector3.Cross(Vector3.forward, (b - a).normalized) * half;
                q.Add(a - up, b - up, b + up, a + up, Vector3.back);
            }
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
                GameObject bit = Put(big ? "DrillBit" : "DrillBitSmall", shape, Vector3.zero);
                if (big) { DrillBase(shape, GP.BigDrill, BigBaseArt, 8f, 2f); } else { DrillBase(shape, GP.SmallDrill, SmallBaseArt, 6f, 1.5f); }
                bit.name = LOP.FlappyGrandPrixFx.DrillPrefix + (big ? $"Big_{BigDrillDegrees:F0}" : $"Small_{SmallDrillDegrees:F0}");
                bit.GetComponent<MeshRenderer>().sharedMaterial = materials["PaletteDrill"];
                if (big) { Bulbs(shape, drill.name, GP.BigDrill, BigBaseArt, 8f, BigBulbs); } else { Bulbs(shape, drill.name, GP.SmallDrill, SmallBaseArt, 6f, SmallBulbs); }
            }
        }

        //  밑동 그림의 흰 전구 자리(그림 왼쪽 위에서 잰 화소). 빨간 전구를 겹쳐 경고등으로 쓴다 — 드릴 끝 가까이라 늘 화면 안이다.
        private static readonly Vector2[] BigBulbs = { new Vector2(66, 118), new Vector2(200, 118), new Vector2(336, 118), new Vector2(471, 118), new Vector2(606, 118) },
            SmallBulbs = { new Vector2(52, 113), new Vector2(150, 113), new Vector2(248, 113) };

        private static void Bulbs(Transform shape, string name, GP.DrillSize s, Rect art, float tall, Vector2[] at)
        {
            const float radius = 0.36f;
            float perPixel = s.Body * 2f / (art.width * 2048f), high = tall / (art.height * 2048f);
            Vector3[] spots = at.Select(p => new Vector3(-s.Body + p.x * perPixel, s.Length + p.y * high, 0f)).ToArray();
            var bulb = new Quads();
            foreach (Vector3 p in spots) { Face(bulb, new Rect(0f, 0f, 1f, 1f), p.x - radius, p.y - radius, p.x + radius, p.y + radius, 0f); }
            Glow(Mesh(shape, $"{BeaconPrefix}{name}", bulb, "BeaconBulb", Vector3.zero).transform, 1.5f, spots);
        }

        //  켜졌을 때만 보이는 붉은 빛무리(FlappyGrandPrixFx가 켜고 끈다).
        private static void Glow(Transform beacon, float radius, params Vector3[] at)
        {
            float scale = 1f / beacon.localScale.x;
            var q = new Quads();
            foreach (Vector3 p in at) { Face(q, new Rect(0f, 0f, 1f, 1f), (p.x - radius) * scale, (p.y - radius) * scale, (p.x + radius) * scale, (p.y + radius) * scale, -0.25f * scale); }
            Mesh(beacon, LOP.FlappyGrandPrixFx.GlowName, q, "BeaconGlow", Vector3.zero).GetComponent<MeshRenderer>().enabled = false;
        }

        // ── 승강기 ──
        private static void Shaft(LOP.FlappyCycleMover m, Transform still)
        {
            GP.Shaft s = GP.Shafts.First(q => Mathf.Abs(q.X - m.transform.position.x) < 0.1f);
            foreach (Transform cage in m.Body)
            {
                var box = new Quads();
                Face(box, s.Up ? OreBoxArt : WeightArt, -s.HalfWidth, GP.SlabBottom, s.HalfWidth, GP.SlabTop);
                Painted(cage, s.Up ? "LiftUp" : "LiftDown", box);
                //  다음 칸까지 이어지는 줄 두 가닥 — 도르래보다도 뒤에 두어 몸과 바퀴에 가려진다.
                var rope = new Quads();
                foreach (float x in new[] { -0.28f, 0.28f }) { Box(rope, new Vector3(x, s.Spacing * 0.5f, 0.8f), 0.05f, s.Spacing * 0.5f); }
                Mesh(cage, "Ropes", rope, "Cable", Vector3.zero);
                foreach (float x in new[] { -s.HalfWidth + 0.3f, s.HalfWidth - 0.3f })
                {
                    GameObject lamp = Put("Beacon", cage, new Vector3(x, s.Up ? 0f : GP.SlabTop - 0.62f, -0.05f), Vector3.one * 0.5f);
                    lamp.name = $"{BeaconPrefix}{m.name}_{cage.name}_{x:F0}";
                    Glow(lamp.transform, 1f, Vector3.zero);
                }
            }
            float mid = (float)GP.Mid(s.X), edge = s.HalfWidth + 0.35f;
            Transform t = Course.Child(still, $"ShaftLook_{s.X:F0}", new Vector3(s.X, mid, 0f));
            Quad(t, "Well", "Well", new Vector3(0f, 0f, 2.4f), new Vector2(edge * 2f, 30f), new Rect(0, 0, 1, 1));
            var guide = new Quads();
            foreach (float x in new[] { -edge, edge })
            {
                Box(guide, new Vector3(x, 0f, 1.1f), 0.13f, 15f);
                for (float y = -14.4f; y < 15f; y += 2.4f) { Box(guide, new Vector3(x, y, 1.08f), 0.22f, 0.13f); }
            }
            Mesh(t, "Guides", guide, "ShaftRail", new Vector3(s.X, mid, 0f), local: true);
            Transform spin = Course.Child(t, $"{SpinPrefix}Sheave_{(s.Up ? "+" : "-")}150_{s.X:F0}", new Vector3(0f, WheelHeight, 0.7f));
            Sheave(spin, 1.9f, WheelWoodArt, "PropFar");
        }

        private const float WheelHeight = 6f;

        //  도르래끼리 이은 밧줄 — 추가 떨어지는 힘으로 옆 상자가 올라가는 것이 보인다.
        private static void ShaftRopes(Transform still)
        {
            var q = new Quads();
            for (int i = 1; i < GP.Shafts.Length; i++)
            {
                float x0 = GP.Shafts[i - 1].X, x1 = GP.Shafts[i].X, y0 = (float)GP.Mid(x0) + WheelHeight + 1.8f, y1 = (float)GP.Mid(x1) + WheelHeight + 1.8f;
                const int steps = 14;
                for (int k = 0; k < steps; k++)
                {
                    Vector3 a = At(k / (float)steps), b = At((k + 1f) / steps), up = Vector3.up * 0.09f;
                    q.Add(a - up, b - up, b + up, a + up, Vector3.back);
                }
                Vector3 At(float u) => new Vector3(Mathf.Lerp(x0, x1, u), Mathf.Lerp(y0, y1, u) - Mathf.Sin(u * Mathf.PI) * 0.9f, 0.8f);
            }
            Mesh(still, "ShaftRopes", q, "Cable", Vector3.zero);
        }

        private static void Sheave(Transform spin, float radius, Rect art, string material = "PropBack")
        {
            var q = new Quads();
            Face(q, art, -radius, -radius, radius, radius, 0f);
            Painted(spin, "Sheave", q, material);
        }

        // ── 낙석 ──
        private static void Rockfall(LOP.FlappyRockfall r, Transform still)
        {
            var rock = new Quads();
            //  각진 바위의 넓이가 판정 원과 같아지는 크기. 모서리는 조금 나오고 평평한 면은 조금 들어간다.
            float radius = r.Size * 0.5f * 1.1f, x = r.transform.position.x;
            Face(rock, BoulderArt, -radius, -radius, radius, radius, 0f);
            GameObject look = Painted(r.Rock, "Look", rock);   // 낙석 예고(FlappyRockfallWarnFx)가 이 이름을 복사해 쓰고, 떨어지는 동안 돌린다
            look.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-60f, 60f, Hash(x)));   // 줄마다 다르게. 그림에 칠한 빛이 아래에서 오는 것처럼 뒤집히지는 않게
            var band = new Quads();
            Vector3 P(float side, double y) => new Vector3(side * r.Size * 0.5f, (float)y - r.transform.position.y, 0.3f);
            double Top(float side) => GP.Ceil(x + side * r.Size * 0.5f);
            double Low(float side) => GP.Floor(x + side * r.Size * 0.5f);
            band.Add(P(-1f, Low(-1f)), P(1f, Low(1f)), P(1f, Top(1f)), P(-1f, Top(-1f)), Vector3.back, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f));
            Mesh(r.transform, LOP.FlappyRockfallWarnFx.BandName, band, "RockBand", Vector3.zero).GetComponent<MeshRenderer>().enabled = false;
            float half = r.Size * 0.5f + 0.35f;
            var rim = new Quads();
            foreach (float s in new[] { -1f, 1f })
            {
                //  구멍 양옆의 경고 띠. 천장 기울기를 따라 눕힌다.
                float near = x + s * half, far = x + s * (half + 1.5f), left = Mathf.Min(near, far), right = Mathf.Max(near, far);
                Card(rim, LipArt, new Vector2(left, (float)GP.Ceil(left)), new Vector2(right, (float)GP.Ceil(right)), 0.48f, HoleFront - 0.05f);
            }
            Painted(still, $"ChuteRim_{x:F0}", rim);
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
            foreach (var (name, x0, count, dy, rows) in new[] { ("start", 1f, 15, -3.4f, 2), ("cave", 286f, 9, 2.6f, 1), ("lift", 366f, 6, 1.6f, 1), ("end", 522f, 22, -4.6f, 2) })
            {
                float y0 = (float)GP.Mid(x0 + count * 0.5f) + dy;
                for (int r = 0; r < rows; r++)
                {
                    float y = y0 + r * 1.35f, z = StandZ + r * 0.9f;
                    Transform row = Course.Child(root, $"Stand_{name}_{r}", new Vector3(x0, y, z));
                    var planks = new Quads();
                    for (float x = 1.5f; x < count * gap + 1f; x += 3f)
                    {
                        //  다리는 바닥 속까지 — 짧으면 공중에 떠 보인다.
                        for (float leg = -0.3f; y + leg > (float)GP.Floor(x0 + x) - 1f; leg -= 1.9f) { Face(planks, PostArt, x - 1.55f, leg - 1.9f, x - 1.05f, leg, 0.1f); }
                        Face(planks, StandArt, x - 2f, -0.6f, x + 1f, 0f, 0f);
                    }
                    Painted(row, "Planks", planks, "PropBack");
                    for (int i = 0; i < count; i++)
                    {
                        Transform fan = Course.Child(row, $"{CrowdPrefix}{name}_{r}_{i}", new Vector3(i * gap + (r % 2) * 0.45f, 0f, -0.1f));
                        Fan(fan, (i * 2 + r * 3 + (int)(Hash(i + r * 9) * 2f)) % FanCount, size);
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
            Arrow(458.4f, (float)GP.Ceil(458.4) + 2.6f, dive, RockFront - 0.22f);
            Board("TitleBoard", TitleArt, 5.2f, 4.6f, 6.4f, 1.35f, 2.42f);
            Quad(t, "Title", "Signs", new Vector3(5.2f, 4.6f, 2.4f), new Vector2(10f, 1.875f), Cell(0, 0, 1024, 192));

            void Arrow(float x, float y, Rect cell, float z = 2.2f)
            {
                Board($"Board_{x:F0}", BoardArt, x, y, 2.35f, 0.78f, z + 0.02f);
                Quad(t, $"Sign_{x:F0}", "Signs", new Vector3(x, y, z), small, cell);
            }
            void Board(string name, Rect art, float x, float y, float halfW, float halfH, float z)
            {
                var q = new Quads();
                Face(q, art, x - halfW, y - halfH, x + halfW, y + halfH, z);
                Painted(t, name, q, "SignBoard");
            }
        }

        private static void Landmarks(Transform still, Transform root)
        {
            Transform t = Course.Child(still, "Landmarks", Vector3.zero);
            var scenery = new Quads();
            Face(scenery, BoothArt, 133f - 4.4f, -23.2f - 0.55f, 133f + 4.4f, -23.2f + 3.25f, 2.4f);
            Quad(t, "BoothSign", "Signs", new Vector3(133f, -23.2f + 2.6f, 2.3f), new Vector2(6.2f, 0.775f), Cell(0, 192, 1024, 128));

            float gate = (float)GP.Floor(GP.Length);
            Finish(t, GP.Length, gate);

            float tower = Mathf.Min((float)GP.Floor(511), (float)GP.Floor(521)) - 1.2f;
            Face(scenery, HeadframeArt, 516f - 3.8f, tower - 0.6f, 516f + 3.8f, tower + 10.4f, 5f);
            Painted(t, "Scenery", scenery, "PropBack");
            Transform spin = Course.Child(t, $"{SpinPrefix}Headframe_+75_0", new Vector3(516f, tower + 9.85f, 4.6f));
            Sheave(spin, 2.1f, WheelSteelArt);

            Bunting(t, -9f, 26f, x => 6.9f);
            Bunting(t, 520f, 552f, x => (float)GP.Mid(534) + 7.0f);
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
            Toon("PaletteDrill", Hex("fbf0e8"), palette);
            materials["PaletteDrill"].SetFloat("_DepthScale", DrillFlat);
            materials["PaletteDrill"].SetColor("_ShadowColor", Hex("a898a6"));
            //  위 드릴은 옆면이 아래를 봐서 그대로면 통째로 그늘이다 — 밝은 단을 넓혀 쇠가 하얗게 보이게 한다.
            materials["PaletteDrill"].SetFloat("_MidThreshold", 0.24f);
            materials["PaletteDrill"].SetFloat("_LightThreshold", 0.42f);
            materials["PaletteDrill"].SetFloat("_Softness", 0.2f);   // 쇠의 둥근 면이 부드럽게 어두워지게
            Texture2D kit = Texture(TextureDir + "/grand_prix_kit.png", FilterMode.Trilinear, true, painted: true);
            Unlit("Rock", Hex("fff6f0"), Texture(TextureDir + "/grand_prix_rock.png", FilterMode.Trilinear, true, painted: true, repeat: true));
            Unlit("RockShade", Hex("2a100a"), Paint(TextureDir + "/grand_prix_shade.png", 4, 64, (u, v) => new Color(1f, 1f, 1f, 0.72f * (1f - v) * (1f - v))), order: -7);
            Unlit("RockGem", Hex("f0e8e4"), kit, order: -6);
            Unlit("Ledge", Hex("7d4433"));
            Toon("Flag0", Hex("ff8a3d")); Toon("Flag1", Hex("ffe45c")); Toon("Flag2", Hex("5fd3ff")); Toon("Flag3", Hex("ff8fb1"));
            Toon("Guide", Hex("5a6398"));
            Toon("RailMetal", Hex("ccbdcc"));
            Unlit("Rim", Hex("ffe8c4"));
            Unlit("Hole", Hex("160f13"));
            Unlit("Beacon", Hex("7a2a30"));
            Unlit("Air", Color.white, air);
            Unlit("Signs", Color.white, signs, order: -2);
            Unlit("WorkFar", Lifted("d8c8c0", 5f), Texture(TextureDir + "/grand_prix_wall.png", FilterMode.Trilinear, true, painted: true), order: -20);
            Unlit("WorkMid", Lifted("574b48", 4f), kit, order: -19);
            Unlit("WorkNear", Lifted("8a7770", 2.6f), kit, order: -18);
            Unlit("WorkWinch", Lifted("c0aaa2", 1.9f), kit, order: -17);
            Unlit("WorkWheel", Lifted("c8b2aa", 1.9f), kit, order: -16);
            Unlit("WorkLamp", Hex("e8dcd4"), kit, order: -14);
            Unlit("WorkTrestle", Hex("d0b0a0"), kit, order: -4);
            //  굴 안의 흙먼지 — 검은 바탕을 흙빛으로 올리고 먼 구조물을 물러나게 한다. 양 끝은 바깥 풍경으로 옅어진다.
            Unlit("Haze", Hex("96522f"), Paint(TextureDir + "/grand_prix_haze.png", 256, 4, (u, v) => new Color(1f, 1f, 1f, HazeDensity * Mathf.SmoothStep(0f, 1f, Mathf.Min(u, 1f - u) * (HazeTo - HazeFrom) / HazeFade))), order: -15);
            Unlit("LampGlow", Hex("ff9a3c", 0.5f), glow, order: -13);
            Texture2D props = Texture(TextureDir + "/grand_prix_props.png", FilterMode.Trilinear, true, painted: true);
            Unlit("Outdoors", Color.white, Texture(TextureDir + "/grand_prix_outdoors.png", FilterMode.Trilinear, true, painted: true), order: -21);
            Unlit("PropBack", Hex("d8ccc8"), props, order: -5);
            Unlit("PropFar", Hex("a0908c"), props, order: -6);   // 부딪히지 않는 바퀴 — 장애물보다 한 걸음 물러나 보이게
            Unlit("SignBoard", Hex("d8ccc8"), props, order: -3);   // 선로 다리를 그린 다음에 그려 안내판이 가려지지 않게
            Unlit("Prop", Color.white, props, order: -1);
            Unlit("TrainGlow", Hex("ffc766", 0.5f), glow, order: 0);
            Unlit("Well", Hex("150b08", 0.6f), order: -10);
            Unlit("ShaftRail", Hex("6a5a66"));
            Unlit("Cable", Hex("a89078"));
            Unlit("CableEdge", Hex("4a3022"));
            Unlit("PropRoll", Color.white, props, order: 1);      // 구르는 바퀴 → 도르래 막대 → 걸이 차례로 덮는다
            Unlit("PropBar", Color.white, props, order: 2);
            Unlit("PropHanger", Color.white, props, order: 3);
            Unlit("BeaconBulb", BeaconDark, Paint(TextureDir + "/grand_prix_bulb.png", 64, 64, (u, v) => new Color(1f, 1f, 1f, Mathf.Clamp01((0.5f - Vector2.Distance(new Vector2(u, v), Vector2.one * 0.5f)) * 24f))), order: 4);
            Unlit("BeaconGlow", Hex("ff4038", 0.85f), glow, order: 5);
            //  낙석이 지나갈 폭의 붉은 빛기둥. 경고등의 빛무리와 같은 색이고, 테두리 없이 가장자리만 살짝 옅어진다.
            Unlit("RockBand", Hex("ff4038"), Paint(TextureDir + "/grand_prix_band.png", 128, 64, (u, v) =>
                new Color(1f, 1f, 1f, Mathf.SmoothStep(0.15f, 1f, Mathf.Min(u, 1f - u) / 0.16f) * Mathf.Lerp(0.2f, 0.62f, v * v))), order: -2);
        }

        private static readonly Color BeaconDark = new Color(0.48f, 0.16f, 0.19f);


        private static Color AirAt(float u, float v)
        {
            float from = -Course.EndMargin - 30f, x = Mathf.Lerp(from, GP.Length + Course.EndMargin + 30f, u);
            int i = 1;
            while (i < Air.Length - 1 && Air[i].x < x) { i++; }
            float t = Mathf.Clamp01((x - Air[i - 1].x) / (Air[i].x - Air[i - 1].x));
            return Color.Lerp(Color.Lerp(Hex(Air[i - 1].bottom), Hex(Air[i].bottom), t), Color.Lerp(Hex(Air[i - 1].top), Hex(Air[i].top), t), v);
        }

        private const float HazeFrom = 20f, HazeTo = 508f, HazeFade = 24f, HazeDensity = 0.24f;

        //  어두운 그림을 밝혀 쓰는 색. 1을 넘을 수 있다.
        private static Color Lifted(string hex, float times)
        {
            Color c = Hex(hex).linear * times;
            c.a = 1f;
            return c.gamma;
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

        //  order를 주면 반투명으로 그린다. 반투명끼리는 거리 대신 이 차례대로 겹친다(작을수록 먼저).
        private static void Unlit(string name, Color color, Texture2D map = null, int? order = null)
        {
            Material m = Load(name, "Universal Render Pipeline/Unlit");
            m.SetColor("_BaseColor", color);
            m.SetTexture("_BaseMap", map);
            m.SetShaderPassEnabled("SRPDefaultUnlit", true);
            if (color.a >= 1f && order == null) { return; }
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_QueueOffset", order ?? 0);     // URP가 재질을 다시 읽을 때 이 값으로 그리는 차례를 되맞춘다
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_ZWrite", 0);
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent + (order ?? 0);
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
            if (m.shader.name != shader)
            {
                //  전에 툰으로 만든 재질은 외곽선 패스를 꺼 두었는데, Unlit은 그 이름의 패스로 그려진다 — 다시 켜야 보인다.
                m.shader = Shader.Find(shader);
                m.SetShaderPassEnabled("SRPDefaultUnlit", true);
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

        //  painted = 부품·바위 그림. 크기가 커서 압축한다.
        private static Texture2D Texture(string path, FilterMode filter, bool mipmaps, bool painted = false, bool repeat = false)
        {
            var wrap = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            var compression = painted ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Uncompressed;
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer.filterMode != filter || importer.mipmapEnabled != mipmaps || importer.wrapMode != wrap || importer.textureCompression != compression)
            {
                importer.filterMode = filter;
                importer.mipmapEnabled = mipmaps;
                importer.wrapMode = wrap;
                importer.alphaIsTransparency = true;
                importer.textureCompression = compression;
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

        private static void Beacon(Transform parent, string name, Vector3 at)
        {
            GameObject lamp = Put("Beacon", parent, at);
            lamp.name = BeaconPrefix + name;
            Glow(lamp.transform, 1.5f, Vector3.zero);
        }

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

            /// <summary>0보다 크면 무늬 좌표를 세계 자리에서 잰다 — 무늬 한 장이 덮는 길이(m). Origin은 이 메시가 놓이는 자리.</summary>
            public float Tile;
            public Vector3 Origin;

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

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                if (v.Count > 65000) { m.indexFormat = IndexFormat.UInt32; }
                m.SetVertices(v);
                m.SetNormals(n);
                if (Tile > 0f) { m.SetUVs(0, v.Select(p => new Vector2((p.x + Origin.x) / Tile, (p.y + Origin.y) / Tile)).ToList()); }
                else if (uv.Exists(p => p != Vector2.zero)) { m.SetUVs(0, uv); }
                m.SetTriangles(t, 0);
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
