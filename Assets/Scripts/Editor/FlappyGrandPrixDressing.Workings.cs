using System.Collections.Generic;
using UnityEngine;
using GP = LOP.MapTools.GrandPrixCourse;
using Course = LOP.EditorTools.FlappyGrandPrixCourseBuilder;

namespace LOP.EditorTools
{
    /// <summary>
    /// 굴 뒤쪽의 깊은 작업장. 그려 둔 부품 그림(grand_prix_kit.png)을 판에 붙여 겹겹이 세운다.
    /// 새가 닿지 않는 뒤쪽이라 입체 모델 대신 그림을 쓴다. 뒤로 갈수록 어둡고, 가장 앞 겹도 새와 장애물보다는 어둡게 둔다.
    /// </summary>
    internal static partial class FlappyGrandPrixDressing
    {
        //  부품 그림(2048×1024)에서 각 부품의 자리. 다리는 마지막 기둥을 빼서 옆으로 이으면 기둥 간격이 이어진다.
        private static readonly Rect DeckArt = Kit(12, 12, 1233, 262), WheelArt = Kit(1328, 12, 420, 421), FrameArt = Kit(12, 449, 560, 458),
            TowerArt = Kit(588, 449, 220, 479), BucketArt = Kit(824, 449, 150, 377), LampArt = Kit(990, 449, 130, 220), PulleyArt = Kit(1136, 449, 200, 299),
            BlockArt = Kit(1352, 449, 330, 275), TrestleArt = Kit(1698, 449, 138, 557), MintArt = Kit(1764, 12, 200, 205), GoldArt = Kit(1764, 233, 200, 205);
        private const float DeckTop = 0.65f, DeckUnder = 0.46f;     // 다리 그림에서 바닥판 윗면·아랫면의 높이 비율

        private static Rect Kit(float x, float y, float w, float h) => new Rect(x / 2048f, 1f - (y + h) / 1024f, w / 2048f, h / 1024f);

        private readonly struct Layer
        {
            public readonly string Name;
            public readonly float Z, Span, Rise, Fill, Seed;

            public Layer(string name, float z, float span, float rise, float fill, float seed) => (Name, Z, Span, Rise, Fill, Seed) = (name, z, span, rise, fill, seed);

            public float DeckHeight => Span * 262f / 1233f;
        }

        //  Span = 다리 한 칸의 길이, Rise = 층 사이 높이, Fill = 다리가 놓이는 비율.
        private static readonly Layer[] Layers = { new Layer("WorkMid", 10f, 11f, 7f, 0.45f, 37f), new Layer("WorkNear", 6f, 12.5f, 9.5f, 0.42f, 73f) };

        //  큰 감개 바퀴가 서는 x.
        private static readonly float[] Winches = { 66f, 112f, 171f, 226f, 272f, 334f, 446f };

        private static void Workings(Transform parent)
        {
            Transform t = Course.Child(parent, "Workings", Vector3.zero);
            FarWall(t);
            foreach (Layer layer in Layers)
            {
                for (float from = CaveFrom; from < CaveTo; from += ChunkLength)
                {
                    Quads wood = new Quads(), lamp = new Quads(), glow = new Quads();
                    int first = Mathf.CeilToInt(from / layer.Span), last = Mathf.CeilToInt(Mathf.Min(from + ChunkLength, CaveTo - layer.Span) / layer.Span);
                    //  반투명 그림은 넣은 차례대로 겹친다 — 뒤에 있을 것부터.
                    for (int i = first; i < last; i++) { ForEachDeck(layer, i, j => Supports(layer, i, j, wood)); }
                    for (int i = first; i < last; i++) { ForEachDeck(layer, i, j => Deck(layer, i, j, wood, lamp, glow)); }
                    if (wood.Any) { Mesh(t, $"{layer.Name}_{from:F0}", wood, layer.Name, Vector3.zero); }
                    if (lamp.Any) { Mesh(t, $"{layer.Name}Lamp_{from:F0}", lamp, "WorkLamp", Vector3.zero); }
                    if (glow.Any) { Mesh(t, $"{layer.Name}Glow_{from:F0}", glow, "LampGlow", Vector3.zero); }
                }
            }
            foreach (float x in Winches) { Winch(t, x); }
            var haze = new Quads();
            Card(haze, new Rect(0f, 0f, 1f, 1f), new Vector2(HazeFrom, -190f), new Vector2(HazeTo, -190f), 320f, BackdropZ - 1.6f);
            Mesh(t, "Haze", haze, "Haze", Vector3.zero);
        }

