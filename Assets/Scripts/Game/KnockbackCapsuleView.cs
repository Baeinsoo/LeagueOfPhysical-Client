using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 뽑기 캡슐 그림. 월드의 캡슐 목록(서버 사실)과 화면 시각만으로 그린다 — 반투명 색 공 안에 흰 알이 든 모양이고 천천히 돈다.
    /// 깨진 틱이 되면 사라지며 짧게 퍼지는 고리를 남긴다. 되감아 틱이 거꾸로 가면 다시 나타난다(목록이 곧 사실이라서).
    /// </summary>
    public class KnockbackCapsuleView : IStartable, System.IDisposable
    {
        private const float SpinDegreesPerSecond = 50f;
        private static readonly Color[] Palette =
        {
            new Color(0.3f, 0.8f, 1f, 0.55f), new Color(1f, 0.5f, 0.75f, 0.55f),
            new Color(0.5f, 1f, 0.5f, 0.55f), new Color(1f, 0.85f, 0.3f, 0.55f),
        };

        private sealed class Piece
        {
            public GameObject root;
        }

        private sealed class Burst
        {
            public GameObject go;
            public Material material;
            public float startedAt;
            public Color color;
        }

        private readonly GameFramework.Runner.IRunner runner;
        private readonly KnockbackWorld world;

        private readonly Dictionary<int, Piece> pieces = new Dictionary<int, Piece>();
        private readonly List<Burst> bursts = new List<Burst>();
        private readonly List<int> scratch = new List<int>();
        private readonly HashSet<int> alive = new HashSet<int>();
        private GameObject root;
        private Material eggMaterial;
        private readonly List<Material> shellMaterials = new List<Material>();
        private KnockbackLateUpdateDriver driver;

        private readonly KnockbackTheme theme;
        private readonly KnockbackShapes shapes = new KnockbackShapes();
        private Color[] palette = Palette;

        public KnockbackCapsuleView(GameFramework.Runner.IRunner runner, KnockbackWorld world, KnockbackTheme theme)
        {
            this.theme = theme;
            this.runner = runner;
            this.world = world;
        }

        private static Color[] ShellPalette(KnockbackTheme theme)
        {
            var colors = new Color[theme.CapsuleShells.Length];
            for (int i = 0; i < colors.Length; i++)
            {
                colors[i] = theme.CapsuleShells[i];
                colors[i].a = 0.6f;
            }
            return colors;
        }

        public void Start()
        {
            root = new GameObject("KnockbackCapsules");
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            eggMaterial = new Material(unlit) { color = Color.white };
            //  껍데기 색은 맵이 정한다(기본은 하늘·분홍·연두·노랑).
            palette = theme.Kind == KnockbackThemeKind.Plain ? Palette : ShellPalette(theme);
            for (int i = 0; i < palette.Length; i++)
            {
                var m = KnockbackAimIndicatorView.CreateTransparentMaterial();
                m.color = palette[i];
                shellMaterials.Add(m);
            }
            driver = KnockbackLateUpdateDriver.Create("KnockbackCapsuleViewDriver", Place);
        }

        private void Place()
        {
            if (runner?.tickUpdater == null || root == null)
            {
                return;
            }
            double interval = runner.tickUpdater.interval;
            if (interval <= 0d)
            {
                return;
            }
            double renderTick = (runner.tickUpdater.elapsedTime - interval) / interval;
            long tick = (long)System.Math.Floor(renderTick);
            float diameter = world.Capsules.Radius * 2f;

            alive.Clear();
            var all = world.Capsules.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (!c.IsAliveAt(tick))
                {
                    continue;
                }
                alive.Add(c.Id);
                if (!pieces.TryGetValue(c.Id, out var piece))
                {
                    piece = CreatePiece(c.Id, diameter);
                    pieces[c.Id] = piece;
                }
                float bob = theme.Kind == KnockbackThemeKind.Arcade
                    ? Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4f + c.Id)) * diameter * 0.35f : 0f;
                piece.root.transform.SetPositionAndRotation(
                    new Vector3(c.Position.x, diameter * 0.5f + 0.05f + bob, c.Position.y),
                    Quaternion.Euler(0f, Time.unscaledTime * SpinDegreesPerSecond + c.Id * 37f, 0f));
            }

            scratch.Clear();
            foreach (var id in pieces.Keys)
            {
                if (!alive.Contains(id)) scratch.Add(id);
            }
            for (int i = 0; i < scratch.Count; i++)
            {
                var piece = pieces[scratch[i]];
                // 깨져서 사라진 것만 터지는 고리를 남긴다(되감겨 잠깐 사라진 경우도 짧은 고리는 무해하다).
                SpawnBurst(piece.root.transform.position, palette[scratch[i] % palette.Length]);
                Object.Destroy(piece.root);
                pieces.Remove(scratch[i]);
            }

            UpdateBursts();
        }

        private Piece CreatePiece(int id, float diameter)
        {
            var go = new GameObject($"Capsule_{id}");
            go.transform.SetParent(root.transform, false);
            if (theme.Kind == KnockbackThemeKind.Arcade)
            {
                // 뽑기 캡슐: 위 색 반구 + 아래 흰 반구 + 가운데 남색 띠.
                float r = diameter * 0.5f;
                var color = palette[id % palette.Length];
                color.a = 1f;
                KnockbackShapes.Piece(shapes.Dome(), go.transform, Vector3.zero, Vector3.one * r, shapes.Lit(color), name: "Top");
                KnockbackShapes.Piece(shapes.Dome(), go.transform, Vector3.zero, Vector3.one * r, shapes.Lit(Color.white),
                                      Quaternion.Euler(180f, 0f, 0f), "Bottom");
                KnockbackShapes.Piece(shapes.Torus(0.08f, 32, 6), go.transform, Vector3.zero, Vector3.one * r * 1.01f,
                                      shapes.Lit(KnockbackTheme.Hex(0x2A1250)), name: "Band");
                return new Piece { root = go };
            }
            var shell = CreateSphere("Shell", go.transform, shellMaterials[id % shellMaterials.Count], diameter);
            shell.transform.localPosition = Vector3.zero;
            var egg = CreateSphere("Egg", go.transform, eggMaterial, diameter * 0.55f);
            egg.transform.localPosition = new Vector3(0.12f * diameter, -0.05f * diameter, 0f);
            return new Piece { root = go };
        }

        private static GameObject CreateSphere(string name, Transform parent, Material material, float diameter)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * diameter;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        private void SpawnBurst(Vector3 at, Color color)
        {
            var material = KnockbackAimIndicatorView.CreateTransparentMaterial();
            var go = CreateSphere("CapsuleBurst", root.transform, material, 1f);
            go.transform.position = at;
            bursts.Add(new Burst { go = go, material = material, startedAt = Time.unscaledTime, color = color });
        }

        private void UpdateBursts()
        {
            for (int i = bursts.Count - 1; i >= 0; i--)
            {
                var b = bursts[i];
                float t = (Time.unscaledTime - b.startedAt) / KnockbackItemDisplay.BurstSeconds;
                if (t >= 1f)
                {
                    Object.Destroy(b.go);
                    Object.Destroy(b.material);
                    bursts.RemoveAt(i);
                    continue;
                }
                b.go.transform.localScale = Vector3.one * Mathf.Lerp(1.1f, 2.6f, t);
                var c = b.color;
                c.a = Mathf.Lerp(0.6f, 0f, t);
                b.material.color = c;
            }
        }

        public void Dispose()
        {
            if (driver != null) Object.Destroy(driver.gameObject);
            foreach (var b in bursts)
            {
                if (b.material != null) Object.Destroy(b.material);
            }
            bursts.Clear();
            if (root != null) Object.Destroy(root);
            if (eggMaterial != null) Object.Destroy(eggMaterial);
            shapes.Dispose();
            foreach (var m in shellMaterials)
            {
                if (m != null) Object.Destroy(m);
            }
        }
    }
}
