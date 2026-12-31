using System.Collections.Generic;
using UnityEngine;
using GP = LOP.MapTools.GrandPrixCourse;
using Course = LOP.EditorTools.FlappyGrandPrixCourseBuilder;

namespace LOP.EditorTools
{
    /// <summary>
    /// 굴 뒤쪽의 깊은 작업장 — 층층이 걸린 다리, 나무 탑, 매달린 바구니, 큰 감개 바퀴를 세 겹으로 세운다.
    /// 뒤로 갈수록 어둡고 작다. 가장 앞 겹도 새와 장애물보다는 늘 어둡게 둔다.
    /// </summary>
    internal static partial class FlappyGrandPrixDressing
    {
        private readonly struct Layer
        {
            public readonly string Name;
            public readonly float Z, Span, Rise, Thick, Seed;

            public Layer(string name, float z, float span, float rise, float thick, float seed)
                => (Name, Z, Span, Rise, Thick, Seed) = (name, z, span, rise, thick, seed);
        }

        //  Span = 다리 한 칸의 길이, Rise = 층 사이 높이.
        private static readonly Layer[] Layers =
        {
            new Layer("WorkFar", 13f, 11f, 5.2f, 0.16f, 11f),
            new Layer("WorkMid", 9f, 17f, 6.8f, 0.24f, 37f),
            new Layer("WorkNear", 5.6f, 27f, 9f, 0.3f, 73f),
        };

        //  큰 감개 바퀴가 서는 x. 파이프·승강기처럼 틈을 읽어야 하는 자리는 피한다.
        private static readonly float[] Winches = { 58f, 112f, 170f, 226f, 272f, 334f, 400f, 446f };

        private static void Workings(Transform parent)
        {
            Transform t = Course.Child(parent, "Workings", Vector3.zero);
            foreach (Layer layer in Layers)
            {
                for (float from = CaveFrom; from < CaveTo; from += ChunkLength)
                {
                    Quads wood = new Quads(), lamp = new Quads(), glow = new Quads();
                    for (int i = Mathf.CeilToInt(from / layer.Span); i * layer.Span < Mathf.Min(from + ChunkLength, CaveTo - layer.Span); i++)
                    {
                        Bay(layer, i, wood, lamp, glow);
                    }
                    if (wood.Any) { Mesh(t, $"{layer.Name}_{from:F0}", wood, layer.Name, Vector3.zero); }
                    if (lamp.Any) { Mesh(t, $"{layer.Name}Lamp_{from:F0}", lamp, "Lamp", Vector3.zero); }
                    if (glow.Any) { Mesh(t, $"{layer.Name}Glow_{from:F0}", glow, "LampGlow", Vector3.zero); }
                }
            }
            foreach (float x in Winches) { Winch(t, x); }
        }

        //  다리 한 칸: 층마다 바닥판과 밧줄 난간, 다음 칸 높이로 이어지는 비탈, 받침 탑, 매달린 바구니.
        private static void Bay(Layer l, int i, Quads wood, Quads lamp, Quads glow)
        {
            float x0 = i * l.Span, x1 = x0 + l.Span, ramp = l.Span * 0.3f, w = l.Thick;
            float R(float n) => Hash(i * 3.13f + n * 7.9f + l.Seed);
            for (int k = -3; k <= 3; k++)
            {
                float y = Level(l, i, k), next = Level(l, i + 1, k), xr = x1 - ramp;
                if (Decked(l, i, k) == false) { continue; }
                Beam(wood, new Vector2(x0, y), new Vector2(xr, y), w, l.Z);
                Rope(wood, new Vector2(x0, y), new Vector2(xr, y), l);
                if (Decked(l, i + 1, k) && Mathf.Abs(next - y) < ramp * 0.75f)
                {
                    Beam(wood, new Vector2(xr, y), new Vector2(x1, next), w, l.Z);
                    Rope(wood, new Vector2(xr, y), new Vector2(x1, next), l);
                }
                //  바닥판 밑의 비스듬한 받침.
                foreach (float x in new[] { x0 + l.Span * 0.12f, xr - l.Span * 0.08f })
                {
                    float leg = l.Rise * 0.36f;
                    Beam(wood, new Vector2(x, y - l.Rise), new Vector2(x, y), w * 0.8f, l.Z + 0.25f);
                    Beam(wood, new Vector2(x, y - leg), new Vector2(x + leg * 0.8f, y), w * 0.55f, l.Z + 0.2f);
                    Beam(wood, new Vector2(x, y - leg), new Vector2(x - leg * 0.8f, y), w * 0.55f, l.Z + 0.2f);
                }
                if (R(k + 20f) < 0.45f) { Bucket(wood, new Vector2(x0 + l.Span * (0.3f + 0.2f * R(k + 30f)), y), l.Rise * (0.25f + 0.2f * R(k + 40f)), l); }
                if (R(k + 50f) < 0.62f) { Lantern(lamp, glow, wood, new Vector2(x0 + l.Span * (0.2f + 0.4f * R(k + 60f)), y), l); }
            }
            if (R(80f) < 0.55f) { Tower(wood, x0 + l.Span * 0.55f, (float)GP.CameraY(x0 + l.Span * 0.55f), l, 3f + R(81f) * 6f); }
        }

