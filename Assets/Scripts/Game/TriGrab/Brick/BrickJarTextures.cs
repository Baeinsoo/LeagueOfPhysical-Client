using System;
using UnityEngine;

namespace LOP
{
    /// <summary>장독 효과에 쓰는 그림(연기·빛살·고리…)을 코드로 그린다. 자리 (x, y)는 -1~1.</summary>
    public static class BrickJarTextures
    {
        private static Texture2D Paint(string name, int size, Func<float, float, Color> colorAt)
        {
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    pixels[y * size + x] = colorAt((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private static Color White(float alpha) => new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));

        private static float Range(System.Random random, float low, float high) => low + (float)random.NextDouble() * (high - low);

        public static Texture2D Dot() => Paint("JarDot", 32, (x, y) =>
            White(Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y)), 1.6f)));

        public static Texture2D Diamond() => Paint("JarChip", 16, (x, y) => White(Mathf.Abs(x) + Mathf.Abs(y) < 0.85f ? 1f : 0f));

        public static Texture2D Glow() => Paint("JarGlow", 128, (x, y) =>
        {
            float near = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y));
            return White(near * near * (0.4f + 0.6f * near));
        });

        /// <summary>뭉게구름 네 모양을 2×2로. 색은 세 단계 음영, 알파는 사라지는 순서(가장자리·골부터 뜯긴다).</summary>
        public static Texture2D Cloud()
        {
            const int Kinds = 4;
            var random = new System.Random(5);
            //  뭉치 하나 = (x, y, 반지름)
            var lumps = new Vector3[Kinds][];
            for (int k = 0; k < Kinds; k++)
            {
                int around = 7 + k % 2;
                lumps[k] = new Vector3[around + 1];
                lumps[k][0] = new Vector3(0f, -0.04f, 0.56f);
                for (int i = 1; i <= around; i++)
                {
                    float angle = (i + k * 0.37f) * Mathf.PI * 2f / around + Range(random, -0.18f, 0.18f);
                    float reach = Range(random, 0.44f, 0.54f);
                    lumps[k][i] = new Vector3(Mathf.Cos(angle) * reach * 1.08f, Mathf.Sin(angle) * reach * 0.84f, Range(random, 0.27f, 0.39f));
                }
            }
            var shade = new Color(0.76f, 0.62f, 0.80f);
            var middle = new Color(0.98f, 0.84f, 0.80f);
            return Paint("JarCloud", 512, (px, py) =>
            {
                int kind = (px < 0f ? 0 : 1) + (py < 0f ? 0 : 2);
                float x = (px - (px < 0f ? -0.5f : 0.5f)) * 2f, y = (py - (py < 0f ? -0.5f : 0.5f)) * 2f;
                float sum = 0f, slopeX = 0f, slopeY = 0f, depth = -9f;
                foreach (var lump in lumps[kind])
                {
                    float dx = x - lump.x, dy = y - lump.y;
                    float height = lump.z * (1f - (dx * dx + dy * dy) / (lump.z * lump.z));
                    float weight = Mathf.Exp(Mathf.Max(height, -2f) * 26f);
                    sum += weight;
                    slopeX += weight * dx / lump.z;
                    slopeY += weight * dy / lump.z;
                    depth = Mathf.Max(depth, height);
                }
                slopeX /= sum;
                slopeY /= sum;
                //  전체가 한 덩어리로 위에서 빛을 받고, 뭉치마다 살짝만 갈린다.
                float light = Mathf.Clamp01(0.56f + (y * 0.82f - x * 0.25f) * 0.52f + (slopeY * 0.85f - slopeX * 0.3f) * 0.24f);
                var color = Color.Lerp(shade, middle, Mathf.SmoothStep(0f, 1f, light / 0.42f));
                color = Color.Lerp(color, Color.white, Mathf.SmoothStep(0f, 1f, (light - 0.36f) / 0.34f));
                float wear = Mathf.PerlinNoise(x * 1.7f + kind * 7f + 9f, y * 1.7f + 4f);
                color.a = Mathf.Clamp01(depth * 14f) * Mathf.Clamp01(0.26f + 0.5f * wear + 0.45f * Mathf.Clamp01(depth * 1.6f));
                return color;
            });
        }

        /// <summary>가운데서 사방으로 뻗는 삐죽한 빛살.</summary>
        public static Texture2D Burst()
        {
            const int Count = 34;
            var random = new System.Random(6);
            var angles = new float[Count];
            var lengths = new float[Count];
            var widths = new float[Count];
            for (int i = 0; i < Count; i++)
            {
                angles[i] = i * Mathf.PI * 2f / Count + Range(random, -0.09f, 0.09f);
                lengths[i] = i % 3 == 0 ? Range(random, 0.8f, 1f) : Range(random, 0.38f, 0.75f);
                widths[i] = Range(random, 0.012f, 0.040f);
            }
            return Paint("JarBurst", 256, (x, y) =>
            {
                float d = Mathf.Sqrt(x * x + y * y), angle = Mathf.Atan2(y, x), a = 0f;
                for (int i = 0; i < Count; i++)
                {
                    if (d >= lengths[i]) continue;
                    float off = Mathf.Abs(Mathf.DeltaAngle(angle * Mathf.Rad2Deg, angles[i] * Mathf.Rad2Deg)) * Mathf.Deg2Rad * d;
                    float width = widths[i] * Mathf.Min(1f, d * 5f) * (1f - d / lengths[i]) * 2f + 0.002f;
                    a = Mathf.Max(a, Mathf.Clamp01(1.25f - off / width) * Mathf.Pow(1f - d / lengths[i], 0.55f));
                }
                a = Mathf.Clamp01(a * 0.85f + 0.9f * Mathf.Pow(Mathf.Clamp01(1f - d * 1.9f), 2f));
                return new Color(1f, Mathf.Lerp(0.62f, 1f, Mathf.Clamp01(1.3f - d * 1.5f)), Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(1.1f - d * 2f)), a);
            });
        }

        /// <summary>십자로 길게 번지는 반짝임.</summary>
        public static Texture2D Flare() => Paint("JarFlare", 256, (x, y) =>
        {
            float ax = Mathf.Abs(x), ay = Mathf.Abs(y), d = Mathf.Sqrt(x * x + y * y);
            float a = Streak(ax, ay, 1f, 0.022f) + Streak(ay, ax, 0.55f, 0.020f)
                + 0.5f * Streak((ax + ay) * 0.707f, Mathf.Abs(ax - ay) * 0.707f, 0.32f, 0.016f)
                + Mathf.Exp(-d * d * 90f) + 0.22f * Mathf.Exp(-d * d * 12f) * Mathf.Clamp01(1f - d);
            return White(a);
        });

        private static float Streak(float along, float across, float length, float width)
        {
            float left = Mathf.Clamp01(1f - along / length);
            return Mathf.Pow(left, 1.6f) * Mathf.Exp(-across * across / (width * width * (0.15f + left)));
        }

        /// <summary>화면 가장자리에서 가운데로 모이는 만화 집중선.</summary>
        public static Texture2D Lines() => Paint("JarLines", 256, (x, y) =>
        {
            float d = Mathf.Sqrt(x * x + y * y), angle = Mathf.Atan2(y, x);
            float noise = Mathf.PerlinNoise(Mathf.Cos(angle) * 17f + 40f, Mathf.Sin(angle) * 17f + 40f);
            float from = 0.78f + (1f - Mathf.Clamp01((noise - 0.45f) * 4f)) * 0.7f;
            return White(Mathf.Clamp01((d - from) * 2.2f) * Mathf.Clamp01((noise - 0.42f) * 7f));
        });

        /// <summary>바깥이 또렷하고 안쪽으로 스미는 충격파 고리.</summary>
        public static Texture2D Ring() => Paint("JarRing", 256, (x, y) =>
        {
            float d = Mathf.Sqrt(x * x + y * y), angle = Mathf.Atan2(y, x);
            float a = d < 0.88f ? Mathf.Pow(d / 0.88f, 13f) : Mathf.Clamp01(1f - (d - 0.88f) / 0.06f);
            return White(a * (0.55f + 0.6f * Mathf.PerlinNoise(Mathf.Cos(angle) * 3f + 7f, Mathf.Sin(angle) * 3f + 7f)));
        });

        /// <summary>바깥 빨강에서 안쪽 보라까지 일곱 빛깔 띠. 반은 땅에 묻혀 무지개로 보인다.</summary>
        public static Texture2D Rainbow()
        {
            var bands = new[] { "#ff4f5e", "#ff9638", "#ffdc3d", "#58d866", "#3fc6f2", "#5577f5", "#a35cf0" };
            var colors = new Color[bands.Length];
            for (int i = 0; i < bands.Length; i++) colors[i] = BrickWallLook.Hex(bands[i]);
            return Paint("JarRainbow", 512, (x, y) => RainbowAt(x, y, colors));
        }

        private static Color RainbowAt(float x, float y, Color[] bands)
        {
            const float Inner = 0.66f, Outer = 0.97f, Soft = 0.035f;
            float d = Mathf.Sqrt(x * x + y * y), across = Mathf.Clamp01((Outer - d) / (Outer - Inner));
            //  띠마다 제 색을 지키고 경계에서만 섞인다.
            float at = Mathf.Min(across * bands.Length, bands.Length - 0.001f) - 0.5f;
            int band = Mathf.Clamp(Mathf.FloorToInt(at), 0, bands.Length - 2);
            var c = Color.Lerp(bands[band], bands[band + 1], Mathf.SmoothStep(0f, 1f, (at - band - 0.2f) / 0.6f));
            c.a = Mathf.Clamp01((d - Inner) / Soft) * Mathf.Clamp01((Outer - d) / Soft);
            return c;
        }

        // ── 콤보 표시(장독 뚜껑) ───────────────────────────

        private static float Sharp(float inside) => Mathf.Clamp01(inside * 90f);

        /// <summary>위에서 본 장독 뚜껑.</summary>
        public static Texture2D Lid()
        {
            Color rimLine = BrickWallLook.Hex("#24140f"), rim = BrickWallLook.Hex("#8a4a26"), groove = BrickWallLook.Hex("#3b2016");
            Color face = BrickWallLook.Hex("#6d3820"), line = BrickWallLook.Hex("#4a2618"), middle = BrickWallLook.Hex("#5d301c"), light = BrickWallLook.Hex("#ffd9a8");
            return Paint("JarLid", 256, (x, y) =>
            {
                float d = Mathf.Sqrt(x * x + y * y);
                var c = d > 0.95f ? rimLine : d > 0.80f ? rim : d > 0.775f ? groove : d > 0.50f ? face : d > 0.48f ? line : middle;
                float shine = d > 0.80f && d < 0.95f ? 0.55f : d < 0.775f ? 0.22f : 0f;
                c = Color.Lerp(c, light, Mathf.Clamp01((y - x * 0.5f) * 0.9f) * shine);
                c.a = Sharp(1f - d);
                return c;
            });
        }

        /// <summary>뚜껑 둘레의 꼰 심지.</summary>
        public static Texture2D Cord() => Paint("JarCord", 256, (x, y) =>
        {
            float d = Mathf.Sqrt(x * x + y * y), angle = Mathf.Atan2(y, x);
            //  비스듬히 꼰 가닥마다 가운데가 밝고 사이 골이 어둡다.
            float strand = Mathf.Abs(Mathf.Repeat(angle * 30f / (Mathf.PI * 2f) + (d - 0.92f) * 7f, 1f) - 0.5f) * 2f;
            float half = 0.066f * (1f - 0.16f * strand * strand), bright = Mathf.Lerp(1f, 0.55f, strand * strand * strand);
            return new Color(bright, bright, bright, Sharp(half - Mathf.Abs(d - 0.92f)));
        });

        /// <summary>뚜껑 테두리에 붙이는 금빛 구름 장식.</summary>
        public static Texture2D LidCloud()
        {
            Color ink = BrickWallLook.Hex("#4a2a08"), low = BrickWallLook.Hex("#d9952a"), high = BrickWallLook.Hex("#ffe08a");
            //  뭉치 하나 = (x, y, 반지름)
            var lumps = new[] { new Vector3(-0.48f, -0.12f, 0.34f), new Vector3(0f, 0.16f, 0.46f), new Vector3(0.48f, -0.12f, 0.34f) };
            return Paint("JarLidCloud", 128, (x, y) =>
            {
                float edge = -9f, curl = 9f;
                foreach (var lump in lumps)
                {
                    float dx = x - lump.x, dy = y - lump.y, d = Mathf.Sqrt(dx * dx + dy * dy) / lump.z;
                    edge = Mathf.Max(edge, (1f - d) * lump.z);
                    //  소라처럼 말린 줄
                    float turn = Mathf.Repeat(Mathf.Atan2(dy, dx) / (Mathf.PI * 2f) - d * 1.5f + 0.25f, 1f);
                    if (d < 0.72f) curl = Mathf.Min(curl, Mathf.Abs(turn - 0.5f));
                }
                var c = edge < 0.07f || curl < 0.11f ? ink : Color.Lerp(low, high, Mathf.Clamp01(y * 0.9f + 0.55f));
                c.a = Sharp(edge);
                return c;
            });
        }

        /// <summary>심지가 타고 남은 자리.</summary>
        public static Texture2D CordBed() => Paint("JarCordBed", 128, (x, y) =>
            White(Sharp(0.075f - Mathf.Abs(Mathf.Sqrt(x * x + y * y) - 0.92f))));

        /// <summary>뚜껑의 금. <paramref name="step"/>(0~2)이 클수록 여러 갈래.</summary>
        public static Texture2D LidCrack(int step)
        {
            const int Size = 192;
            var random = new System.Random(4 + step);
            //  선 하나 = (시작, 끝, 굵기)
            var cuts = new System.Collections.Generic.List<(Vector2 From, Vector2 To, float Width)>();
            for (int branch = 0; branch < 2 + step; branch++)
            {
                float angle = Range(random, 0f, 0.7f) + branch * Mathf.PI * 2f / (2 + step) + step * 0.9f, width = 0.030f;
                var at = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 0.93f;
                for (int i = 0; i < 4; i++)
                {
                    angle += Range(random, -0.35f, 0.35f);
                    var next = at - new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Range(random, 0.12f, 0.20f);
                    cuts.Add((at, next, width));
                    if (i == 1) cuts.Add((next, next - new Vector2(Mathf.Cos(angle + 1.1f), Mathf.Sin(angle + 1.1f)) * 0.16f, width * 0.6f));
                    at = next;
                    width *= 0.78f;
                }
            }
            return Paint("JarLidCrack" + step, Size, (x, y) =>
            {
                if (x * x + y * y > 0.93f) return Color.clear;
                var p = new Vector2(x, y);
                float away = 9f;
                foreach (var cut in cuts)
                {
                    var along = cut.To - cut.From;
                    float t = Mathf.Clamp01(Vector2.Dot(p - cut.From, along) / along.sqrMagnitude);
                    away = Mathf.Min(away, (p - cut.From - along * t).magnitude - cut.Width);
                }
                float halo = Mathf.Clamp01(1f - away * 9f) * 0.45f;
                return White(Mathf.Max(Mathf.Clamp01(0.5f - away * 60f), halo * halo));
            });
        }
    }
}
