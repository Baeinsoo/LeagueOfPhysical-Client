using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 쓰러짐 연출의 만화 그림을 코드로 그린다 — 먹선 두른 뭉게구름, 뾰족한 충격 별.
    /// 그림 파일 대신 코드로 그려 의상·맵과 무관하게 같은 그림이 나온다. 속은 흰색이라 색은 재질이 곱한다.
    /// </summary>
    internal static class SkydiveComicSprites
    {
        private const int Size = 128;
        private const float Ink = 0.16f;
        private const float InkWidth = 0.055f;   // 그림 반지름(0.5) 대비 먹선 두께

        private static Texture2D puff;
        private static Texture2D burst;

        public static Texture2D PuffTexture => puff != null ? puff : puff = Draw("ComicPuff", PuffDistance);
        public static Texture2D BurstTexture => burst != null ? burst : burst = Draw("ComicBurst", BurstDistance);

        //  둥근 혹 여섯 개 + 가운데 몸통. 값 = 가장자리까지 남은 거리(안쪽이 양수).
        private static readonly Vector3[] Lumps =
        {
            new Vector3(0f, 0f, 0.3f),
            new Vector3(0.2f, 0.1f, 0.2f), new Vector3(-0.21f, 0.08f, 0.2f),
            new Vector3(0.08f, 0.25f, 0.2f), new Vector3(-0.12f, -0.22f, 0.21f),
            new Vector3(0.17f, -0.2f, 0.2f), new Vector3(-0.22f, -0.12f, 0.17f),
        };

        private static float PuffDistance(Vector2 p)
        {
            float best = -1f;
            foreach (var l in Lumps) best = Mathf.Max(best, l.z - Vector2.Distance(p, new Vector2(l.x, l.y)));
            return best;
        }

        //  가시 열둘 — 길이를 번갈아 달리해 손으로 그린 맛을 낸다.
        private static float BurstDistance(Vector2 p)
        {
            const int Spikes = 12;
            float angle = Mathf.Atan2(p.y, p.x) / (Mathf.PI * 2f) * Spikes * 2f;
            int seg = Mathf.FloorToInt(angle);
            float k = angle - seg;
            bool outward = ((seg % 2) + 2) % 2 == 0;
            int spike = (((outward ? seg : seg + 1) / 2) % Spikes + Spikes) % Spikes;
            float tip = spike % 3 == 0 ? 0.47f : spike % 3 == 1 ? 0.4f : 0.43f;
            const float valley = 0.25f;
            float r = outward ? Mathf.Lerp(tip, valley, k) : Mathf.Lerp(valley, tip, k);
            return (r - p.magnitude) * 0.8f;
        }

        private static Texture2D Draw(string name, System.Func<Vector2, float> distance)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            var pixels = new Color32[Size * Size];
            float px = 1f / Size;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    var p = new Vector2((x + 0.5f) * px - 0.5f, (y + 0.5f) * px - 0.5f);
                    float d = distance(p);
                    float alpha = Mathf.Clamp01(d / px + 0.5f);
                    //  가장자리에서 먹선, 안쪽은 흰색에 아래쪽만 살짝 그늘.
                    float inkMix = Mathf.Clamp01((InkWidth - d) / px + 0.5f);
                    float shade = Mathf.Lerp(1f, 0.86f, Mathf.Clamp01(-p.y * 2.2f));
                    float v = Mathf.Lerp(shade, Ink, inkMix);
                    pixels[y * Size + x] = new Color(v, v, v, alpha);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }
    }
}