        private static float Level(Layer l, int i, int k)
            => (float)GP.CameraY((i + 0.5f) * l.Span) + (k + 0.35f) * l.Rise + (Hash(i * 5.7f + l.Seed) - 0.5f) * l.Rise * 0.5f;

        private static bool Decked(Layer l, int i, int k)
            => Mathf.Abs(Level(l, i, k) - (float)GP.CameraY((i + 0.5f) * l.Span)) < 17f && Hash(i * 3.13f + k * 7.9f + l.Seed) >= 0.28f;

        //  난간: 짧은 기둥 사이에 밧줄이 늘어진다.
        private static void Rope(Quads q, Vector2 a, Vector2 b, Layer l)
        {
            float tall = l.Thick * 4.2f;
            int n = Mathf.Max(1, Mathf.RoundToInt((b.x - a.x) / (tall * 2.3f)));
            for (int i = 0; i < n; i++)
            {
                Vector2 p = Vector2.Lerp(a, b, i / (float)n), r = Vector2.Lerp(a, b, (i + 1f) / n);
                Beam(q, p, p + Vector2.up * tall, l.Thick * 0.34f, l.Z - 0.1f);
                Vector2 last = p + Vector2.up * tall * 0.9f;
                for (int s = 1; s <= 3; s++)
                {
                    float u = s / 3f;
                    Vector2 at = Vector2.Lerp(p, r, u) + Vector2.up * tall * (0.9f - 1.1f * u * (1f - u));
                    Beam(q, last, at, l.Thick * 0.14f, l.Z - 0.1f);
                    last = at;
                }
            }
        }

        //  X자로 엮은 나무 탑.
        private static void Tower(Quads q, float x, float y, Layer l, float top)
        {
            float half = l.Thick * 4.4f, step = half * 2.1f, w = l.Thick;
            float y1 = y + top, y0 = y - 18f, z = l.Z + 0.6f;
            foreach (float s in new[] { -half, half }) { Beam(q, new Vector2(x + s, y0), new Vector2(x + s, y1), w, z); }
            for (float h = y1 - step; h > y0; h -= step)
            {
                Beam(q, new Vector2(x - half, h), new Vector2(x + half, h), w * 0.6f, z + 0.05f);
                Beam(q, new Vector2(x - half, h), new Vector2(x + half, h + step), w * 0.45f, z + 0.1f);
                Beam(q, new Vector2(x + half, h), new Vector2(x - half, h + step), w * 0.45f, z + 0.12f);
            }
            Beam(q, new Vector2(x - half * 1.9f, y1), new Vector2(x + half * 1.9f, y1), w * 1.2f, z - 0.1f);
        }

        private static void Bucket(Quads q, Vector2 hook, float drop, Layer l)
        {
            float w = l.Thick * 2.6f, h = w * 1.35f, z = l.Z - 0.35f;
            var rim = new Vector2(hook.x, hook.y - drop - w);
            Beam(q, new Vector2(hook.x, rim.y + w), hook, l.Thick * 0.2f, z);
            foreach (float s in new[] { -1f, 1f }) { Beam(q, rim + new Vector2(s * w * 0.9f, 0f), rim + Vector2.up * w, l.Thick * 0.16f, z); }
            Vector3 P(float x, float y) => new Vector3(rim.x + x, rim.y + y, z);
            q.Add(P(-w * 0.72f, -h), P(w * 0.72f, -h), P(w, 0f), P(-w, 0f), Vector3.back);
            Beam(q, rim + Vector2.left * w * 1.15f, rim + Vector2.right * w * 1.15f, l.Thick * 0.55f, z - 0.1f);
            Beam(q, rim + new Vector2(-w * 0.85f, -h * 0.6f), rim + new Vector2(w * 0.85f, -h * 0.6f), l.Thick * 0.25f, z - 0.06f);
        }

        private static void Lantern(Quads lamp, Quads glow, Quads wood, Vector2 deck, Layer l)
        {
            float r = l.Thick * 0.75f;
            var c = new Vector3(deck.x, deck.y + l.Thick * 5.6f, l.Z - 0.3f);
            Beam(wood, deck, new Vector2(c.x, c.y + r * 2.2f), l.Thick * 0.3f, l.Z - 0.15f);
            Beam(wood, new Vector2(c.x - r * 1.3f, c.y + r * 1.5f), new Vector2(c.x + r * 1.3f, c.y + r * 1.5f), r * 0.35f, l.Z - 0.35f);
            RoundedBox(lamp, c, r * 0.8f, r * 1.15f, r * 0.4f);
            float g = r * 7f;
            Vector3 at = c + Vector3.back * 0.05f;
            glow.Add(at + new Vector3(-g, -g), at + new Vector3(g, -g), at + new Vector3(g, g), at + new Vector3(-g, g), Vector3.back, Vector2.zero, Vector2.right, Vector2.one, Vector2.up);
        }

