using UnityEngine;

namespace LOP
{
    /// <summary>큰 장독에서 튀어나온 엽전 뒤로 끌리는 빛 꼬리. 꼬리가 몇 개든 메시 하나로 그린다.</summary>
    public sealed class BrickCoinTails
    {
        public const int Limit = 36;
        private const int Points = 18;
        private const float SampleGap = 0.016f, FadeSeconds = 0.25f;

        private struct Tail
        {
            public Transform Coin;
            public Color Color;
            /// <summary>꼬리 길이(초), 살아 온 시간, 사라지기 시작한 뒤 지난 시간(아직이면 음수).</summary>
            public float Seconds, Age, Gone;
            public int Head, Count;
        }

        private readonly Tail[] tails = new Tail[Limit];
        private readonly Vector3[] path = new Vector3[Limit * Points];
        private readonly float[] times = new float[Limit * Points];
        //  꼬리마다 색 띠 하나와 그 위의 가는 흰 심지.
        private readonly Vector3[] vertices = new Vector3[Limit * Points * 4];
        private readonly Color[] colors = new Color[Limit * Points * 4];
        private readonly Mesh mesh;
        public Mesh Mesh => mesh;
        private readonly GameObject body;
        private int next;

        public BrickCoinTails(Transform parent, Material material)
        {
            mesh = new Mesh { name = "JarCoinTails", hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            mesh.colors = colors;
            var triangles = new int[Limit * (Points - 1) * 12];
            int t = 0;
            for (int i = 0; i < Limit; i++)
                for (int layer = 0; layer < 2; layer++)
                    for (int k = 0; k < Points - 1; k++)
                    {
                        int a = ((i * 2 + layer) * Points + k) * 2;
                        triangles[t++] = a; triangles[t++] = a + 1; triangles[t++] = a + 2;
                        triangles[t++] = a + 1; triangles[t++] = a + 3; triangles[t++] = a + 2;
                    }
            mesh.triangles = triangles;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 200f);
            body = BrickWallLook.MeshObject("CoinTails", parent, mesh, material, Vector3.zero, Quaternion.identity, Vector3.one);
            body.SetActive(false);
        }

        /// <summary>지금 끌리는 꼬리 수(시험용).</summary>
        public int Alive
        {
            get
            {
                int n = 0;
                foreach (var t in tails) if (t.Coin != null) n++;
                return n;
            }
        }

        public void Add(Transform coin, Color color, float seconds)
        {
            tails[next] = new Tail { Coin = coin, Color = color, Seconds = seconds, Gone = -1f };
            next = (next + 1) % Limit;
        }

        /// <summary>엽전이 다른 조각으로 다시 쓰인다 — 따라가지 않고 그 자리에서 사라진다.</summary>
        public void Drop(Transform coin)
        {
            for (int i = 0; i < Limit; i++)
                if (tails[i].Coin == coin && tails[i].Gone < 0f) tails[i].Gone = 0f;
        }

        public void Clear()
        {
            System.Array.Clear(tails, 0, tails.Length);
            System.Array.Clear(vertices, 0, vertices.Length);
            body.SetActive(false);
        }

        public void Dispose() => BrickWallLook.Kill(mesh);

        /// <param name="eye">카메라 자리. 꼬리의 넓은 면이 늘 이쪽을 본다.</param>
        public void Step(float dt, Vector3 eye)
        {
            bool any = false;
            for (int i = 0; i < Limit; i++)
            {
                ref var t = ref tails[i];
                if (t.Coin == null) continue;
                t.Age += dt;
                //  엽전이 바닥에 닿거나 치워지면 꼬리도 거둔다.
                if (t.Gone < 0f && (!t.Coin.gameObject.activeSelf || t.Age > 0.1f && t.Coin.position.y < 0.35f)) t.Gone = 0f;
                if (t.Gone >= 0f) t.Gone += dt;
                if (t.Gone > FadeSeconds)
                {
                    t.Coin = null;
                    Flatten(i);
                    any = true;
                    continue;
                }
                if (t.Gone < 0f) Follow(i, ref t);
                Draw(i, t, eye);
                any = true;
            }
            if (any)
            {
                mesh.vertices = vertices;
                mesh.colors = colors;
            }
            if (body.activeSelf != any) body.SetActive(any);
        }

        private void Follow(int i, ref Tail t)
        {
            int last = i * Points + t.Head;
            if (t.Count == 0 || t.Count > 1 && t.Age - times[i * Points + (t.Head + Points - 1) % Points] >= Mathf.Max(SampleGap, t.Seconds / (Points - 2)) || t.Count == 1)
            {
                if (t.Count > 0) t.Head = (t.Head + 1) % Points;
                t.Count = Mathf.Min(t.Count + 1, Points);
                last = i * Points + t.Head;
            }
            path[last] = t.Coin.position;
            times[last] = t.Age;
        }

        private void Draw(int i, in Tail t, Vector3 eye)
        {
            float fade = t.Gone < 0f ? 1f : 1f - t.Gone / FadeSeconds;
            for (int k = 0; k < Points; k++)
            {
                int at = Index(i, t, k), ahead = Index(i, t, k - 1), behind = Index(i, t, k + 1);
                var along = path[ahead] - path[behind];
                var across = Vector3.Cross(along, path[at] - eye);
                across = across.sqrMagnitude > 1e-8f ? across.normalized : Vector3.zero;
                float left = Mathf.Clamp01(1f - (t.Age - times[at]) / t.Seconds);
                for (int layer = 0; layer < 2; layer++)
                {
                    int v = ((i * 2 + layer) * Points + k) * 2;
                    var wide = across * ((layer == 0 ? 0.15f : 0.03f) * Mathf.Sqrt(left));
                    vertices[v] = path[at] + wide;
                    vertices[v + 1] = path[at] - wide;
                    var color = layer == 0 ? t.Color : Color.white;
                    color.a = (layer == 0 ? Mathf.Clamp01(left * 2f) : left * left * 0.8f) * fade;
                    colors[v] = colors[v + 1] = color;
                }
            }
        }

        //  머리에서 k번째로 오래된 점. 아직 덜 쌓였으면 가장 오래된 점을 되풀이한다.
        private static int Index(int i, in Tail t, int k) =>
            i * Points + (t.Head - Mathf.Clamp(k, 0, t.Count - 1) + Points) % Points;

        private void Flatten(int i)
        {
            for (int v = i * Points * 4; v < (i + 1) * Points * 4; v++) vertices[v] = Vector3.zero;
        }
    }
}
