using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 원판 밖으로 떨어지는 몸이 정해진 높이를 지나는 순간의 연출.
    /// 용암 결투장 = 용암면에서 불꽃이 튀고 고리 둘이 퍼진다, 무지개 오락실 = 무대 아래에서 무지개 반짝이가 흩어진다.
    /// 그려진 몸의 높이만 보고 판정은 하지 않는다(탈락은 서버가 정한다). 기본 테마에선 아무것도 안 한다.
    /// </summary>
    public class KnockbackFallFxView : ILateTickable, System.IDisposable
    {
        /// <summary>오락실에서 반짝이가 터지는 높이(무대 띠 바로 아래).</summary>
        public const float ArcadeBurstY = -2.2f;
        private const float SparkLife = 0.9f;
        private const float RingLife = 0.7f;
        private const float Gravity = 14f;
        private static readonly Color[] FireColors =
        {
            KnockbackTheme.Hex(0xFFF1A8), KnockbackTheme.Hex(0xFFB347), KnockbackTheme.Hex(0xFF6A1F),
        };

        /// <summary>지난 프레임엔 그 높이 위, 이번엔 아래 — 위에서 아래로 지난 순간만 참.</summary>
        public static bool CrossedDown(float previousY, float currentY, float level)
            => previousY >= level && currentY < level;

        private sealed class Spark
        {
            public Transform t;
            public Vector3 velocity;
            public float bornAt;
            public float size;
        }

        private sealed class Ring
        {
            public Transform t;
            public Material material;
            public float bornAt;
            public float delay;
        }

        private readonly ActorRegistry actors;
        private readonly KnockbackTheme theme;
        private readonly KnockbackShapes shapes = new KnockbackShapes();
        private readonly Dictionary<string, float> lastY = new Dictionary<string, float>();
        private readonly List<Spark> sparks = new List<Spark>();
        private readonly List<Ring> rings = new List<Ring>();
        private readonly List<string> gone = new List<string>();
        private readonly System.Random rng = new System.Random(11);
        private GameObject root;

        public KnockbackFallFxView(ActorRegistry actors, KnockbackTheme theme)
        {
            this.actors = actors;
            this.theme = theme;
        }

        private float Level => theme.Kind == KnockbackThemeKind.Lava ? KnockbackBackdropView.LavaY : ArcadeBurstY;

        public void LateTick()
        {
            if (theme.Kind == KnockbackThemeKind.Plain) return;
            if (root == null) root = new GameObject("KnockbackFallFx");

            foreach (var actor in actors.Values)
            {
                var visual = actor.visualGameObject;
                if (visual == null) continue;
                var p = visual.transform.position;
                if (lastY.TryGetValue(actor.entityId, out var prev) && CrossedDown(prev, p.y, Level))
                    Burst(new Vector3(p.x, Level, p.z));
                lastY[actor.entityId] = p.y;
            }
            gone.Clear();
            foreach (var id in lastY.Keys) if (!actors.Contains(id)) gone.Add(id);
            foreach (var id in gone) lastY.Remove(id);

            Animate();
        }

        private void Burst(Vector3 at)
        {
            bool lava = theme.Kind == KnockbackThemeKind.Lava;
            int count = lava ? 26 : 34;
            for (int i = 0; i < count; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                float out_ = 2f + (float)rng.NextDouble() * 4f;
                float up = lava ? 6f + (float)rng.NextDouble() * 7f : 3f + (float)rng.NextDouble() * 6f;
                var color = lava ? FireColors[i % FireColors.Length] : KnockbackTheme.Rainbow[i % KnockbackTheme.Rainbow.Length];
                var go = lava
                    ? KnockbackShapes.Prim(PrimitiveType.Sphere, root.transform, Vector3.zero, Vector3.one, shapes.Unlit(color))
                    : KnockbackShapes.Piece(shapes.Star(), root.transform, Vector3.zero, Vector3.one, shapes.Unlit(color),
                                            Quaternion.Euler((float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f, 0f), "Spark");
                go.transform.position = at;
                sparks.Add(new Spark
                {
                    t = go.transform,
                    velocity = new Vector3(Mathf.Cos(a) * out_, up, Mathf.Sin(a) * out_),
                    bornAt = Time.time,
                    size = lava ? 0.22f + (float)rng.NextDouble() * 0.25f : 0.25f + (float)rng.NextDouble() * 0.2f,
                });
            }
            if (!lava) return;
            for (int k = 0; k < 2; k++)
            {
                var m = KnockbackAimIndicatorView.CreateTransparentMaterial();
                m.color = new Color(1f, 0.7f, 0.3f, 0.8f);
                var go = KnockbackShapes.Piece(shapes.FlatRing(0.85f), root.transform, Vector3.zero, Vector3.one * 0.3f, m, name: "SplashRing");
                go.transform.position = at + Vector3.up * 0.05f;
                go.SetActive(false);
                rings.Add(new Ring { t = go.transform, material = m, bornAt = Time.time, delay = k * 0.18f });
            }
        }

        private void Animate()
        {
            float now = Time.time, dt = Time.deltaTime;
            for (int i = sparks.Count - 1; i >= 0; i--)
            {
                var s = sparks[i];
                float t = (now - s.bornAt) / SparkLife;
                if (t >= 1f || s.t == null)
                {
                    if (s.t != null) Object.Destroy(s.t.gameObject);
                    sparks.RemoveAt(i);
                    continue;
                }
                s.velocity.y -= Gravity * dt;
                s.t.position += s.velocity * dt;
                s.t.localScale = Vector3.one * (s.size * (1f - t));
            }
            for (int i = rings.Count - 1; i >= 0; i--)
            {
                var r = rings[i];
                float t = (now - r.bornAt - r.delay) / RingLife;
                if (t < 0f) continue;
                if (t >= 1f || r.t == null)
                {
                    if (r.t != null) Object.Destroy(r.t.gameObject);
                    Object.Destroy(r.material);
                    rings.RemoveAt(i);
                    continue;
                }
                r.t.gameObject.SetActive(true);
                r.t.localScale = Vector3.one * Mathf.Lerp(0.4f, 3.2f, t);
                var c = r.material.color;
                c.a = 0.8f * (1f - t);
                r.material.color = c;
            }
        }

        public void Dispose()
        {
            foreach (var r in rings) if (r.material != null) Object.Destroy(r.material);
            rings.Clear();
            sparks.Clear();
            if (root != null) Object.Destroy(root);
            shapes.Dispose();
        }
    }
}