        //  큰 감개: A자 받침 위에서 천천히 도는 바퀴.
        private static void Winch(Transform parent, float x)
        {
            const float z = 4.9f, radius = 2.3f;
            float y = (float)GP.CameraY(x) + 1.6f;
            var frame = new Quads();
            foreach (float s in new[] { -1f, 1f })
            {
                Beam(frame, new Vector2(x + s * 2.9f, y - 14f), new Vector2(x + s * 2.1f, y - 1.6f), 0.42f, z + 0.3f);
                Beam(frame, new Vector2(x + s * 2.2f, y - 4.6f), new Vector2(x + s * 0.3f, y - 1.7f), 0.24f, z + 0.35f);
                Beam(frame, new Vector2(x + s * 1.7f, y - 1.6f), new Vector2(x, y + 0.2f), 0.3f, z + 0.2f);
            }
            Beam(frame, new Vector2(x - 3.3f, y - 1.6f), new Vector2(x + 3.3f, y - 1.6f), 0.42f, z - 0.1f);
            Mesh(parent, $"WinchFrame_{x:F0}", frame, "WorkWheel", Vector3.zero);

            Transform spin = Course.Child(parent, $"{SpinPrefix}Winch_+22_{x:F0}", new Vector3(x, y, z));
            var wheel = new Quads();
            Hoop(wheel, radius - 0.5f, radius, 0f);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 0.25f;
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Post(wheel, d * 0.4f, d * (radius - 0.4f), 0.17f, 0.12f);
            }
            Hoop(wheel, 0f, 0.62f, -0.1f);
            Hoop(wheel, 0f, 0.26f, -0.2f);
            Mesh(spin, "Wheel", wheel, "WorkWheel", Vector3.zero);
        }

        //  둥근 테(안쪽 0이면 원판): 앞면과 안팎의 비스듬한 모서리.
        private static void Hoop(Quads q, float inner, float outer, float z)
        {
            const int sides = 36;
            float bevel = Mathf.Min(0.1f, (outer - inner) * 0.3f);
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1)), mid = (d0 + d1).normalized;
                Vector3 near = Vector3.forward * z, far = Vector3.forward * (z + bevel);
                float hole = inner > 0f ? inner + bevel : 0f, rim = outer - bevel;
                q.Add(d0 * hole + near, d1 * hole + near, d1 * rim + near, d0 * rim + near, Vector3.back);
                q.Add(d0 * rim + near, d1 * rim + near, d1 * outer + far, d0 * outer + far, (mid + Vector3.back).normalized);
                if (inner > 0f) { q.Add(d0 * hole + near, d1 * hole + near, d1 * inner + far, d0 * inner + far, (Vector3.back - mid).normalized); }
            }
        }

        //  각목 하나: 앞면과, 빛을 받는 비스듬한 모서리 둘.
        private static void Beam(Quads q, Vector2 a, Vector2 b, float half, float z)
        {
            if (Seen((a.x + b.x) * 0.5f, Mathf.Clamp((float)GP.CameraY((a.x + b.x) * 0.5f), Mathf.Min(a.y, b.y), Mathf.Max(a.y, b.y)), 2f, z) == false) { return; }
            Post(q, a, b, half, z);
        }

        //  화면에 드는지 안 따지고 그린다(제자리에서 도는 바퀴처럼 자리가 따로 있는 것).
        private static void Post(Quads q, Vector2 a, Vector2 b, float half, float z)
        {
            Vector2 d = (b - a).normalized, n = new Vector2(-d.y, d.x);
            bool thin = half < 0.12f;     // 가는 것은 모서리가 한 화소도 안 된다
            float bevel = thin ? 0f : half * 0.38f;
            Vector3 P(Vector2 p, float side, float depth) => new Vector3(p.x + n.x * side, p.y + n.y * side, z + depth);
            q.Add(P(a, bevel - half, 0f), P(b, bevel - half, 0f), P(b, half - bevel, 0f), P(a, half - bevel, 0f), Vector3.back);
            if (thin) { return; }
            foreach (float s in new[] { -1f, 1f })
            {
                q.Add(P(a, s * (half - bevel), 0f), P(b, s * (half - bevel), 0f), P(b, s * half, bevel), P(a, s * half, bevel), ((Vector3)(n * s) + Vector3.back).normalized);
            }
        }
    }
}