        //  가장 먼 벽: 어두운 구조물 그림을 벽돌처럼 어긋나게 깐다.
        private static void FarWall(Transform parent)
        {
            const float size = 21f, z = 15f;
            var q = new Quads();
            for (int j = -12; j <= 6; j++)
            {
                for (float x = CaveFrom + (j & 1) * size * 0.5f; x < CaveTo - size; x += size)
                {
                    if (Seen(x + size * 0.5f, j * size * 0.72f + size * 0.5f, size * 0.5f, z)) { Card(q, new Rect(0f, 0f, 1f, 1f), new Vector2(x, j * size * 0.72f), new Vector2(x + size, j * size * 0.72f), size, z, Hash(x + j * 3f) < 0.5f); }
                }
            }
            Mesh(parent, "FarWall", q, "WorkFar", Vector3.zero);
        }

        private static void ForEachDeck(Layer l, int i, System.Action<int> draw)
        {
            for (int j = Mathf.CeilToInt(40f / l.Rise); j >= Mathf.FloorToInt(-160f / l.Rise); j--) { if (Decked(l, i, j)) { draw(j); } }
        }

        private static float Rand(Layer l, int i, int j, float n) => Hash(i * 3.13f + j * 7.9f + n * 1.7f + l.Seed);

        //  이음매마다 높이를 조금씩 흔든다 — 이웃 다리가 비스듬히 이어진다.
        private static float Level(Layer l, int i, int j) => (j + (Rand(l, i, j, 1f) - 0.5f) * 0.3f) * l.Rise;

        private static bool Decked(Layer l, int i, int j) => Rand(l, i, j, 2f) < l.Fill && Seen((i + 0.5f) * l.Span, Level(l, i, j), l.Span * 0.5f, l.Z);

        private static void Supports(Layer l, int i, int j, Quads wood)
        {
            float width = l.Span * 0.17f, block = width * 275f / 330f, x = (i + 0.5f) * l.Span, y = (Level(l, i, j) + Level(l, i + 1, j)) * 0.5f;
            //  기둥은 아래층 다리나 화면 밖까지 내려간다 — 허공에서 끊기지 않는다.
            int below = j - 1;
            while (below > j - 6 && Decked(l, i, below) == false) { below--; }
            float end = (Level(l, i, below) + Level(l, i + 1, below)) * 0.5f;
            for (float at = y - block * 0.94f; at > end - block * 0.5f; at -= block * 0.94f)
            {
                if (Seen(x, at, block, l.Z)) { Card(wood, BlockArt, new Vector2(x - width * 0.5f, at), new Vector2(x + width * 0.5f, at), block, l.Z); }
            }
            if (Rand(l, i, j, 3f) < 0.4f)
            {
                float h = l.Rise * 0.72f, w = h * 220f / 479f, cx = (i + 0.24f + 0.1f * Rand(l, i, j, 4f)) * l.Span;
                Card(wood, TowerArt, new Vector2(cx - w * 0.5f, y), new Vector2(cx + w * 0.5f, y), h, l.Z);
            }
        }

