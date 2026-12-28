using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 뽑기 캡슐 그림. 월드의 캡슐 목록(서버 사실)과 화면 시각만으로 그린다 — 모양은 <see cref="KnockbackCapsuleModel"/>.
    /// 착지 전 예고 동안은 바닥에 색 고리와 커지는 그림자를 두고 위에서 떨어뜨리고, 닿으면 한 번 눌렸다 튄다.
    /// 깨진 틱이 되면 사라지며 뚜껑·그릇이 갈라지고 별이 튄다. 아무도 안 깨면 깜박이다가 조용히 사라진다. 되감아 틱이 거꾸로 가면 다시 나타난다(목록이 곧 사실이라서).
    /// </summary>
    public class KnockbackCapsuleView : IStartable, System.IDisposable
    {
        private const float RockSpeed = 2.4f;
        private const float MarkHeight = 0.04f;
        private const float StarSize = 0.38f;
        private sealed class Piece
        {
            public KnockbackCapsuleModel model;
            public GameObject mark;
            public Transform shadow;
        }

        private sealed class Burst
        {
            public GameObject root;
            public Transform ring;
            public Material ringMaterial;
            public Transform[] bits;
            public Vector3[] velocities;
            public float startedAt;
            public Color color;
        }

        private readonly GameFramework.Runner.IRunner runner;
        private readonly KnockbackWorld world;

        private readonly Dictionary<int, Piece> pieces = new Dictionary<int, Piece>();
        private readonly List<Burst> bursts = new List<Burst>();
        private readonly List<int> scratch = new List<int>();
        //  시간이 다 됐다고 보고 터짐 없이 지운 캡슐. 깨졌다는 소식이 늦게 오면 그때 터뜨린다.
        private readonly HashSet<int> quietlyGone = new HashSet<int>();
        private readonly HashSet<int> alive = new HashSet<int>();
        private GameObject root;
        private KnockbackLateUpdateDriver driver;

        private readonly KnockbackConfig config;
        private Mesh shadowMesh;
        private Material shadowMaterial;
        private readonly KnockbackShapes shapes = new KnockbackShapes();
        private readonly Color[] palette;
        private readonly CameraController cameraController;

        public KnockbackCapsuleView(GameFramework.Runner.IRunner runner, KnockbackWorld world, KnockbackTheme theme, KnockbackConfig config,
                                    CameraController cameraController)
        {
            this.config = config;
            palette = theme.CapsuleShells;
            this.cameraController = cameraController;
            this.runner = runner;
            this.world = world;
        }

        public void Start()
        {
            root = new GameObject("KnockbackCapsules");
            shadowMesh = KnockbackCrateView.BuildDiscMesh();
            shadowMaterial = KnockbackAimIndicatorView.CreateTransparentMaterial();
            shadowMaterial.color = new Color(0f, 0f, 0f, 0.55f);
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
                bool falling = IsFalling(c, renderTick, config.CapsuleDropWarnTicks);
                if (!falling && !c.IsAliveAt(tick))
                {
                    if (BrokenBeforeExpiry(c) && quietlyGone.Remove(c.Id))
                        SpawnBurst(new Vector3(c.Position.x, 0f, c.Position.y), palette[c.Id % palette.Length]);
                    continue;
                }
                alive.Add(c.Id);
                if (!pieces.TryGetValue(c.Id, out var piece))
                {
                    piece = CreatePiece(c.Id, diameter);
                    pieces[c.Id] = piece;
                }
                UpdateMark(piece, c, falling, renderTick, diameter);
                PlacePiece(piece, c, falling, renderTick, interval);
                piece.model.Root.SetActive(KnockbackItemDisplay.BlinkOn(renderTick, c.ExpireTick, (float)interval));
            }

            scratch.Clear();
            foreach (var id in pieces.Keys)
            {
                if (!alive.Contains(id)) scratch.Add(id);
            }
            for (int i = 0; i < scratch.Count; i++)
            {
                var piece = pieces[scratch[i]];
                if (TimedOut(all, scratch[i], tick)) quietlyGone.Add(scratch[i]);
                else SpawnBurst(piece.model.Root.transform.position, palette[scratch[i] % palette.Length]);
                Object.Destroy(piece.model.Root);
                if (piece.mark != null) Object.Destroy(piece.mark);
                pieces.Remove(scratch[i]);
            }

            UpdateBursts();
        }

        /// <summary>시간이 다 되기 전에 깨졌나. 막판에 깨면 이 소식이 화면에서 지운 뒤에 온다.</summary>
        public static bool BrokenBeforeExpiry(in KnockbackCapsules.Capsule c) => c.BrokenTick < c.ExpireTick;

        /// <summary>깨진 게 아니라 시간이 다 돼 사라졌나 — 그때는 터지는 그림을 내지 않는다.</summary>
        public static bool TimedOut(IReadOnlyList<KnockbackCapsules.Capsule> all, int id, long tick)
        {
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Id == id) return tick >= all[i].ExpireTick && all[i].BrokenTick >= all[i].ExpireTick;
            }
            return false;
        }

        private void PlacePiece(Piece piece, in KnockbackCapsules.Capsule c, bool falling, double renderTick, double interval)
        {
            var ground = new Vector3(c.Position.x, 0f, c.Position.y);
            var at = ground;
            float scale = 1f;
            var squash = Vector2.one;
            if (falling)
            {
                float p = KnockbackCrateDisplay.WarnProgress01(renderTick, c.SpawnTick, config.CapsuleDropWarnTicks);
                at.y = KnockbackCapsuleDisplay.FallHeight(p);
                var camera = cameraController != null ? cameraController.MainCamera : null;
                float warnSeconds = (float)(config.CapsuleDropWarnTicks * interval);
                scale = (camera != null ? KnockbackCapsuleDisplay.PerspectiveScale(camera.transform.position, camera.transform.forward, at, ground) : 1f)
                    * Mathf.Clamp01(p * warnSeconds / KnockbackCapsuleDisplay.PopInSeconds);
            }
            else
            {
                squash = KnockbackCapsuleDisplay.LandSquash((float)((renderTick - c.SpawnTick) * interval));
            }
            var model = piece.model;
            model.Root.transform.position = at;
            model.Body.localScale = new Vector3(squash.x * scale, squash.y * scale, squash.x * scale);
            model.SetRock(Time.unscaledTime * RockSpeed + c.Id * 1.6f);
            if (model.Glow.gameObject.activeSelf == falling) model.Glow.gameObject.SetActive(!falling);
            if (!falling) model.Glow.localScale = Vector3.one * (1f + 0.06f * Mathf.Sin(Time.unscaledTime * 3f + c.Id));
        }

        /// <summary>착지가 예고됐고 아직 바닥에 닿지 않았나.</summary>
        public static bool IsFalling(in KnockbackCapsules.Capsule capsule, double renderTick, int warnTicks)
            => renderTick >= capsule.SpawnTick - warnTicks && renderTick < capsule.SpawnTick;

        private void UpdateMark(Piece piece, in KnockbackCapsules.Capsule c, bool falling, double renderTick, float diameter)
        {
            if (!falling)
            {
                if (piece.mark != null) Object.Destroy(piece.mark);
                piece.mark = null;
                return;
            }
            if (piece.mark == null)
            {
                piece.mark = new GameObject($"CapsuleMark_{c.Id}");
                piece.mark.transform.SetParent(root.transform, false);
                piece.mark.transform.position = new Vector3(c.Position.x, MarkHeight, c.Position.y);
                var color = palette[c.Id % palette.Length];
                color.a = 1f;
                //  어두운 바닥에선 그림자가 안 보여 캡슐 색 고리를 같이 둔다.
                KnockbackShapes.Piece(shapes.Torus(0.08f, 32, 6), piece.mark.transform, Vector3.zero,
                                      new Vector3(diameter, 0.2f, diameter), shapes.Lit(color), name: "Ring");
                piece.shadow = KnockbackShapes.Piece(shadowMesh, piece.mark.transform, Vector3.zero, Vector3.one, shadowMaterial,
                                                     name: "Shadow").transform;
            }
            float p = KnockbackCrateDisplay.WarnProgress01(renderTick, c.SpawnTick, config.CapsuleDropWarnTicks);
            float r = Mathf.Lerp(0.3f, 0.95f, p) * diameter;
            piece.shadow.localScale = new Vector3(r, 1f, r);
        }

        private Piece CreatePiece(int id, float diameter)
            => new Piece
            {
                model = KnockbackCapsuleModel.Build(shapes, root.transform, $"Capsule_{id}", palette[id % palette.Length], diameter * 0.5f),
            };

        private void SpawnBurst(Vector3 ground, Color color)
        {
            float radius = world.Capsules.Radius;
            var go = new GameObject("CapsuleBurst");
            go.transform.SetParent(root.transform, false);
            go.transform.position = new Vector3(ground.x, radius, ground.z);
            var ringMaterial = KnockbackAimIndicatorView.CreateTransparentMaterial();
            var ring = KnockbackShapes.Piece(shapes.FlatRing(0.8f, 40), go.transform, new Vector3(0f, 0.05f - radius, 0f), Vector3.one, ringMaterial, name: "Ring");
            const int stars = 6;
            var bits = new Transform[stars + 2];
            var velocities = new Vector3[stars + 2];
            bits[0] = KnockbackShapes.Piece(shapes.Dome(), go.transform, Vector3.zero, Vector3.one * radius, shapes.Unlit(color), name: "Lid").transform;
            velocities[0] = new Vector3(1.8f, 5f, 2.2f);
            bits[1] = KnockbackShapes.Piece(shapes.Dome(), go.transform, Vector3.zero, Vector3.one * radius,
                                            shapes.Unlit(KnockbackCapsuleModel.BowlColor(color)), Quaternion.Euler(180f, 0f, 0f), "Bowl").transform;
            velocities[1] = new Vector3(-1.8f, 3f, -2.2f);
            for (int i = 0; i < stars; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / stars;
                bits[i + 2] = KnockbackShapes.Piece(shapes.Star(), go.transform, Vector3.zero, new Vector3(StarSize, 0.08f, StarSize),
                                                    shapes.Unlit(i % 2 == 0 ? KnockbackCapsuleModel.StarColor : color), name: "Star").transform;
                velocities[i + 2] = new Vector3(Mathf.Cos(a) * 4f, 3.5f, Mathf.Sin(a) * 4f);
            }
            bursts.Add(new Burst
            {
                root = go, ring = ring.transform, ringMaterial = ringMaterial, bits = bits, velocities = velocities,
                startedAt = Time.unscaledTime, color = color,
            });
        }

        private void UpdateBursts()
        {
            for (int i = bursts.Count - 1; i >= 0; i--)
            {
                var b = bursts[i];
                float seconds = Time.unscaledTime - b.startedAt;
                float t = seconds / KnockbackCapsuleDisplay.BreakSeconds;
                if (t >= 1f)
                {
                    Object.Destroy(b.root);
                    Object.Destroy(b.ringMaterial);
                    bursts.RemoveAt(i);
                    continue;
                }
                float ringSize = Mathf.Lerp(0.6f, 1.7f, 1f - (1f - t) * (1f - t));
                b.ring.localScale = new Vector3(ringSize, 1f, ringSize);
                var c = b.color;
                c.a = 0.8f * (1f - t);
                b.ringMaterial.color = c;
                float shrink = 1f - t * t * t * t;
                for (int k = 0; k < b.bits.Length; k++)
                {
                    var v = b.velocities[k];
                    b.bits[k].localPosition = v * seconds + Vector3.down * (9f * seconds * seconds);
                    b.bits[k].localRotation = Quaternion.Euler(k == 1 ? 180f + seconds * 320f : seconds * (k == 0 ? 320f : 0f), seconds * 260f, 0f);
                    float size = (k < 2 ? world.Capsules.Radius : StarSize) * shrink;
                    b.bits[k].localScale = new Vector3(size, k < 2 ? size : 0.08f, size);
                }
            }
        }

        public void Dispose()
        {
            if (driver != null) Object.Destroy(driver.gameObject);
            foreach (var b in bursts)
            {
                if (b.ringMaterial != null) Object.Destroy(b.ringMaterial);
            }
            bursts.Clear();
            if (root != null) Object.Destroy(root);
            if (shadowMesh != null) Object.Destroy(shadowMesh);
            if (shadowMaterial != null) Object.Destroy(shadowMaterial);
            shapes.Dispose();
        }
    }
}
