using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 칸 바닥 그림. 바닥은 계산(칸 목록)이라 콜라이더를 두지 않는다 — 칸은 보이기만 한다.
    /// 화면 시각의 정수 틱에서 무너진 칸은 숨기고, 곧 무너질 칸은 빨갛게 깜박인다.
    /// 위험 지대 방식에서는 칸이 사라지지 않고, 위험 지대 칸만 주황-빨강으로 칠한다.
    /// </summary>
    public class KnockbackFloorView : IStartable, ILateTickable, IDisposable
    {
        private readonly float Thickness;
        // 무지개 파도·용암 일렁임은 초당 15번만 칠한다(칸이 1,400개쯤이라 매 프레임은 비싸다).
        private const float PaintSeconds = 1f / 15f;
        private static readonly Color[] ArcadeNeon =
        {
            KnockbackTheme.Hex(0x6FF3FF), KnockbackTheme.Hex(0xB466FF), KnockbackTheme.Hex(0xFF5FD0),
        };
        private const float Gap = 0.96f;
        // 무너지기 1초 전부터 깜박인다(틱 간격 0.02초 기준 50틱).
        private const long WarningTicks = 50;
        private const float BlinkSeconds = 0.15f;

        private static readonly Color32 CrackColor = new Color32(0x3A, 0x26, 0x10, 0xFF);
        // 금 무늬: (가운데에서 옮긴 x, z 비율, 길이 비율, 돌린 각도). 칸 위에 얇은 어두운 띠로 깐다.
        private static readonly (float x, float z, float len, float angle)[] CrackLayout =
        {
            (0f, 0f, 0.9f, 28f),
            (0.18f, -0.12f, 0.55f, -35f),
            (-0.2f, 0.16f, 0.5f, 70f),
        };
        private const float CrackWidth = 0.05f;


        public enum TileLook : byte { Hidden, Normal, WarningOn, WarningOff, Hazard, CollapseOn }

        private readonly GameFramework.Runner.IRunner runner;
        private readonly KnockbackWorld world;
        private readonly KnockbackClientState state;
        private readonly KnockbackTheme theme;
        // 일렁이는 색은 몇 단계로 나눠 단계마다 재질 하나를 돌려 쓴다 — 칸마다 색을 따로 넣으면(속성 블록)
        // 같은 재질끼리 한 번에 그리는 묶음 처리가 깨져 칸 1,400개가 하나씩 따로 그려진다.
        private readonly System.Collections.Generic.Dictionary<int, Material> paintMaterials =
            new System.Collections.Generic.Dictionary<int, Material>();
        private Shader tileShader;
        private Texture2D tileTexture;
        private float nextPaint;
        private Material light;
        private Material dark;
        private Material warning;
        private Material collapseWarning;
        private Material hazardLight;
        private Material hazardDark;
        private Material crackMaterial;
        private GameObject root;
        private int appliedStateVersion = -1;

        private struct Tile
        {
            public GameObject go;
            public MeshRenderer renderer;
            public int x, z;
            public Material baseMaterial;
            public Material hazardMaterial;
            public TileLook look;
            public GameObject[] crackLines;   // 금이 처음 생길 때 한 번 만든다
            public bool crackShown;
            public float distance;   // 판 가운데까지(물결용)
        }
        private Tile[] tiles = Array.Empty<Tile>();

        public KnockbackFloorView(GameFramework.Runner.IRunner runner, KnockbackWorld world, KnockbackClientState state,
                                  KnockbackTheme theme)
        {
            this.runner = runner;
            this.world = world;
            this.state = state;
            this.theme = theme;
            Thickness = theme.TileThickness;
        }

        public void Start()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            tileShader = shader;
            if (theme.Kind != KnockbackThemeKind.Plain) tileTexture = TileTexture(theme.Kind);
            light = TileMaterial(shader, theme.TileA);
            dark = TileMaterial(shader, theme.TileB);
            warning = TileMaterial(shader, theme.Warning);

            collapseWarning = TileMaterial(shader, theme.CollapseWarning);
            hazardLight = TileMaterial(shader, theme.HazardA);
            hazardDark = TileMaterial(shader, theme.Kind == KnockbackThemeKind.Plain ? theme.HazardB : theme.HazardA);
            crackMaterial = new Material(shader) { color = CrackColor };

            root = new GameObject("KnockbackFloor");
            var floor = world.Floor;
            float s = floor.TileSize;
            var list = new List<Tile>(floor.Tiles.Count);
            foreach (var (x, z) in floor.Tiles)
            {
                var tile = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tile.name = $"Tile_{x}_{z}";
                // 판정은 계산이라 콜라이더가 있으면 안 된다(몸 이동 충돌과 섞인다).
                UnityEngine.Object.DestroyImmediate(tile.GetComponent<Collider>());
                tile.transform.SetParent(root.transform, false);
                var c = floor.TileCenter(x, z);
                tile.transform.position = new Vector3(c.x, c.y - Thickness * 0.5f, c.z);
                tile.transform.localScale = new Vector3(s * Gap, Thickness, s * Gap);
                var renderer = tile.GetComponent<MeshRenderer>();
                SetFlatPiece(renderer);
                var baseMaterial = ((x + z) & 1) == 0 ? light : dark;
                renderer.sharedMaterial = baseMaterial;
                list.Add(new Tile { go = tile, renderer = renderer, x = x, z = z, baseMaterial = baseMaterial,
                    hazardMaterial = ((x + z) & 1) == 0 ? hazardLight : hazardDark, look = TileLook.Normal,
                    distance = new Vector2(c.x, c.z).magnitude });
            }
            tiles = list.ToArray();
        }

        public void LateTick()
        {
            if (runner?.tickUpdater == null || tiles.Length == 0)
            {
                return;
            }
            double interval = runner.tickUpdater.interval;
            if (interval <= 0d)
            {
                return;
            }
            // 칸은 틱 단위 사실이라 정수 틱으로 묻는다(소수 틱은 자세용).
            long tick = (long)Math.Floor((runner.tickUpdater.elapsedTime - interval) / interval);
            bool blinkOn = ((int)(Time.unscaledTime / BlinkSeconds) & 1) == 0;

            var floor = world.Floor;
            bool crackDirty = state != null && state.Version != appliedStateVersion;
            if (crackDirty) appliedStateVersion = state.Version;
            for (int i = 0; i < tiles.Length; i++)
            {
                ref var t = ref tiles[i];
                if (crackDirty) RefreshCrack(ref t, i);
                bool solidNow = floor.IsTileSolid(t.x, t.z, tick);
                if (t.crackLines != null) SetCrackActive(ref t, ShouldShowCrack(solidNow, state.CrackCountOf(i)));
                var look = Decide(solidNow, floor.IsTileHazard(t.x, t.z, tick), floor.IsWarning(t.x, t.z, tick, WarningTicks), blinkOn);
                if (look == t.look)
                {
                    continue;
                }
                t.look = look;
                t.go.SetActive(look != TileLook.Hidden);
                t.renderer.sharedMaterial = look == TileLook.WarningOn ? warning
                    : look == TileLook.CollapseOn ? collapseWarning
                    : look == TileLook.Hazard ? t.hazardMaterial
                    : t.baseMaterial;
                if (Animated(look)) Paint(ref t, Time.time, i);
            }

            if ((theme.RainbowFloor || theme.AnimatedHazard) && Time.time >= nextPaint)
            {
                nextPaint = Time.time + PaintSeconds;
                float now = Time.time;
                for (int i = 0; i < tiles.Length; i++)
                {
                    if (Animated(tiles[i].look)) Paint(ref tiles[i], now, i);
                }
            }
        }

        private bool Animated(TileLook look)
            => (look == TileLook.Normal && theme.RainbowFloor) || (look == TileLook.Hazard && theme.AnimatedHazard);

        private void Paint(ref Tile t, float now, int index)
        {
            int slot = PaintSlot(theme, t.look, t.x, t.z, t.distance, now);
            if (!paintMaterials.TryGetValue(slot, out var m))
            {
                m = TileMaterial(tileShader, SlotColor(theme, slot));
                paintMaterials[slot] = m;
            }
            if (t.renderer.sharedMaterial != m) t.renderer.sharedMaterial = m;
        }

        public const int HueSteps = 36;
        public const int WaveSteps = 8;
        private const int ArcadeHazardSlot = 100, LavaHazardSlot = 200;

        /// <summary>
        /// 일렁이는 칸의 지금 색 단계. 오락실 안전 칸 = 무지개 파도(색상 36단계 × 체크 2), 오락실 위험 칸 = 어둠 위 네온 물결
        /// (네온 3색 × 밝기 8단계), 용암 위험 칸 = 두 주황 사이 8단계. 같은 단계 = 같은 재질.
        /// </summary>
        public static int PaintSlot(KnockbackTheme theme, TileLook look, int x, int z, float distance, float seconds)
        {
            if (look == TileLook.Normal)
            {
                int hue = Mathf.Clamp(Mathf.FloorToInt(KnockbackTheme.RainbowHue(x, z, seconds) * HueSteps), 0, HueSteps - 1);
                return hue * 2 + ((x + z) & 1);
            }
            if (theme.Kind == KnockbackThemeKind.Arcade)
            {
                int level = Mathf.RoundToInt(KnockbackTheme.HazardWave(distance, seconds) * (WaveSteps - 1));
                return ArcadeHazardSlot + NeonOf(x, z) * WaveSteps + level;
            }
            float k = 0.5f + 0.5f * Mathf.Sin(seconds * 3f + (x * 1.7f + z * 2.3f));
            return LavaHazardSlot + Mathf.RoundToInt(k * (WaveSteps - 1));
        }

        public static Color SlotColor(KnockbackTheme theme, int slot)
        {
            if (slot >= LavaHazardSlot)
                return Color.Lerp(theme.HazardA, theme.HazardB, (slot - LavaHazardSlot) / (float)(WaveSteps - 1));
            if (slot >= ArcadeHazardSlot)
            {
                int n = (slot - ArcadeHazardSlot) / WaveSteps, level = (slot - ArcadeHazardSlot) % WaveSteps;
                return KnockbackTheme.Desaturate(Color.Lerp(theme.HazardA, ArcadeNeon[n], 0.15f + 0.85f * level / (WaveSteps - 1)),
                                                 KnockbackTheme.ArcadeHazardSaturation);
            }
            float hue = ((slot >> 1) + 0.5f) / HueSteps;
            return KnockbackTheme.FromHsl(hue, KnockbackTheme.RainbowSaturation,
                                          (slot & 1) == 0 ? KnockbackTheme.RainbowLightEven : KnockbackTheme.RainbowLightOdd);
        }

        private static int NeonOf(int x, int z) => ((x * 7 + z * 3) % 3 + 3) % 3;

        private Material TileMaterial(Shader shader, Color color)
        {
            var m = new Material(shader) { color = color };
            if (tileTexture != null) m.mainTexture = tileTexture;
            return m;
        }

        // 칸 무늬: 돌(얼룩 + 흰 테두리) / 사탕(위쪽 광택 + 남색 테두리). 색은 재질 색이 곱해진다.
        private static Texture2D TileTexture(KnockbackThemeKind kind)
        {
            const int size = 64;
            var px = new Color[size * size];
            var rng = new System.Random(7);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int edge = Mathf.Min(Mathf.Min(x, y), Mathf.Min(size - 1 - x, size - 1 - y));
                Color c;
                if (kind == KnockbackThemeKind.Lava)
                {
                    float n = 0.70f + (float)rng.NextDouble() * 0.12f;
                    c = edge < 2 ? Color.white : new Color(n, n * 0.97f, n * 0.94f);
                }
                else
                {
                    float shine = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(x, y), new Vector2(size * 0.35f, size * 0.7f)) / (size * 0.3f));
                    c = edge < 2 ? KnockbackTheme.Hex(0x2A1250) : Color.Lerp(Color.white * 0.84f, Color.white, shine);
                }
                c.a = 1f;
                px[y * size + x] = c;
            }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        /// <summary>
        /// 바닥 조각은 그림자를 받기만 한다. 평평하게 붙어 있어 드리워도 칸 틈에만 보이는데, 1,400개를 그림자용으로 한 번 더 그리게 된다.
        /// </summary>
        internal static void SetFlatPiece(MeshRenderer renderer)
            => renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        /// <summary>금 무늬를 보일까: 칸이 서 있고 금이 하나라도 있을 때. 무너진 칸은 칸째 사라진다.</summary>
        public static bool ShouldShowCrack(bool solid, int crackCount) => solid && crackCount > 0;

        private void RefreshCrack(ref Tile t, int index)
        {
            if (state.CrackCountOf(index) > 0 && t.crackLines == null) BuildCrackLines(ref t);
        }

        private void SetCrackActive(ref Tile t, bool active)
        {
            if (t.crackShown == active || t.crackLines == null) return;
            t.crackShown = active;
            for (int k = 0; k < t.crackLines.Length; k++) t.crackLines[k].SetActive(active);
        }

        private void BuildCrackLines(ref Tile t)
        {
            float s = world.Floor.TileSize * Gap;
            t.crackLines = new GameObject[CrackLayout.Length];
            for (int k = 0; k < CrackLayout.Length; k++)
            {
                var line = GameObject.CreatePrimitive(PrimitiveType.Cube);
                line.name = "Crack";
                UnityEngine.Object.DestroyImmediate(line.GetComponent<Collider>());
                line.transform.SetParent(t.go.transform, false);
                var l = CrackLayout[k];
                // 칸은 높이 Thickness로 늘어난 큐브라 윗면 바로 위에 얹는다(로컬 y 0.5 + 살짝).
                line.transform.localPosition = new Vector3(l.x, 0.5f + 0.005f / Thickness, l.z);
                line.transform.localRotation = Quaternion.Euler(0f, l.angle, 0f);
                // 부모 스케일(s, Thickness, s)을 나눠 월드 크기를 맞춘다.
                line.transform.localScale = new Vector3(CrackWidth / s, 0.01f / Thickness, l.len);
                var lineRenderer = line.GetComponent<MeshRenderer>();
                lineRenderer.sharedMaterial = crackMaterial;
                SetFlatPiece(lineRenderer);
                line.SetActive(false);
                t.crackLines[k] = line;
            }
        }

        public static TileLook Decide(bool solid, bool hazard, bool warningSoon, bool blinkOn)
        {
            if (!solid) return TileLook.Hidden;
            // 위험 지대 칸이 곧 무너지는 경우(서든데스)만 여기서 경고가 겹친다.
            if (hazard) return warningSoon && blinkOn ? TileLook.CollapseOn : TileLook.Hazard;
            if (!warningSoon) return TileLook.Normal;
            return blinkOn ? TileLook.WarningOn : TileLook.WarningOff;
        }

        public void Dispose()
        {
            if (root != null) UnityEngine.Object.Destroy(root);
            if (light != null) UnityEngine.Object.Destroy(light);
            if (dark != null) UnityEngine.Object.Destroy(dark);
            if (warning != null) UnityEngine.Object.Destroy(warning);
            if (collapseWarning != null) UnityEngine.Object.Destroy(collapseWarning);
            if (hazardLight != null) UnityEngine.Object.Destroy(hazardLight);
            if (hazardDark != null) UnityEngine.Object.Destroy(hazardDark);
            if (crackMaterial != null) UnityEngine.Object.Destroy(crackMaterial);
            if (tileTexture != null) UnityEngine.Object.Destroy(tileTexture);
            foreach (var m in paintMaterials.Values) if (m != null) UnityEngine.Object.Destroy(m);
            paintMaterials.Clear();
        }
    }
}
