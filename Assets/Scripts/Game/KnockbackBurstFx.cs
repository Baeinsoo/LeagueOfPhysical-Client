using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 웹 시안의 <c>burst</c>(작은 조각이 흩어지며 줄어듦)와 <c>ring</c>(바닥에 납작한 고리가 퍼지며 옅어짐).
    /// 조각·고리를 미리 만들어 두고 돌려 쓴다 — 넘치면 가장 오래된 것을 다시 쓴다(시안과 같음).
    /// 조각 색은 공유 재질(색별 하나)로 — 조각마다 색을 따로 두면 모바일에서 그리기 묶음이 깨진다.
    /// 끝색으로 바뀌는 조각(불 → 연기)은 몇 단계로 끊어 같은 재질을 돌려 쓴다.
    /// </summary>
    public sealed class KnockbackBurstFx : ILateTickable, System.IDisposable
    {
        public const int MaxParticles = 400;
        public const int MaxRings = 24;
        private const int FadeSteps = 4;

        internal struct Particle
        {
            public Vector3 Position;
            public Vector3 Velocity;
            public float Gravity;
            public float Life;
            public float MaxLife;
            public float Size;
            public Color From;
            public Color? To;
        }

        private sealed class RingSlot
        {
            public Transform t;
            public Material material;
            public float life, duration, r0, r1, opacity;
            public Color color;
        }

        private readonly KnockbackShapes shapes = new KnockbackShapes();
        private readonly Particle[] particles = new Particle[MaxParticles];
        private readonly Transform[] pieces = new Transform[MaxParticles];
        private readonly MeshRenderer[] renderers = new MeshRenderer[MaxParticles];
        private readonly int[] shownStep = new int[MaxParticles];
        private readonly RingSlot[] rings = new RingSlot[MaxRings];
        private int nextParticle = -1, nextRing = -1;
        private GameObject root;
        private Mesh cube;
        private readonly System.Random rng = new System.Random(5);

        internal int NextParticleIndex => (nextParticle + 1) % MaxParticles;
        internal Particle ParticleAt(int i) => particles[i];

        /// <summary>시안 burst(x,y,z,n,col,spd,up,size,grav,life,dir,toCol).</summary>
        public void Burst(Vector3 at, int count, Color[] colors, float speed, float up, float size, float gravity = 18f, float life = 0.7f,
                          Vector2? dir = null, Color? fadeTo = null)
        {
            if (colors == null || colors.Length == 0 || count <= 0) return;
            for (int k = 0; k < count; k++)
            {
                int i = nextParticle = (nextParticle + 1) % MaxParticles;
                float a = (float)rng.NextDouble() * 7f;
                float vx = Mathf.Cos(a) * speed * (float)rng.NextDouble();
                float vz = Mathf.Sin(a) * speed * (float)rng.NextDouble();
                if (dir is Vector2 d)
                {
                    vx += d.x * speed;
                    vz += d.y * speed;
                }
                float l = life * (0.6f + (float)rng.NextDouble() * 0.6f);
                particles[i] = new Particle
                {
                    Position = at,
                    Velocity = new Vector3(vx, up * (0.4f + (float)rng.NextDouble() * 0.8f), vz),
                    Gravity = gravity,
                    Life = l,
                    MaxLife = l,
                    Size = size * (0.5f + (float)rng.NextDouble() * 0.8f),
                    From = colors[k % colors.Length],
                    To = fadeTo,
                };
                shownStep[i] = -1;
            }
        }

        /// <summary>시안 ring(x,y,z,r0,r1,dur,col,op).</summary>
        public void Ring(Vector3 at, float r0, float r1, float seconds, Color color, float opacity = 0.9f)
        {
            EnsureRoot();
            int i = nextRing = (nextRing + 1) % MaxRings;
            var r = rings[i];
            if (r == null)
            {
                r = rings[i] = new RingSlot();
                r.material = shapes.FreshClear(color);
                r.t = KnockbackShapes.Piece(shapes.FlatRing(0.86f), root.transform, Vector3.zero, Vector3.one, r.material, name: "BurstRing").transform;
            }
            r.t.position = at + Vector3.up * 0.06f;
            r.life = r.duration = seconds;
            r.r0 = r0;
            r.r1 = r1;
            r.opacity = opacity;
            r.color = color;
            r.t.gameObject.SetActive(true);
        }

        /// <summary>조각 한 개를 dt만큼 움직이고 그릴 크기를 돌려준다(0이면 안 보임). 시안 L670 그대로.</summary>
        internal static float Step(ref Particle p, float dt)
        {
            if (p.Life <= 0f) return 0f;
            p.Life -= dt;
            p.Velocity.y -= p.Gravity * dt;
            p.Position += p.Velocity * dt;
            if (p.Life <= 0f) return 0f;
            float lf = Mathf.Max(0f, p.Life / p.MaxLife);
            //  끝색이 있는 조각(연기)은 커지며 사라지고, 없는 조각은 작아지며 사라진다.
            return p.Size * (p.To.HasValue ? 0.6f + 0.8f * (1f - lf) : lf);
        }

        internal static Color ColorAt(in Particle p, int step)
            => p.To is Color to ? Color.Lerp(p.From, to, step / (float)(FadeSteps - 1)) : p.From;

        internal static int FadeStep(in Particle p)
        {
            if (!p.To.HasValue || p.MaxLife <= 0f) return 0;
            float lf = Mathf.Max(0f, p.Life / p.MaxLife);
            return Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(1f, (1f - lf) * 1.6f) * (FadeSteps - 1) + 0.5f), 0, FadeSteps - 1);
        }

        public void LateTick() => Advance(Time.deltaTime);

        internal void Advance(float dt)
        {
            for (int i = 0; i < MaxParticles; i++)
            {
                if (particles[i].Life <= 0f && pieces[i] == null) continue;
                float s = Step(ref particles[i], dt);
                if (s <= 0f)
                {
                    if (pieces[i] != null && pieces[i].gameObject.activeSelf) pieces[i].gameObject.SetActive(false);
                    continue;
                }
                var piece = PieceAt(i);
                if (!piece.gameObject.activeSelf) piece.gameObject.SetActive(true);
                piece.position = particles[i].Position;
                piece.localScale = Vector3.one * s;
                int step = FadeStep(particles[i]);
                if (step != shownStep[i])
                {
                    shownStep[i] = step;
                    renderers[i].sharedMaterial = shapes.Unlit(ColorAt(particles[i], step));
                }
            }
            for (int i = 0; i < MaxRings; i++)
            {
                var r = rings[i];
                if (r == null || r.life <= 0f) continue;
                r.life -= dt;
                if (r.life <= 0f)
                {
                    r.t.gameObject.SetActive(false);
                    continue;
                }
                float k = 1f - r.life / r.duration;
                r.t.localScale = Vector3.one * Mathf.Lerp(r.r0, r.r1, k);
                var c = r.color;
                c.a = r.opacity * (1f - k);
                r.material.color = c;
            }
        }

        internal float RingScale(int i) => rings[i] == null || rings[i].life <= 0f ? 0f : rings[i].t.localScale.x;

        private Transform PieceAt(int i)
        {
            if (pieces[i] != null) return pieces[i];
            EnsureRoot();
            if (cube == null) cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var go = KnockbackShapes.Piece(cube, root.transform, Vector3.zero, Vector3.one, shapes.Unlit(particles[i].From), name: "Bit");
            pieces[i] = go.transform;
            renderers[i] = go.GetComponent<MeshRenderer>();
            shownStep[i] = -1;
            return pieces[i];
        }

        private void EnsureRoot()
        {
            if (root == null) root = new GameObject("KnockbackBurstFx");
        }

        public void Dispose()
        {
            shapes.Dispose();
            if (root == null) return;
            if (UnityEngine.Application.isPlaying) Object.Destroy(root);
            else Object.DestroyImmediate(root);
            root = null;
        }
    }
}
