using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace LOP
{
    /// <summary>
    /// 장독이 깨질 때의 조각·연기·불꽃·빛·집중선. 모두 미리 만들어 두고 돌려쓴다.
    /// 자리는 탑 뿌리(<see cref="BrickJarShape"/> 좌표)로 받는다. 남의 것(mine=false)은 적게·짧게.
    /// </summary>
    public sealed class BrickJarFx : IDisposable
    {
        public const int ShardLimit = 460;
        /// <summary>남의 조각이 한꺼번에 차지할 수 있는 수(8명 판에서 폰이 버티게).</summary>
        public const int OthersShardLimit = 130;
        private const int GlintLimit = 48;
        private const float ShardGravity = 21f, ShardFloor = 0.06f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Color Gold = BrickWallLook.Hex("#ffc531"), Cream = BrickWallLook.Hex("#fff3d6"), Navy = BrickWallLook.Hex("#5a68e0");
        private static readonly Color Hot = new Color(2.6f, 2.1f, 1.3f, 1f);
        private static readonly Color Amber = new Color(2.2f, 0.78f, 0.16f, 0.75f);
        private static readonly Color SparkYellow = BrickWallLook.Hex("#ffd070");
        private static readonly Color SparkOrange = BrickWallLook.Hex("#ff8a2a");
        private static readonly Color SmokeLight = BrickWallLook.Hex("#fff6ea"), SmokeWarm = BrickWallLook.Hex("#f3d3b8");
        private static readonly Color ClayLight = BrickWallLook.Hex("#f2dcc0"), ClayDark = BrickWallLook.Hex("#c99b74");
        private static readonly Color ChipLight = BrickWallLook.Hex("#c9793a"), ChipDark = BrickWallLook.Hex("#7a4024");

        private struct Shard
        {
            public Transform Body;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public Vector3 Velocity, Spin;
            public Quaternion Flat;
            public float Age, Life, Scale;
            public int Bounces;
            public bool On, Resting, Mine;
        }

        /// <summary>카메라를 보는(또는 바닥에 누운) 그림 한 장이 커지며 사라진다.</summary>
        private struct Glint
        {
            public Transform Body;
            public MeshRenderer Renderer;
            public float Age, Life, From, To, Turn, Spin;
            public Color Color;
            public bool Flat;
        }

        /// <summary>내 조각이 바닥에 부딪혔다: (작은 조각인가, 세기 0~1).</summary>
        public event Action<bool, float> Clacked;

        private readonly BrickJarLook look;
        private readonly GameObject root;
        private readonly Shard[] shards = new Shard[ShardLimit];
        private readonly BrickCoinTails tails;
        private readonly Glint[] glints = new Glint[GlintLimit];
        private readonly ParticleSystem dust, sparks, chips, confetti;
        private readonly List<ParticleSystem> unseen;
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private readonly Transform lines;
        private readonly Renderer linesRenderer;
        private int nextShard, nextGlint, othersAlive;
        private float linesAlpha, nextClackAt, slowIn, slowLeft, linesFade = 4.2f;
        private bool slowed;
        private Vector3 eye, eyeForward = Vector3.forward, eyeRight = Vector3.right, eyeUp = Vector3.up;
        private Quaternion eyeRotation = Quaternion.identity;

        public BrickJarFx(BrickJarLook look)
        {
            this.look = look;
            root = new GameObject("BrickJarFx");
            var parent = root.transform;
            for (int i = 0; i < shards.Length; i++)
            {
                var go = BrickWallLook.MeshObject("Shard", parent, null, look.CenterGlaze, Vector3.zero, Quaternion.identity, Vector3.one);
                go.SetActive(false);
                shards[i].Body = go.transform;
                shards[i].Filter = go.GetComponent<MeshFilter>();
                shards[i].Renderer = go.GetComponent<MeshRenderer>();
                shards[i].Renderer.receiveShadows = true;
            }
            for (int i = 0; i < glints.Length; i++)
            {
                var go = BrickWallLook.MeshObject("Glint", parent, look.Quad, look.Glow, Vector3.zero, Quaternion.identity, Vector3.one);
                go.SetActive(false);
                glints[i].Body = go.transform;
                glints[i].Renderer = go.GetComponent<MeshRenderer>();
            }
            tails = new BrickCoinTails(parent, look.Tail);
            dust = Particles("Dust", look.Dust, -0.02f);
            ShapeDust(dust);
            sparks = Particles("Sparks", look.Spark, 1.1f);
            var streak = sparks.GetComponent<ParticleSystemRenderer>();
            streak.renderMode = ParticleSystemRenderMode.Stretch;
            streak.lengthScale = 3f;
            streak.velocityScale = 0.05f;
            chips = Particles("Chips", look.Chip, 1.1f);
            confetti = Particles("Confetti", look.Confetti, 0.35f);
            ShapeConfetti(confetti);
            unseen = new List<ParticleSystem> { dust, sparks, chips, confetti };
            var lineObject = BrickWallLook.MeshObject("Lines", parent, look.Quad, look.Lines, Vector3.zero, Quaternion.identity, Vector3.one);
            lines = lineObject.transform;
            linesRenderer = lineObject.GetComponent<Renderer>();
            lineObject.SetActive(false);
        }

        public void Dispose()
        {
            Clacked = null;
            tails.Dispose();
            BrickWallLook.Kill(root);
        }

        /// <summary>지금 보이는 조각 수(시험·성능 확인용).</summary>
        public int ShardsAlive
        {
            get
            {
                int n = 0;
                for (int i = 0; i < shards.Length; i++) if (shards[i].On) n++;
                return n;
            }
        }

        /// <summary>모두 지운다(새 판).</summary>
        public void Clear()
        {
            for (int i = 0; i < shards.Length; i++) Hide(ref shards[i]);
            tails.Clear();
            for (int i = 0; i < glints.Length; i++)
            {
                glints[i].Age = glints[i].Life;
                glints[i].Body.gameObject.SetActive(false);
            }
            dust.Clear();
            sparks.Clear();
            chips.Clear();
            confetti.Clear();
            linesAlpha = 0f;
            slowIn = slowLeft = 0f;
            Slowness(0f);
            lines.gameObject.SetActive(false);
        }

        // ── 매 프레임 ─────────────────────────────────────

        /// <param name="myRoot">내 탑 뿌리 — 글자 앞을 가리는 조각을 얼른 치운다. 없으면 null.</param>
        /// <param name="clearNearEye">카메라가 내려앉는 완주 장면이면 렌즈 앞 조각을 치운다.</param>
        public void Step(float dt, Camera camera, Transform myRoot, bool clearNearEye)
        {
            if (camera != null)
            {
                var t = camera.transform;
                eye = t.position;
                eyeForward = t.forward;
                eyeRight = t.right;
                eyeUp = t.up;
                eyeRotation = t.rotation;
            }
            float shardTime = dt * Slowness(dt);
            StepShards(shardTime, camera, myRoot, clearNearEye);
            tails.Step(shardTime, eye);
            StepGlints(dt);
            StepLines(dt, camera);
        }

        //  터진 조각이 확 퍼진 뒤 공중에서 잠깐 느려졌다가 후두둑 떨어진다. 탑·글자·시계는 느려지지 않는다.
        private const float SlowDelay = 0.07f, SlowSpeed = 0.14f;

        /// <summary>조각과 불꽃만 잠깐 느리게 흐르게 한다.</summary>
        public void Slow(float seconds)
        {
            slowIn = SlowDelay;
            slowLeft = seconds;
        }

        /// <summary>지금 조각이 느려져 있나(시험용).</summary>
        public bool Slowed => slowed;

        private float Slowness(float dt)
        {
            if (slowIn > 0f) slowIn -= dt;
            else if (slowLeft > 0f) slowLeft -= dt;
            bool on = slowIn <= 0f && slowLeft > 0f;
            if (on != slowed)
            {
                slowed = on;
                foreach (var system in new[] { dust, sparks, chips, confetti })
                {
                    var main = system.main;
                    main.simulationSpeed = on ? SlowSpeed : 1f;
                }
            }
            return on ? SlowSpeed : 1f;
        }

        private void StepShards(float dt, Camera camera, Transform myRoot, bool clearNearEye)
        {
            bool guard = TextArea(camera, myRoot, out Vector3 low, out Vector3 high);
            float settle = 1f - Mathf.Exp(-22f * dt);
            for (int i = 0; i < shards.Length; i++)
            {
                ref var s = ref shards[i];
                if (!s.On) continue;
                s.Age += dt;
                if (clearNearEye && (s.Body.position - eye).sqrMagnitude < 9f) s.Age = s.Life;
                if (s.Resting) s.Body.rotation = Quaternion.Slerp(s.Body.rotation, s.Flat, settle);
                else Fly(ref s, dt);
                if (guard && s.Age > 0.16f && s.Life > s.Age + 0.12f && Covers(camera, s.Body.position, low, high)) s.Life = s.Age + 0.12f;
                if (s.Age > s.Life - 0.4f) s.Body.localScale = Vector3.one * (s.Scale * Mathf.Max(0f, (s.Life - s.Age) / 0.4f));
                if (s.Age >= s.Life) Hide(ref s);
            }
        }

        private void Fly(ref Shard s, float dt)
        {
            s.Velocity.y -= ShardGravity * dt;
            var at = s.Body.position + s.Velocity * dt;
            if (at.y < ShardFloor)
            {
                at.y = ShardFloor;
                if (s.Bounces++ == 0 || s.Velocity.y < -2.5f) Clack(ref s, at);
                if (s.Velocity.y < -1.2f)
                {
                    s.Velocity.y *= -Random.Range(0.28f, 0.46f);
                    s.Velocity.x *= 0.55f;
                    s.Velocity.z *= 0.55f;
                    s.Spin = Random.onUnitSphere * (s.Spin.magnitude * 0.75f);
                }
                else
                {
                    s.Resting = true;
                    s.Flat = LieFlat(s.Body.rotation, s.Filter.sharedMesh);
                }
            }
            s.Body.position = at;
            s.Body.Rotate(s.Spin * dt, Space.World);
        }

        private void Hide(ref Shard s)
        {
            if (!s.On) return;
            s.On = false;
            if (!s.Mine) othersAlive--;
            s.Body.gameObject.SetActive(false);
        }

        //  얇은 쪽이 위를 보게 눕힌다.
        private static Quaternion LieFlat(Quaternion now, Mesh mesh)
        {
            var size = mesh.bounds.size;
            var thin = size.x < size.y && size.x < size.z ? Vector3.right : size.y < size.z ? Vector3.up : Vector3.forward;
            var world = now * thin;
            return Quaternion.FromToRotation(world, world.y < 0f ? Vector3.down : Vector3.up) * now;
        }

        private void Clack(ref Shard s, Vector3 at)
        {
            if (!s.Mine || s.Filter.sharedMesh == look.Coin) return;
            float power = Mathf.Clamp01(-s.Velocity.y / 14f);
            bool small = s.Scale < 0.8f;
            if (s.Bounces == 1)
            {
                if (!small && Random.value < 0.45f)
                    Puff(at + Vector3.up * 0.08f, new Vector3(s.Velocity.x * 0.25f, 0.5f, s.Velocity.z * 0.25f), Random.Range(0.28f, 0.5f), Random.Range(0.35f, 0.55f));
                for (int i = 0; i < 2; i++)
                    Emit(chips, at, new Vector3(Random.Range(-2f, 2f), Random.Range(1.5f, 4f) * (0.4f + power), Random.Range(-2f, 2f)),
                        Random.Range(0.05f, 0.10f), 0.45f, i == 0 ? ChipLight : ChipDark);
            }
            if (power < 0.12f || Time.unscaledTime < nextClackAt) return;
            nextClackAt = Time.unscaledTime + Random.Range(0.022f, 0.05f);
            Clacked?.Invoke(small, power);
        }

        //  세 글자(가운데와 좌우 장독)가 화면에서 차지하는 네모.
        private static bool TextArea(Camera camera, Transform myRoot, out Vector3 low, out Vector3 high)
        {
            low = high = default;
            if (camera == null || myRoot == null) return false;
            const float Middle = BrickJarShape.Pedestal + BrickJarShape.JarHeight * 0.5f;
            low = camera.WorldToViewportPoint(myRoot.TransformPoint(new Vector3(-1.75f, Middle - 0.42f, -0.7f)));
            high = camera.WorldToViewportPoint(myRoot.TransformPoint(new Vector3(1.75f, Middle + 0.42f, -0.7f)));
            return true;
        }

        private static bool Covers(Camera camera, Vector3 at, Vector3 low, Vector3 high)
        {
            var p = camera.WorldToViewportPoint(at);
            return p.z > 0f && p.z < low.z + 0.15f && p.x > low.x && p.x < high.x && p.y > low.y && p.y < high.y;
        }

        private void StepGlints(float dt)
        {
            for (int i = 0; i < glints.Length; i++)
            {
                ref var g = ref glints[i];
                if (g.Age >= g.Life) continue;
                g.Age += dt;
                if (g.Age < 0f) continue;
                float a = g.Age / g.Life;
                if (a >= 1f)
                {
                    g.Age = g.Life;
                    g.Body.gameObject.SetActive(false);
                    continue;
                }
                float grow = 1f - (1f - a) * (1f - a) * (1f - a);
                g.Body.localScale = Vector3.one * Mathf.Lerp(g.From, g.To, grow);
                g.Body.rotation = (g.Flat ? Quaternion.Euler(90f, 0f, 0f) : eyeRotation) * Quaternion.Euler(0f, 0f, g.Turn + g.Spin * g.Age);
                var color = g.Color;
                color.a *= (1f - a) * (1f - a * a);
                block.SetColor(BaseColorId, color);
                g.Renderer.SetPropertyBlock(block);
                if (!g.Body.gameObject.activeSelf) g.Body.gameObject.SetActive(true);
            }
        }

        private void StepLines(float dt, Camera camera)
        {
            linesAlpha = Mathf.Max(0f, linesAlpha - dt * linesFade);
            bool on = linesAlpha > 0f && camera != null;
            if (lines.gameObject.activeSelf != on) lines.gameObject.SetActive(on);
            if (!on) return;
            const float Away = 0.8f;
            float height = 2f * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * Away;
            float zoom = 1.02f + 0.25f * linesAlpha;
            lines.SetPositionAndRotation(eye + eyeForward * Away, eyeRotation);
            lines.localScale = new Vector3(height * camera.aspect * zoom, height * zoom, 1f);
            block.SetColor(BaseColorId, new Color(1.5f, 1.25f, 0.9f, linesAlpha));
            linesRenderer.SetPropertyBlock(block);
        }

        // ── 조각 ─────────────────────────────────────────

        /// <summary>장독 하나를 이룬 조각들을 흩뿌린다. <paramref name="at"/>은 그 장독 바닥 가운데.</summary>
        /// <param name="big">여러 층 한꺼번에 — 좌우로 멀리, 오래 남는다.</param>
        public void Break(Transform root, bool mine, BrickJarMeshes.Piece[] pieces, Vector3 at, Material material, int side, float power, bool big, Color ink)
        {
            const float HalfJar = BrickJarShape.JarHeight * 0.5f;
            foreach (var piece in pieces)
            {
                if (!mine && Random.value < 0.45f) continue;
                var a = piece.At;
                float to = big
                    ? Mathf.Abs(a.x) < 0.12f ? (Random.value < 0.5f ? -1f : 1f) : Mathf.Sign(a.x)
                    : Random.value < 0.72f ? side : Mathf.Sign(a.x + 0.001f);
                Vector3 v;
                if (big && mine && Random.value < 0.85f) v = Toss(at + a, to, Random.Range(3.5f, 9.5f));
                else
                {
                    //  글자 앞을 지나지 않게 옆으로 보낸다.
                    v = new Vector3(to * Random.Range(4.2f, 8f) * power + a.x * 2f,
                        big ? Random.Range(0.2f, 1.6f) + (a.y - HalfJar) * 1.5f : Random.Range(1.2f, 4.6f) + (a.y - HalfJar) * 4f,
                        big ? Random.Range(0.6f, 3.8f) : Mathf.Abs(a.z) * 2f + Random.Range(0.8f, 3f));
                }
                Throw(root, mine, piece.Mesh, root.TransformPoint(at + a), material, root.TransformDirection(v), big ? 3.4f : 1.15f, 1f);
            }
            if (!mine) return;
            var spark = root.TransformPoint(at + new Vector3(side * 0.4f, 0.3f, -0.2f));
            for (int i = 0; i < (big ? 12 : 7); i++)
                Emit(sparks, spark, root.TransformDirection(new Vector3(side * Random.Range(2f, 7f), Random.Range(1f, 6f), 0f)), 0.13f, 0.45f, ink);
        }

        public void Throw(Transform root, bool mine, Mesh mesh, Vector3 at, Material material, Vector3 velocity, float life, float scale)
        {
            if (!mine && othersAlive >= OthersShardLimit) return;
            ref var s = ref shards[nextShard];
            nextShard = (nextShard + 1) % shards.Length;
            if (s.On) tails.Drop(s.Body);
            Hide(ref s);
            s.On = true;
            s.Mine = mine;
            if (!mine) othersAlive++;
            s.Resting = false;
            s.Bounces = 0;
            s.Age = 0f;
            s.Life = mine ? life * Random.Range(0.8f, 1.25f) : 1.2f;
            s.Scale = scale;
            s.Velocity = velocity;
            s.Spin = Random.onUnitSphere * Random.Range(200f, 760f);
            s.Filter.sharedMesh = mesh;
            s.Renderer.sharedMaterial = material;
            s.Renderer.shadowCastingMode = mine ? ShadowCastingMode.On : ShadowCastingMode.Off;
            s.Body.SetPositionAndRotation(at, root.rotation);
            s.Body.localScale = Vector3.one * scale;
            s.Body.gameObject.SetActive(true);
        }

        /// <summary>엽전을 위로 뿌린다. <paramref name="side"/>가 0이면 양옆으로.</summary>
        public void Coins(Transform root, bool mine, Vector3 at, int side, int count, float up)
        {
            for (int i = 0; i < count; i++)
            {
                float to = side != 0 ? side : Random.value < 0.5f ? -1f : 1f;
                Throw(root, mine, look.Coin, root.TransformPoint(at + Random.insideUnitSphere * 0.25f), look.Gold,
                    root.TransformDirection(new Vector3(to * Random.Range(1.2f, 5f), Random.Range(0.5f, 1f) * up, Random.Range(-1.6f, 1f))),
                    2.4f, Random.Range(0.85f, 1.15f));
            }
        }

        /// <summary>큰 장독의 잔조각. <paramref name="side"/>가 0이면 양옆으로.</summary>
        public void Crumbs(Transform root, Vector3 at, int side, int count, float up)
        {
            for (int i = 0; i < count; i++)
            {
                float to = side != 0 ? side : i % 2 * 2f - 1f;
                Throw(root, true, look.SmallPieces[i % look.SmallPieces.Length].Mesh, root.TransformPoint(at + Random.insideUnitSphere * 0.4f), look.BigGlaze,
                    root.TransformDirection(new Vector3(to * Random.Range(2f, 8f), Random.Range(0.35f, 1f) * up, Random.Range(-1f, 2f))),
                    1.4f, Random.Range(0.4f, 0.8f));
            }
        }

        /// <summary>화면 가장자리 집중선만 잠깐.</summary>
        public void Focus(float strength)
        {
            linesAlpha = Mathf.Max(linesAlpha, strength);
            linesFade = 4.2f;
        }

        //  떨어질 자리를 먼저 고르고 거기 닿게 던진다.
        private static Vector3 Toss(Vector3 from, float side, float up)
        {
            float time = (up + Mathf.Sqrt(up * up + 2f * ShardGravity * from.y)) / ShardGravity;
            return new Vector3((side * Random.Range(2.0f, 4.9f) - from.x) / time, up, (Random.Range(-1.1f, 2.6f) - from.z) / time);
        }

        // ── 빛 ───────────────────────────────────────────

        private void Light(Material material, Vector3 at, float from, float to, float life, Color color, float spin = 0f, bool flat = false, float delay = 0f)
        {
            ref var g = ref glints[nextGlint];
            nextGlint = (nextGlint + 1) % glints.Length;
            g.Age = -delay;
            g.Life = life;
            g.From = from;
            g.To = to;
            g.Color = color;
            g.Spin = spin;
            g.Flat = flat;
            g.Turn = material == look.Flare ? Random.Range(-12f, 12f) : Random.Range(0f, 360f);
            g.Renderer.sharedMaterial = material;
            g.Body.position = at;
            g.Body.gameObject.SetActive(false);
        }

        /// <summary>망치가 닿은 자리의 번쩍임 + 충격파 + 연기 + 불꽃.</summary>
        public void Impact(Transform root, Vector3 local, int side, float power)
        {
            var at = root.TransformPoint(local);
            var near = at - eyeForward * 0.5f;
            Light(look.Glow, near, 1.2f * power, 2.6f * power, 0.20f, new Color(1.7f, 0.85f, 0.25f, 0.7f));
            Light(look.Burst, near, 0.9f * power, 2.5f * power, 0.17f, Hot, 60f);
            Light(look.Flare, near, 2.6f * power, 0.9f * power, 0.15f, Hot);
            Light(look.Ring, near, 0.5f * power, 2.1f * power, 0.24f, new Color(1.9f, 1.3f, 0.7f, 0.7f));
            for (int i = 0; i < 5f * power; i++)
                Puff(at + root.TransformDirection(new Vector3(side * 0.1f, Random.Range(-0.25f, 0.15f), 0.1f)),
                    root.TransformDirection(new Vector3(side * Random.Range(4f, 9f), Random.Range(-0.8f, 0.9f), Random.Range(-0.2f, 1.2f))),
                    Random.Range(0.28f, 0.5f) * Mathf.Sqrt(power), Random.Range(0.28f, 0.46f));
            for (int i = 0; i < 16f * power; i++)
                Emit(sparks, near, root.TransformDirection(new Vector3(side * Random.Range(1f, 8f), Random.Range(-1.5f, 6.5f), Random.Range(-2f, 1f))),
                    Random.Range(0.05f, 0.10f), Random.Range(0.2f, 0.45f), SparkColor(i, 4));
        }

        /// <summary>여러 층이 아래부터 하나씩 터질 때 그 층의 고리와 좌우로 뿜는 연기·불꽃.</summary>
        public void Layer(Transform root, int layer)
        {
            float y = BrickJarShape.Pedestal + (layer + 0.5f) * BrickJarShape.JarHeight;
            var middle = root.TransformPoint(new Vector3(0f, y, 0f));
            Light(look.Ring, middle, 1.4f, 7.5f, 0.34f, new Color(2.3f, 1.25f, 0.35f, 0.95f), 0f, true);
            Light(look.Glow, middle + eyeForward * 1.1f, 3f, 5.5f, 0.20f, new Color(1.8f, 0.8f, 0.2f, 0.75f));
            for (int side = -1; side < 2; side += 2)
            {
                var end = root.TransformPoint(new Vector3(side * 1.15f, y, -0.4f));
                Light(look.Burst, end, 1f, 2.8f, 0.16f, Hot, 50f);
                for (int k = 0; k < 4; k++)
                    Puff(end, root.TransformDirection(new Vector3(side * (13f - k * 3.2f), Random.Range(-0.2f, 0.9f), Random.Range(0.3f, 1.8f))),
                        1.45f - k * 0.27f, Random.Range(0.55f, 0.8f));
                for (int k = 0; k < 16; k++)
                    Emit(sparks, end, root.TransformDirection(new Vector3(side * Random.Range(3f, 15f), Random.Range(-2f, 5f), Random.Range(-3f, 1f))),
                        Random.Range(0.06f, 0.11f), Random.Range(0.25f, 0.5f), k % 2 == 0 ? SparkYellow : SparkOrange);
            }
        }

        /// <summary>
        /// 여러 층이 함께 터지는 큰 한 방. 빛은 탑 뒤에서 비춰 깨지는 장독이 까맣게 도드라지게 하고, 가운데를 하얗게 덮지 않는다.
        /// </summary>
        /// <param name="tier">콤보를 이은 채 몇 번째인가(1~3). 둘째는 고리와 금빛 비, 셋째는 양옆 불기둥·바닥 충격파·무지개 불꽃까지. 깨지는 층이 많을수록 조각도 많다.</param>
        public void Blast(Transform root, int floors, int tier = 1)
        {
            const float Ped = BrickJarShape.Pedestal, H = BrickJarShape.JarHeight;
            var center = root.TransformPoint(new Vector3(0f, Ped + floors * H * 0.5f, 0f));
            var behind = center + eyeForward * 1.3f;
            linesAlpha = 0.6f + 0.1f * tier;
            linesFade = 4.8f - 0.6f * tier;
            Slow(0.05f + 0.04f * tier);
            Encore(root, center, behind, tier);
            //  카메라 양옆으로 스쳐 가는 큰 조각
            for (int i = 0; i < 5; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f, time = 0.42f + i * 0.03f;
                var from = center + eyeRight * (side * 0.5f);
                var to = eye + eyeRight * (side * Random.Range(0.75f, 1.3f)) + eyeUp * Random.Range(-0.3f, 0.5f);
                Throw(root, true, look.JarPieces[i * 3 % look.JarPieces.Length].Mesh, from, look.CenterGlaze,
                    (to - from) / time + Vector3.up * (ShardGravity * 0.5f * time), 0.75f, 1f);
            }
            Light(look.Glow, behind, 7f, 11f, 0.45f, new Color(1.4f, 0.5f, 0.12f, 0.6f));
            Light(look.Burst, behind, 6f, 14f, 0.45f, new Color(1.9f, 0.9f, 0.3f, 0.75f), 26f);
            Light(look.Ring, behind, 2f, 12f, 0.42f, Amber);
            Light(look.Ring, behind, 1f, 9f, 0.5f, new Color(1.6f, 1.2f, 0.8f, 0.5f), 0f, false, 0.07f);
            var foot = root.TransformPoint(new Vector3(0f, 0.07f, 0f));
            Light(look.Ring, root.TransformPoint(new Vector3(0f, Ped + 0.06f, 0f)), 1.5f, 8f, 0.38f, Hot, 0f, true);
            Light(look.Ring, foot, 2f, 14f, 0.62f, Amber, 0f, true, 0.05f);
            Light(look.Glow, foot, 6f, 9f, 0.5f, new Color(1.5f, 0.7f, 0.2f, 0.6f), 0f, true);

            for (int i = 0; i < 14; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f, y = Ped + (i / 2 + 0.5f) / 7f * floors * H;
                Puff(root.TransformPoint(new Vector3(side * 0.8f, y, Random.Range(0.5f, 1.1f))),
                    root.TransformDirection(new Vector3(side * Random.Range(5f, 13f), Random.Range(0f, 1.8f), Random.Range(0.4f, 2f))),
                    Random.Range(1.1f, 1.8f), Random.Range(0.55f, 0.9f));
            }
            //  바닥을 훑으며 퍼지는 먼지 고리
            for (int i = 0; i < 26; i++)
            {
                float angle = (i + Random.value * 0.6f) / 26f * Mathf.PI * 2f, size = Random.Range(0.6f, 1.15f);
                var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Puff(root.TransformPoint(outward * 1.5f + Vector3.up * (size * 0.52f)),
                    root.TransformDirection(outward * Random.Range(12f, 17f) + Vector3.up * 0.25f), size, Random.Range(0.6f, 1f));
            }
            //  나중에 우수수 떨어지는 잔조각
            for (int i = 0; i < 26 + 8 * (floors / 2); i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                var from = new Vector3(side * Random.Range(0.6f, 1.2f), Ped + Random.value * floors * H, 0.3f);
                Throw(root, true, look.SmallPieces[i % look.SmallPieces.Length].Mesh, root.TransformPoint(from),
                    i % 3 == 0 ? look.CenterGlaze : look.SmallGlaze, root.TransformDirection(Toss(from, side, Random.Range(8.5f, 12.5f))),
                    3.6f, Random.Range(0.35f, 0.7f));
            }
            for (int i = 0; i < 130; i++)
            {
                float angle = Random.value * Mathf.PI * 2f, speed = Random.Range(4f, 17f);
                Emit(sparks, center + Vector3.up * Random.Range(-1.3f, 1.3f),
                    root.TransformDirection(new Vector3(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed * 0.7f + 2f, Random.Range(-5f, 1f))),
                    Random.Range(0.06f, 0.13f), Random.Range(0.35f, 0.85f), SparkColor(i, 5));
            }
        }

        //  콤보를 이을수록 얹는 것. 글자가 있는 가운데는 비우고 탑 뒤와 양옆에만 둔다.
        private void Encore(Transform root, Vector3 center, Vector3 behind, int tier)
        {
            if (tier < 2) return;
            Light(look.Ring, behind, 2f, 17f, 0.6f, new Color(2.4f, 1.6f, 0.5f, 0.85f), 0f, false, 0.12f);
            Light(look.Burst, behind, 8f, 17f, 0.55f, new Color(2.2f, 1.3f, 0.45f, 0.7f), -22f, false, 0.05f);
            for (int i = 0; i < 40 + 30 * (tier - 2); i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                Emit(confetti, root.TransformPoint(new Vector3(side * Random.Range(0.9f, 1.8f), BrickJarShape.Pedestal + Random.Range(0.4f, 2.2f), 0.6f)),
                    root.TransformDirection(new Vector3(side * Random.Range(1.5f, 6f), Random.Range(4f, 9.5f), Random.Range(-0.5f, 2.5f))),
                    Random.Range(0.09f, 0.17f), Random.Range(1.1f, 1.9f), i % 4 == 0 ? Color.white : i % 2 == 0 ? SparkYellow : SparkOrange);
            }
            if (tier < 3) return;
            Light(look.Ring, behind, 1f, 21f, 0.7f, new Color(2.6f, 2.1f, 1.2f, 0.8f), 0f, false, 0.2f);
            var ground = root.TransformPoint(new Vector3(0f, 0.08f, 0f));
            for (int i = 0; i < 3; i++)
                Light(look.Ring, ground, 2f, 17f - i * 3f, 0.55f + i * 0.12f, new Color(2.6f, 1.7f, 0.7f, 0.95f), 0f, true, i * 0.06f);
            for (int i = 0; i < 90; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                Emit(sparks, root.TransformPoint(new Vector3(side * 1.9f, BrickJarShape.Pedestal + 1.6f + Random.value * 3f, 0.2f)),
                    root.TransformDirection(new Vector3(side * Random.Range(4f, 15f), Random.Range(1f, 9f), Random.Range(-1f, 2f))),
                    Random.Range(0.08f, 0.15f), Random.Range(0.4f, 0.8f), Rainbow(i / 90f, 1.3f));
            }
            for (int side = -1; side < 2; side += 2)
            {
                var foot = root.TransformPoint(new Vector3(side * 2.9f, 0.1f, 0.8f));
                Light(look.Glow, foot + Vector3.up * 1.2f, 2f, 5f, 0.5f, new Color(2f, 0.9f, 0.25f, 0.8f), 0f, false, 0.05f);
                Light(look.Flare, foot + Vector3.up * 1.6f, 6f, 2f, 0.35f, Hot, 0f, false, 0.05f);
                for (int i = 0; i < 55; i++)
                    Emit(sparks, foot + root.right * Random.Range(-0.25f, 0.25f),
                        new Vector3(Random.Range(-1.4f, 1.4f), Random.Range(6f, 15f), Random.Range(-1.4f, 1.4f)),
                        Random.Range(0.08f, 0.16f), Random.Range(0.4f, 0.9f), SparkColor(i, 3));
            }
        }

        //  큰 장독에 갇혀 있던 도깨비 빛의 색. 단계가 오를수록 앞에서부터 더 쓴다.
        private static readonly Color[] Hues = { BrickWallLook.Hex("#0094ff"), BrickWallLook.Hex("#8a1fff"), BrickWallLook.Hex("#ff9d00"), BrickWallLook.Hex("#ff1f4f"), BrickWallLook.Hex("#00c84e") };
        private static readonly int[] HueCounts = { 1, 2, 4, 5 };
        private static readonly int[] TailCounts = { 6, 12, 24, 36 };

        public static int HueCount(int grade) => HueCounts[Mathf.Clamp(grade, 1, HueCounts.Length) - 1];

        public static Color Hue(int i, int grade) => Hues[i % HueCount(grade)];

        /// <summary>지금 끌리는 엽전 꼬리 수(시험용).</summary>
        public int TailsAlive => tails.Alive;

        /// <summary>미리 그려 둘 꼬리의 모양과 재질.</summary>
        public (Mesh, Material) TailDrawn => (tails.Mesh, look.Tail);

        /// <summary>큰 장독을 두드릴 때 틈에서 튀는 도깨비 빛.</summary>
        public void Leak(Vector3 at, int grade, float hurt)
        {
            for (int i = 0; i < 4 + (int)(hurt * 12f); i++)
                Emit(sparks, at, Random.onUnitSphere * Random.Range(3f, 7f) + Vector3.up * 2f, Random.Range(0.08f, 0.15f), Random.Range(0.3f, 0.55f), Hue(i, grade));
        }

        /// <summary>
        /// 큰 장독이 터져 갇혀 있던 빛이 나온다: 색색의 빛살이 탑 뒤에서 퍼지고, 엽전이 같은 색 꼬리를 끌며 양옆으로 난다.
        /// 단계가 오를수록 색·빛살·꼬리가 는다. 상대의 것은 빛살 하나만.
        /// </summary>
        /// <returns>꼬리를 단 엽전 수.</returns>
        public int Release(Transform root, bool mine, int grade)
        {
            var center = root.TransformPoint(new Vector3(0f, BrickJarShape.Pedestal + 0.8f, 0f)) + eyeForward * 1.4f;
            int hues = mine ? HueCount(grade) : 1;
            for (int i = 0; i < hues; i++)
            {
                var color = Hue(i, grade);
                float size = mine ? 8f + 2f * grade - 0.8f * i : 4.5f;
                Light(look.Ray, center, size * 0.4f, size, 0.5f + 0.06f * grade, color, i % 2 == 0 ? 25f : -25f, false, 0.03f * i);
            }
            if (!mine) return 0;
            Light(look.Glow, root.TransformPoint(new Vector3(0f, 0.07f, 0f)), 5f, 8f + 2f * grade, 0.7f, Hue(0, grade), 0f, true);
            int count = TailCounts[Mathf.Clamp(grade, 1, TailCounts.Length) - 1];
            for (int i = 0; i < count; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                //  탑 뒤에서 내보낸다 — 앞으로 나오면 꼬리가 보기 글자를 덮는다.
                var coin = shards[nextShard].Body;
                Throw(root, true, look.Coin, root.TransformPoint(new Vector3(side * 0.7f, BrickJarShape.Pedestal + Random.Range(0.4f, 1.3f), 0.9f)), look.Gold,
                    root.TransformDirection(new Vector3(side * Random.Range(3f, 9.5f), Random.Range(4f, 13f), Random.Range(0.2f, 2f))),
                    2.4f, Random.Range(1f, 1.25f));
                tails.Add(coin, Hue(i / 2, grade), 0.16f + 0.05f * grade);
            }
            return count;
        }

        private static Color Rainbow(float hue, float bright)
        {
            var c = Color.HSVToRGB(Mathf.Repeat(hue, 1f), 0.85f, 1f);
            return new Color(c.r * bright, c.g * bright, c.b * bright, 0.9f);
        }

        private const float FinaleHeight = 3.9f;

        /// <summary>내가 다 깬 순간: 금색과 내 자리 색 고리가 두 번 번지고 바닥으로도 퍼진다. 선 고리는 바닥에 닿지 않는 크기까지만 커진다.</summary>
        public void Finale(Transform root, Color seat)
        {
            var center = root.TransformPoint(new Vector3(0f, FinaleHeight, -0.8f));
            var ground = root.TransformPoint(new Vector3(0f, 0.08f, 0f));
            Color gold = new Color(2.1f, 1.45f, 0.45f, 0.9f), mine = new Color(seat.r * 1.7f, seat.g * 1.7f, seat.b * 1.7f, 0.9f);
            Light(look.Burst, center, 3f, 9f, 0.6f, new Color(2f, 1.4f, 0.6f, 0.75f), 24f);
            for (int wave = 0; wave < 2; wave++)
            {
                float delay = wave * 0.4f;
                Light(look.Ring, center, 1.2f, FinaleHeight * 1.9f, 0.9f, gold, 0f, false, delay);
                Light(look.Ring, center, 1f, FinaleHeight * 1.5f, 1f, mine, 0f, false, delay + 0.08f);
                Light(look.Ring, ground, 2f, 15f, 1f, gold, 0f, true, delay);
                Light(look.Ring, ground, 2f, 11.5f, 1.1f, mine, 0f, true, delay + 0.08f);
            }
        }

        //  축하 종이 색: 리그의 금색·크림색·남색에 그 선수의 자리 색.
        private static Color Paper(int i, Color seat) => (i % 5) switch { 0 => Cream, 1 or 3 => Gold, 2 => Navy, _ => seat };

        /// <summary>양옆에서 솟는 색종이 한 번.</summary>
        public void Shower(Transform root, Color seat)
        {
            for (int i = 0; i < 60; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                Emit(confetti, root.TransformPoint(new Vector3(side * Random.Range(0.8f, 2.2f), 0.8f, Random.Range(-0.6f, 0.8f))),
                    root.TransformDirection(new Vector3(side * Random.Range(-0.6f, 2.4f), Random.Range(6f, 10f), Random.Range(-1f, 1f))),
                    Random.Range(0.10f, 0.17f), 2.4f, Paper(i, seat));
            }
        }

        /// <summary>1등 탑 위 하늘에서 내리는 색종이 한 줌.</summary>
        public void Rain(Transform root, Color seat, int count)
        {
            for (int i = 0; i < count; i++)
                Emit(confetti, root.TransformPoint(new Vector3(Random.Range(-5f, 5f), Random.Range(4.6f, 6.8f), Random.Range(-3f, 4f))),
                    new Vector3(Random.Range(-0.7f, 0.7f), Random.Range(-1.2f, -0.2f), Random.Range(-0.7f, 0.7f)),
                    Random.Range(0.15f, 0.27f), Random.Range(2.2f, 3.2f), Paper(Random.Range(0, 5), seat));
        }

        /// <summary>콤보가 끊겨 망치의 쇠테가 튕겨 나간다.</summary>
        public void Unband(Transform root, bool mine, BrickJarMaul maul)
        {
            var iron = look.Plain("#5d6884", "#2c2f4c", 0.55f);
            for (int i = 0; i < maul.Bands; i++)
                Throw(root, mine, look.HammerBand, maul.BandAt(i), iron,
                    root.TransformDirection(new Vector3((i % 2 * 2 - 1) * Random.Range(1.2f, 2.4f), Random.Range(3f, 4.5f), -0.6f)), 1.4f, 0.45f);
        }

        /// <summary>큰 장독이 깨질 때의 충격파.</summary>
        public void Shock(Vector3 at, bool mine)
        {
            float k = mine ? 1f : 0.5f;
            Light(look.Ring, at, 1f, 5.5f, 0.4f, new Color(2f, 1.4f, 0.7f, 0.8f * k));
            Light(look.Burst, at, 1f, 4.5f, 0.26f, new Color(2.3f, 1.6f, 0.7f, k), 40f);
            Light(look.Flare, at - eyeForward * 0.5f, 4.5f, 1.5f, 0.22f, new Color(2.4f, 2f, 1.3f, k));
            Light(look.Ring, new Vector3(at.x, ShardFloor, at.z), 1.5f, 7f, 0.45f, new Color(1.8f, 1.1f, 0.4f, 0.6f * k), 0f, true);
        }

        /// <summary>바닥과 나란한 고리 하나.</summary>
        public void Hoop(Vector3 at, bool mine) =>
            Light(look.Ring, at, 1.2f, 6.5f, 0.4f, new Color(1.9f, 1.4f, 0.8f, mine ? 0.7f : 0.25f), 0f, true);

        /// <summary>탑이 내려앉을 때 받침 둘레의 먼지와 고리.</summary>
        public void Land(Transform root, bool mine)
        {
            Clay(root, new Vector3(0f, BrickJarShape.Pedestal + 0.05f, 0f), mine ? 26 : 6, 1.8f, 0);
            Hoop(root.TransformPoint(new Vector3(0f, 0.07f, 0f)), mine);
        }

        // ── 연기·불꽃 ─────────────────────────────────────

        /// <summary>알갱이를 종류마다 아주 작게 띄운다(미리 그려 두기용). 모두 화면에 한 번씩 잡혔으면 true.</summary>
        public bool WarmUp(Vector3 at, float size)
        {
            for (int i = unseen.Count - 1; i >= 0; i--)
            {
                if (unseen[i].GetComponent<Renderer>().isVisible) unseen.RemoveAt(i);
                else Emit(unseen[i], at, Vector3.zero, size, 0.1f, Color.white);
            }
            return unseen.Count == 0;
        }

        public void Puff(Vector3 at, Vector3 velocity, float size, float life) =>
            Emit(dust, at, velocity, size, life, Color.Lerp(SmokeLight, SmokeWarm, Random.value));

        /// <summary>좌우로 뿜는 흙먼지. <paramref name="side"/>가 0이 아니면 그쪽으로 더.</summary>
        public void Clay(Transform root, Vector3 at, int count, float power, int side)
        {
            bool strong = power > 2f;
            for (int i = 0; i < count; i++)
            {
                float to = i % 2 == 0 ? 1f : -1f;
                if (side != 0 && Random.value < 0.3f) to = side;
                var from = new Vector3(to * Random.Range(0.55f, 0.9f), Random.Range(-0.25f, 0.25f) * (strong ? 4f : 1f), Random.Range(0f, 0.4f));
                var v = new Vector3(to * Random.Range(1.5f, 4.2f) * power, Random.Range(-0.3f, 1.4f) * power, Random.Range(0.2f, 2f));
                Emit(dust, root.TransformPoint(at + from), root.TransformDirection(v), Random.Range(0.5f, 0.95f) * (strong ? 1.5f : 1f),
                    Random.Range(0.35f, 0.7f), Color.Lerp(ClayLight, ClayDark, Random.value));
            }
        }

        public void Sparks(Vector3 at, int count, float speed, Color color)
        {
            for (int i = 0; i < count; i++)
                Emit(sparks, at, Random.onUnitSphere * (speed * Random.Range(0.4f, 1f)) + Vector3.up * (speed * 0.25f),
                    Random.Range(0.05f, 0.12f), Random.Range(0.2f, 0.5f), Color.Lerp(color, Color.white, 0.4f));
        }

        /// <summary>한 곳으로 빨려 드는 빛 알갱이.</summary>
        public void Pull(Vector3 from, Vector3 to, int count, Color color)
        {
            for (int i = 0; i < count; i++)
            {
                float time = Random.Range(0.14f, 0.24f);
                var start = from + Random.insideUnitSphere * 0.4f;
                Emit(sparks, start, (to - start) / time + Vector3.up * (4.9f * 1.1f * time), 0.09f, time, color);
            }
        }

        public void Confetti(Vector3 at, int count, Color seat)
        {
            for (int i = 0; i < count; i++)
                Emit(confetti, at + Random.insideUnitSphere * 0.6f,
                    new Vector3(Random.Range(-4f, 4f), Random.Range(3f, 9f), Random.Range(-4f, 4f)), Random.Range(0.08f, 0.16f),
                    Random.Range(1.6f, 2.8f), Paper(i, seat));
        }

        private static Color SparkColor(int i, int whiteEvery) => i % whiteEvery == 0 ? Color.white : i % 2 == 0 ? SparkYellow : SparkOrange;

        private void Emit(ParticleSystem system, Vector3 at, Vector3 velocity, float size, float life, Color color)
        {
            system.Emit(new ParticleSystem.EmitParams
            {
                position = at,
                velocity = velocity,
                startSize = size,
                startLifetime = life,
                startColor = color,
                rotation = system == dust ? Random.Range(-35f, 35f) : Random.Range(0f, 360f),
            }, 1);
        }

        private ParticleSystem Particles(string name, Material material, float gravity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop();
            var main = system.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 700;
            main.gravityModifier = gravity;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            Fade(system, 1f, new GradientColorKey(Color.white, 0f));
            return system;
        }

        private static void Fade(ParticleSystem system, float middleAlpha, params GradientColorKey[] colors)
        {
            var gradient = new Gradient();
            gradient.SetKeys(colors, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(middleAlpha, 0.4f), new GradientAlphaKey(0f, 1f) });
            var over = system.colorOverLifetime;
            over.enabled = true;
            over.color = gradient;
        }

        //  불빛에 물든 채 확 부풀었다가 보랏빛으로 식으며 뜯겨 사라진다.
        private static void ShapeDust(ParticleSystem system)
        {
            var size = system.sizeOverLifetime;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.30f, 5f, 5f), new Keyframe(0.22f, 0.92f, 1.2f, 1.2f), new Keyframe(1f, 1.32f, 0.2f, 0.2f)));
            Fade(system, 0.86f, new GradientColorKey(BrickWallLook.Hex("#ffb060"), 0f), new GradientColorKey(BrickWallLook.Hex("#ffdcae"), 0.16f),
                new GradientColorKey(Color.white, 0.38f), new GradientColorKey(BrickWallLook.Hex("#cdb9e2"), 1f));
            var drag = system.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.dampen = 0.20f;
            drag.limit = 0.35f;
            var sheet = system.textureSheetAnimation;
            sheet.enabled = true;
            sheet.numTilesX = sheet.numTilesY = 2;
            sheet.frameOverTime = 0f;
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.999f);
            var turn = system.rotationOverLifetime;
            turn.enabled = true;
            turn.z = new ParticleSystem.MinMaxCurve(-0.7f, 0.7f);
        }

        private static void ShapeConfetti(ParticleSystem system)
        {
            var size = system.sizeOverLifetime;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.8f));
            var turn = system.rotationOverLifetime;
            turn.enabled = true;
            //  앞뒤로 뒤집히며 팔랑인다.
            turn.separateAxes = true;
            turn.x = new ParticleSystem.MinMaxCurve(-9f, 9f);
            turn.y = new ParticleSystem.MinMaxCurve(-5f, 5f);
            turn.z = new ParticleSystem.MinMaxCurve(-3f, 3f);
        }
    }
}