        private static void Deck(Layer l, int i, int j, Quads wood, Quads lamp, Quads glow)
        {
            float x0 = i * l.Span, y0 = Level(l, i, j), y1 = Level(l, i + 1, j), h = l.DeckHeight;
            Card(wood, DeckArt, new Vector2(x0, y0 - h * DeckTop), new Vector2(x0 + l.Span, y1 - h * DeckTop), h, l.Z);
            float Under(float u) => Mathf.Lerp(y0, y1, u) - h * (DeckTop - DeckUnder);
            if (Rand(l, i, j, 5f) < 0.45f)
            {
                bool pulley = Rand(l, i, j, 6f) < 0.3f;
                float tall = l.Span * (pulley ? 0.2f : 0.27f), w = tall * (pulley ? 200f / 299f : 150f / 377f), x = x0 + l.Span * 0.8f;
                Card(wood, pulley ? PulleyArt : BucketArt, new Vector2(x - w * 0.5f, Under(0.8f) - tall), new Vector2(x + w * 0.5f, Under(0.8f) - tall), tall, l.Z);
            }
            if (Rand(l, i, j, 7f) < 0.6f)
            {
                float tall = l.Span * 0.105f, w = tall * 130f / 220f, x = x0 + l.Span * 0.15f, y = Under(0.15f) - tall * 0.94f, r = tall * 1.35f;
                Card(lamp, LampArt, new Vector2(x - w * 0.5f, y), new Vector2(x + w * 0.5f, y), tall, l.Z - 0.1f);
                Card(glow, new Rect(0f, 0f, 1f, 1f), new Vector2(x - r, y + tall * 0.36f - r), new Vector2(x + r, y + tall * 0.36f - r), r * 2f, l.Z - 0.15f);
            }
        }

        //  큰 감개: 다리 위에 올린 받침과 천천히 도는 바퀴.
        private static void Winch(Transform parent, float x)
        {
            const float z = 5.4f, width = 5.4f, height = width * 458f / 560f, radius = 2.15f, half = 6.25f;
            float y = (float)GP.CameraY(x) - 2.2f, deck = half * 2f * 262f / 1233f, block = 2.3f;
            var frame = new Quads();
            foreach (float s in new[] { -2f, 2f })
            {
                for (int k = 1; k < 9; k++) { Card(frame, BlockArt, new Vector2(x + s - block * 0.6f, y - k * block * 0.95f), new Vector2(x + s + block * 0.6f, y - k * block * 0.95f), block, z); }
            }
            Card(frame, DeckArt, new Vector2(x - half, y - deck * DeckTop), new Vector2(x + half, y - deck * DeckTop), deck, z);
            Card(frame, FrameArt, new Vector2(x - width * 0.5f, y - 0.1f), new Vector2(x + width * 0.5f, y - 0.1f), height, z);
            Mesh(parent, $"WinchFrame_{x:F0}", frame, "WorkWinch", Vector3.zero);

            Transform spin = Course.Child(parent, $"{SpinPrefix}Winch_+22_{x:F0}", new Vector3(x - 0.5f, y + height * 0.72f, z - 0.3f));
            var wheel = new Quads();
            Card(wheel, WheelArt, new Vector2(-radius, -radius), new Vector2(radius, -radius), radius * 2f, 0f);
            Mesh(spin, "Wheel", wheel, "WorkWheel", Vector3.zero);
        }

        /// <summary>부품 그림 한 장. a·b는 아래 두 모서리이고, 높이가 다르면 세로를 세운 채 비스듬해진다.</summary>
        private static void Card(Quads q, Rect art, Vector2 a, Vector2 b, float height, float z, bool flip = false)
        {
            float u0 = flip ? art.xMax : art.xMin, u1 = flip ? art.xMin : art.xMax;
            q.Add(new Vector3(a.x, a.y, z), new Vector3(b.x, b.y, z), new Vector3(b.x, b.y + height, z), new Vector3(a.x, a.y + height, z), Vector3.back,
                  new Vector2(u0, art.yMin), new Vector2(u1, art.yMin), new Vector2(u1, art.yMax), new Vector2(u0, art.yMax));
        }
    }
}
