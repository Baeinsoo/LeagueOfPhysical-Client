using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 판 바깥 그림 — 하늘색·안개·빛, 용암 결투장의 용암 호수·바위·절벽, 무지개 오락실의 네온 격자·떠 있는 오락기.
    /// 판 시작 때 한 번 짓고, 움직이는 것(용암 흐름·격자 흐름·떠 있는 장식)만 매 프레임 조금씩 돌린다.
    /// 기본 테마(금 가는 바닥)는 지금 그대로 둔다.
    /// </summary>
    public class KnockbackBackdropView : IStartable, ILateTickable, System.IDisposable
    {
        /// <summary>용암 맵에서 용암면 높이. 떨어지는 몸이 이 높이를 지날 때 불꽃이 튄다(판정은 서버의 떨어짐 깊이).</summary>
        public const float LavaY = -3.5f;
        /// <summary>오락실 맵의 네온 격자 높이.</summary>
        public const float GridY = -30f;

        private readonly KnockbackTheme theme;
        private readonly KnockbackConfig config;
        private readonly IMatchSeed seed;
        private readonly KnockbackShapes shapes = new KnockbackShapes();
        private readonly List<Texture2D> textures = new List<Texture2D>();
        private readonly List<(Transform t, Vector3 spin, float bob, float phase, float baseY)> floaters =
            new List<(Transform, Vector3, float, float, float)>();

        private GameObject root;
        // 바닥에 까는 반투명 무늬는 조준선·원 선(같은 반투명 줄)보다 먼저 그려야 그 위를 덮지 않는다.
        private const int DecalQueue = 2999;
        private readonly List<Material> decalMaterials = new List<Material>();
        private Material runeMaterial;
        private Material lavaMaterial;
        private Material lavaOverlay;
        private Material gridMaterial;
        private Material rimRingMaterial;

        // 판이 끝나면 원래 하늘로 돌려놓는다(같은 씬을 다른 모드가 쓸 수 있다).
        private bool savedRender;
        private float farClip;
        // 하늘을 지금 바꿔 둔 판. 다음 판 씬이 이전 판이 내려가기 전에 올라올 수 있어서(LOPGameFactory),
        // 원래 하늘을 기억하는 것도 되돌리는 것도 이 주인 하나만 한다 — 안 그러면 테마 하늘을 "원래"로 기억해 로비에 남긴다.
        private static KnockbackBackdropView skyOwner;
        private static (bool fog, FogMode mode, Color color, float start, float end, UnityEngine.Rendering.AmbientMode ambient,
                        Color sky, Color equator, Color ground, UnityEngine.Rendering.SphericalHarmonicsL2 probe, float intensity) baseline;
        private Camera savedCamera;
        private CameraClearFlags clearFlags;
        private Color cameraBackground;

        public KnockbackBackdropView(KnockbackTheme theme, KnockbackConfig config, IMatchSeed seed)
        {
            this.theme = theme;
            this.config = config;
            this.seed = seed;
        }

        public void Start()
        {
            if (theme.Kind == KnockbackThemeKind.Plain) return;
            ApplySky();
            root = new GameObject("KnockbackBackdrop");
            var rng = new System.Random((int)(seed.Value & 0x7FFFFFFF));
            if (theme.Kind == KnockbackThemeKind.Lava) BuildLava(rng);
            else BuildArcade(rng);
        }

        private void ApplySky()
        {
            savedRender = true;
            if (skyOwner == null)
            {
                baseline = (RenderSettings.fog, RenderSettings.fogMode, RenderSettings.fogColor, RenderSettings.fogStartDistance,
                    RenderSettings.fogEndDistance, RenderSettings.ambientMode, RenderSettings.ambientSkyColor,
                    RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor, RenderSettings.ambientProbe,
                    RenderSettings.ambientIntensity);
            }
            skyOwner = this;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = theme.Background;
            RenderSettings.fogStartDistance = theme.FogStart;
            RenderSettings.fogEndDistance = theme.FogEnd;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = theme.SkyLight * 0.85f;
            RenderSettings.ambientEquatorColor = Color.Lerp(theme.SkyLight, theme.GroundLight, 0.5f) * 0.7f;
            RenderSettings.ambientGroundColor = theme.GroundLight * 0.6f;
        }

        // 카메라는 판이 시작한 뒤 붙을 수 있어서 매 프레임 확인한다.
        private void ApplyCamera()
        {
            var cam = Camera.main;
            if (cam == null || cam == savedCamera) return;
            if (savedCamera != null) Restore(savedCamera);
            savedCamera = cam;
            clearFlags = cam.clearFlags;
            cameraBackground = cam.backgroundColor;
            farClip = cam.farClipPlane;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = theme.Background;
            if (cam.farClipPlane < 220f) cam.farClipPlane = 220f;
        }

        private void Restore(Camera cam)
        {
            if (cam == null) return;
            cam.clearFlags = clearFlags;
            cam.backgroundColor = cameraBackground;
            cam.farClipPlane = farClip;
        }

        // ---------------- 용암 결투장 ----------------

        private void BuildLava(System.Random rng)
        {
            float R = config.ArenaRadius;
            var t = root.transform;

            var lavaTex = Track(LavaTexture(rng));
            lavaMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { mainTexture = lavaTex };
            lavaMaterial.mainTextureScale = new Vector2(9f, 9f);
            KnockbackShapes.Prim(PrimitiveType.Quad, t, new Vector3(0f, LavaY, 0f), new Vector3(260f, 260f, 1f), lavaMaterial,
                                 Quaternion.Euler(90f, 0f, 0f)).name = "Lava";

            lavaOverlay = KnockbackAimIndicatorView.CreateTransparentMaterial();
            lavaOverlay.mainTexture = lavaTex;
            lavaOverlay.color = new Color(1f, 1f, 1f, 0.35f);
            lavaOverlay.mainTextureScale = new Vector2(5f, 5f);
            KnockbackShapes.Prim(PrimitiveType.Quad, t, new Vector3(0f, LavaY + 0.02f, 0f), new Vector3(260f, 260f, 1f), lavaOverlay,
                                 Quaternion.Euler(90f, 0f, 0f)).name = "LavaGlow";

            // 판 둘레의 돌 띠 — 칸 아래로 이어진 돌 결투장 몸통.
            var rim = shapes.Frustum((R - 0.6f) / (R + 0.15f), 1f, 72);
            KnockbackShapes.Piece(rim, t, new Vector3(0f, -4.2f, 0f), new Vector3(R + 0.15f, 2.5f, R + 0.15f),
                                  shapes.Lit(KnockbackTheme.Hex(0x3B302B)), name: "Rim");
            var under = shapes.Frustum(0.55f, 1f, 48);
            KnockbackShapes.Piece(under, t, new Vector3(0f, -9f, 0f), new Vector3(R - 0.6f, 4.8f, R - 0.6f),
                                  shapes.Lit(KnockbackTheme.Hex(0x2E2420)), name: "Underside");

            // 바닥 룬 고리.
            var runeMat = runeMaterial = KnockbackAimIndicatorView.CreateTransparentMaterial();
            runeMat.mainTexture = Track(RuneTexture());
            runeMat.color = Color.white;
            runeMat.renderQueue = DecalQueue;
            KnockbackShapes.Prim(PrimitiveType.Quad, t, new Vector3(0f, 0.012f, 0f), new Vector3(R * 1.5f, R * 1.5f, 1f), runeMat,
                                 Quaternion.Euler(90f, 0f, 0f)).name = "Rune";

            // 용암 위 바위.
            var cone = shapes.Frustum(1f, 0f, 6);
            var rock = shapes.Lit(KnockbackTheme.Hex(0x3A2C27));
            for (int k = 0; k < 40; k++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                float r = R + 7f + (float)rng.NextDouble() * 34f;
                float sc = 1.5f + (float)rng.NextDouble() * 3.5f;
                float h = sc * (0.7f + (float)rng.NextDouble() * 1.4f);
                KnockbackShapes.Piece(cone, t, new Vector3(Mathf.Cos(a) * r, LavaY - h * 0.2f, Mathf.Sin(a) * r),
                                      new Vector3(sc, h, sc), rock, Quaternion.Euler(0f, (float)rng.NextDouble() * 180f, 0f), "Rock");
            }

            // 먼 절벽 — 안쪽에서 보이도록 뒤집은 원통.
            var cliff = shapes.Frustum(1f, 70f / 76f, 48, insideOut: true);
            KnockbackShapes.Piece(cliff, t, new Vector3(0f, -8f, 0f), new Vector3(76f + R - 20f, 40f, 76f + R - 20f),
                                  shapes.Lit(KnockbackTheme.Hex(0x2A1D18)), name: "Cliff");
        }

        private static Texture2D LavaTexture(System.Random rng)
        {
            const int size = 128;
            var px = new Color[size * size];
            var baseC = KnockbackTheme.Hex(0xFF4D12);
            for (int i = 0; i < px.Length; i++) px[i] = baseC;
            var hot = KnockbackTheme.Hex(0xFFE066);
            for (int k = 0; k < 30; k++)
            {
                int cx = rng.Next(size), cy = rng.Next(size);
                float r = 4f + (float)rng.NextDouble() * 16f;
                Splat(px, size, cx, cy, r, hot, 1f);
            }
            var crust = new Color(70f / 255f, 16f / 255f, 6f / 255f);
            for (int k = 0; k < 14; k++)
            {
                int cx = rng.Next(size), cy = rng.Next(size);
                Splat(px, size, cx, cy, 3f + (float)rng.NextDouble() * 8f, crust, 0.9f);
            }
            return Make(px, size);
        }

        private static Texture2D RuneTexture()
        {
            const int size = 256;
            var px = new Color[size * size];
            var ink = new Color(20f / 255f, 10f / 255f, 6f / 255f, 0.32f);
            float half = size * 0.5f;
            float[] rings = { 0.92f, 0.84f, 0.36f, 0.28f };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half, dy = (y - half) / half;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Atan2(dy, dx);
                bool on = false;
                foreach (var r in rings) if (Mathf.Abs(d - r) < 0.012f) on = true;
                // 바깥 두 고리 사이의 눈금(글자 자리) 24개, 안쪽 둘을 잇는 살 6개.
                if (d > 0.85f && d < 0.91f && Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, Mathf.Round(a * Mathf.Rad2Deg / 15f) * 15f)) < 2.2f) on = true;
                if (d > 0.36f && d < 0.84f && Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, Mathf.Round(a * Mathf.Rad2Deg / 60f) * 60f)) * Mathf.Deg2Rad * d < 0.01f) on = true;
                px[y * size + x] = on ? ink : Color.clear;
            }
            return Make(px, size, clamp: true);
        }

        // ---------------- 무지개 오락실 ----------------

        private void BuildArcade(System.Random rng)
        {
            float R = config.ArenaRadius;
            var t = root.transform;

            gridMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { mainTexture = Track(GridTexture()) };
            gridMaterial.mainTextureScale = new Vector2(30f, 30f);
            KnockbackShapes.Prim(PrimitiveType.Quad, t, new Vector3(0f, GridY, 0f), new Vector3(600f, 600f, 1f), gridMaterial,
                                 Quaternion.Euler(90f, 0f, 0f)).name = "NeonGrid";

            // 판 둘레 — 보라 몸통 위에 색이 도는 흰 고리.
            var rim = shapes.Frustum(1f, 1f, 72);
            // 윗면을 칸 윗면(0)보다 낮게 둔다 — 같은 높이면 두 면이 번갈아 그려져 줄무늬가 생긴다.
            KnockbackShapes.Piece(rim, t, new Vector3(0f, -1.9f, 0f), new Vector3(R + 0.1f, 1.75f, R + 0.1f),
                                  shapes.Lit(KnockbackTheme.Hex(0x4A3596)), name: "Rim");
            rimRingMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = Color.white };
            // 굵기를 m로 정한다(0.12 m) — 반지름으로 통째로 키우면 굵기도 커져 바깥 칸을 덮는다. 칸보다 조금 아래에 둔다.
            KnockbackShapes.Piece(shapes.Torus(0.12f / (R + 0.35f), 96, 6), t, new Vector3(0f, -0.08f, 0f), Vector3.one * (R + 0.35f),
                                  rimRingMaterial, name: "RimRing");

            // 바닥 큰 고리 셋.
            var ringMesh = shapes.FlatRing(0.985f);
            var ringMat = KnockbackAimIndicatorView.CreateTransparentMaterial();
            ringMat.color = new Color(1f, 1f, 1f, 0.3f);
            ringMat.renderQueue = DecalQueue;
            decalMaterials.Add(ringMat);
            foreach (var f in new[] { 0.3f, 0.6f, 0.9f })
                KnockbackShapes.Piece(ringMesh, t, new Vector3(0f, 0.015f, 0f), Vector3.one * (R * f), ringMat, name: "FloorRing");

            // 멀리 떠 있는 오락기.
            for (int k = 0; k < 14; k++)
            {
                float a = k / 14f * Mathf.PI * 2f + (float)rng.NextDouble() * 0.2f;
                float r = R + 26f + (float)rng.NextDouble() * 20f;
                var cab = Cabinet(t, k);
                cab.localPosition = new Vector3(Mathf.Cos(a) * r, -8f + (float)rng.NextDouble() * 10f, Mathf.Sin(a) * r);
                cab.localRotation = Quaternion.LookRotation(-new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)));
                Float(cab, new Vector3(0f, 6f, 0f), 0.6f, (float)rng.NextDouble() * 6f);
            }
            var star = shapes.Star();
            var torus = shapes.Torus(0.28f, 24, 8);
            for (int k = 0; k < 24; k++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                float r = R + 14f + (float)rng.NextDouble() * 50f;
                var c = KnockbackTheme.Rainbow[k % 6];
                var go = KnockbackShapes.Piece(k % 2 == 0 ? star : torus, t,
                    new Vector3(Mathf.Cos(a) * r, -14f + (float)rng.NextDouble() * 22f, Mathf.Sin(a) * r),
                    Vector3.one * (k % 2 == 0 ? 2.2f : 1.8f) * (0.8f + (float)rng.NextDouble() * 0.8f),
                    shapes.Unlit(c), Quaternion.Euler((float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f, 0f),
                    k % 2 == 0 ? "Star" : "Ring");
                if (k % 2 == 0) go.transform.localScale = new Vector3(go.transform.localScale.x, 0.5f, go.transform.localScale.z);
                Float(go.transform, new Vector3(20f, 35f, 10f), 0.8f, (float)rng.NextDouble() * 6f);
            }
        }

        private Transform Cabinet(Transform parent, int index)
        {
            var g = new GameObject("Cabinet").transform;
            g.SetParent(parent, false);
            var body = Color.Lerp(KnockbackTheme.Rainbow[index % 6], Color.white, 0.45f);
            KnockbackShapes.Prim(PrimitiveType.Cube, g, new Vector3(0f, 2.2f, 0f), new Vector3(2.6f, 4.4f, 2.2f), shapes.Lit(body));
            KnockbackShapes.Prim(PrimitiveType.Cube, g, new Vector3(0f, 2.9f, 1.12f), new Vector3(1.9f, 1.5f, 0.05f),
                                 shapes.Unlit(KnockbackTheme.Hex(0x6FF3FF)));
            KnockbackShapes.Prim(PrimitiveType.Cube, g, new Vector3(0f, 4.7f, 0.3f), new Vector3(2.8f, 0.8f, 1.4f),
                                 shapes.Unlit(KnockbackTheme.Rainbow[(index + 2) % 6]));
            KnockbackShapes.Prim(PrimitiveType.Cube, g, new Vector3(0f, 1.6f, 1.3f), new Vector3(2.4f, 0.25f, 0.7f),
                                 shapes.Lit(KnockbackTheme.Hex(0x2A1250)));
            for (int b = 0; b < 3; b++)
                KnockbackShapes.Prim(PrimitiveType.Sphere, g, new Vector3(-0.6f + b * 0.6f, 1.78f, 1.4f), Vector3.one * 0.26f,
                                     shapes.Unlit(KnockbackTheme.Rainbow[(index + b * 2) % 6]));
            return g;
        }

        private static Texture2D GridTexture()
        {
            const int size = 64;
            var px = new Color[size * size];
            var dark = KnockbackTheme.Hex(0x1A0F3A);
            for (int i = 0; i < px.Length; i++) px[i] = dark;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                if (x < 2 || y < 2)
                {
                    // 가로줄·세로줄이 칸마다 다른 무지개 색을 띤다 — 큰 판에서 색 띠가 흐르게.
                    px[y * size + x] = KnockbackTheme.Rainbow[(x < 2 ? y : x) * 6 / size];
                }
            }
            return Make(px, size);
        }

        // ---------------- 공통 ----------------

        private void Float(Transform t, Vector3 spinDegPerSec, float bob, float phase)
            => floaters.Add((t, spinDegPerSec, bob, phase, t.localPosition.y));

        public void LateTick()
        {
            if (theme.Kind == KnockbackThemeKind.Plain) return;
            ApplyCamera();
            float now = Time.time;
            if (lavaMaterial != null) lavaMaterial.mainTextureOffset = new Vector2(now * 0.010f, now * 0.006f);
            if (lavaOverlay != null) lavaOverlay.mainTextureOffset = new Vector2(-now * 0.016f, now * 0.011f);
            if (gridMaterial != null) gridMaterial.mainTextureOffset = new Vector2(0f, now * 0.08f);
            if (rimRingMaterial != null) rimRingMaterial.color = KnockbackTheme.FromHsl(Mathf.Repeat(now * 0.12f, 1f), 0.9f, 0.75f);
            float dt = Time.deltaTime;
            foreach (var f in floaters)
            {
                if (f.t == null) continue;
                f.t.Rotate(f.spin * dt, Space.Self);
                var p = f.t.localPosition;
                p.y = f.baseY + Mathf.Sin(now * 0.8f + f.phase) * f.bob;
                f.t.localPosition = p;
            }
        }

        private static void Splat(Color[] px, int size, int cx, int cy, float r, Color c, float strength, bool hard = false)
        {
            int ir = Mathf.CeilToInt(r);
            for (int y = -ir; y <= ir; y++)
            for (int x = -ir; x <= ir; x++)
            {
                float d = Mathf.Sqrt(x * x + y * y) / r;
                if (d > 1f) continue;
                int px0 = ((cx + x) % size + size) % size, py0 = ((cy + y) % size + size) % size;
                float k = hard ? strength : (1f - d) * (1f - d) * strength;
                px[py0 * size + px0] = Color.Lerp(px[py0 * size + px0], c, k);
            }
        }

        private static Texture2D Make(Color[] px, int size, bool clamp = false)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
            };
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private Texture2D Track(Texture2D t)
        {
            textures.Add(t);
            return t;
        }

        public void Dispose()
        {
            if (savedRender && skyOwner == this)
            {
                RenderSettings.fog = baseline.fog;
                RenderSettings.fogMode = baseline.mode;
                RenderSettings.fogColor = baseline.color;
                RenderSettings.fogStartDistance = baseline.start;
                RenderSettings.fogEndDistance = baseline.end;
                RenderSettings.ambientMode = baseline.ambient;
                RenderSettings.ambientSkyColor = baseline.sky;
                RenderSettings.ambientEquatorColor = baseline.equator;
                RenderSettings.ambientGroundColor = baseline.ground;
                // 세 가지 색 모드로 바꾸면 주변광 구가 다시 계산된다 — 모드만 되돌리면 로비가 주황·보라로 남는다.
                RenderSettings.ambientProbe = baseline.probe;
                RenderSettings.ambientIntensity = baseline.intensity;
                skyOwner = null;
            }
            if (savedCamera != null) Restore(savedCamera);
            if (root != null) Object.Destroy(root);
            if (lavaMaterial != null) Object.Destroy(lavaMaterial);
            if (lavaOverlay != null) Object.Destroy(lavaOverlay);
            if (gridMaterial != null) Object.Destroy(gridMaterial);
            if (rimRingMaterial != null) Object.Destroy(rimRingMaterial);
            if (runeMaterial != null) Object.Destroy(runeMaterial);
            foreach (var m in decalMaterials) if (m != null) Object.Destroy(m);
            foreach (var t in textures) if (t != null) Object.Destroy(t);
            shapes.Dispose();
        }
    }
}
