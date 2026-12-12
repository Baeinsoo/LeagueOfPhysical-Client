using UnityEngine;
using VContainer.Unity;
using LOP.UI;

namespace LOP
{
    /// <summary>
    /// 발사 버튼을 잡고 있는 동안 바닥에 조준선(끌 때)이나 자동 조준 대상 고리(누르고만 있을 때)를 그린다.
    /// 그려진 몸이 움직인 뒤에 놓아야 떨리지 않아 LateUpdate 발판(3100)으로 돈다.
    /// 메시·재질은 한 번만 만들어 재사용한다(매 프레임 할당 없음).
    /// </summary>
    public class KnockbackAimIndicatorView : IStartable, System.IDisposable
    {
        private const float Height = 0.03f;
        private const float RingOuter = 0.9f;
        private const float RingInner = 0.7f;
        private const int RingSegments = 32;
        private static readonly Color AimColor = new Color(1f, 1f, 1f, 0.45f);
        private static readonly Color CancelColor = new Color(0.6f, 0.6f, 0.6f, 0.3f);
        private static readonly Color TargetColor = new Color(1f, 0.85f, 0.3f, 0.7f);
        // 충격파 폭탄을 든 동안 조준선·대상 고리는 주황 — 다음 탄이 폭탄이라는 걸 겨누는 눈에도 알린다.
        private static readonly Color BombAimColor = new Color(1f, 0.5f, 0.1f, 0.6f);
        private static readonly Color BombTargetColor = new Color(1f, 0.45f, 0.1f, 0.8f);

        private readonly KnockbackAimState aim;
        private readonly ActorRegistry actors;
        private readonly KnockbackClientState state;
        private readonly KnockbackConfig config;
        private readonly IPlayerContext playerContext;

        private Mesh lineMesh;
        private Mesh ringMesh;
        private Material material;
        private readonly GameObject[] lines = new GameObject[3];
        private readonly System.Collections.Generic.List<float> yaws = new System.Collections.Generic.List<float>(3);
        private GameObject ring;
        private KnockbackLateUpdateDriver driver;

        public KnockbackAimIndicatorView(KnockbackAimState aim, ActorRegistry actors, KnockbackClientState state,
                                         KnockbackConfig config, IPlayerContext playerContext)
        {
            this.aim = aim;
            this.actors = actors;
            this.state = state;
            this.config = config;
            this.playerContext = playerContext;
        }

        /// <summary>조준선 폭 = 탄 지름(브롤스타즈처럼 공격이 지나가는 폭만큼 그린다).</summary>
        public static float LineWidthFor(float shotRadius) => shotRadius * 2f;

        /// <summary>이 표시 종류에 칠할 색. 그리지 않는 종류는 null.</summary>
        public static Color? ColorOf(KnockbackPadViewModel.AimKind kind, bool hasBomb = false)
        {
            switch (kind)
            {
                case KnockbackPadViewModel.AimKind.Aim: return hasBomb ? BombAimColor : AimColor;
                case KnockbackPadViewModel.AimKind.Cancel: return CancelColor;
                case KnockbackPadViewModel.AimKind.AutoTarget: return hasBomb ? BombTargetColor : TargetColor;
                default: return null;
            }
        }

        /// <summary>그릴 조준선 방향들(도). 산탄이면 가운데와 ±<paramref name="spreadDegrees"/> 셋, 아니면 하나.</summary>
        public static void LineYaws(float aimYaw, bool spread, float spreadDegrees, System.Collections.Generic.List<float> into)
        {
            into.Clear();
            into.Add(aimYaw);
            if (spread)
            {
                into.Add(aimYaw - spreadDegrees);
                into.Add(aimYaw + spreadDegrees);
            }
        }

        public void Start()
        {
            lineMesh = BuildLineMesh();
            ringMesh = BuildRingMesh();
            material = CreateTransparentMaterial();
            for (int i = 0; i < lines.Length; i++) lines[i] = CreatePiece("AimLine" + i, lineMesh);
            ring = CreatePiece("AimTargetRing", ringMesh);
            driver = KnockbackLateUpdateDriver.Create("KnockbackAimIndicatorDriver", Place);
        }

        private void Place()
        {
            foreach (var l in lines) l.SetActive(false);
            ring.SetActive(false);

            if (material == null)
            {
                return;
            }
            string me = playerContext.entityId;
            var kind = aim.Kind;
            if (kind == KnockbackPadViewModel.AimKind.None || string.IsNullOrEmpty(me) || state.IsEliminated(me))
            {
                return;
            }
            var actor = actors.Get(me);
            if (actor == null || actor.visualGameObject == null)
            {
                return;
            }
            var body = actor.visualGameObject.transform.position;
            // 떨어지는 중에는 바닥 표시가 의미 없다.
            if (body.y < -0.05f)
            {
                return;
            }

            var color = ColorOf(kind, aim.HasBomb).Value;
            material.color = color;
            if (kind == KnockbackPadViewModel.AimKind.AutoTarget)
            {
                ring.transform.position = new Vector3(aim.TargetXZ.x, Height, aim.TargetXZ.y);
                ring.SetActive(true);
            }
            else
            {
                LineYaws(aim.AimYaw, aim.HasSpread && kind == KnockbackPadViewModel.AimKind.Aim, config.SpreadAngleDegrees, yaws);
                for (int i = 0; i < yaws.Count; i++)
                {
                    var line = lines[i];
                    line.transform.SetPositionAndRotation(new Vector3(body.x, Height, body.z), Quaternion.Euler(0f, yaws[i], 0f));
                    line.transform.localScale = new Vector3(1f, 1f, aim.Range > 0f ? aim.Range : config.ShotRange);
                    line.SetActive(true);
                }
            }
        }

        // +z 방향으로 길이 1짜리 납작한 띠. 몸 발밑에 놓고 yaw를 돌리고 z 크기를 내 사거리로 늘린다(사거리 아이템 반영).
        private Mesh BuildLineMesh()
        {
            float half = LineWidthFor(config.ShotRadius) * 0.5f;
            var mesh = new Mesh { name = "AimLine" };
            mesh.vertices = new[]
            {
                new Vector3(-half, 0f, 0f), new Vector3(half, 0f, 0f),
                new Vector3(half, 0f, 1f), new Vector3(-half, 0f, 1f),
            };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildRingMesh()
        {
            var verts = new Vector3[RingSegments * 2];
            var tris = new int[RingSegments * 6];
            for (int i = 0; i < RingSegments; i++)
            {
                float a = i * Mathf.PI * 2f / RingSegments;
                var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                verts[i * 2] = dir * RingInner;
                verts[i * 2 + 1] = dir * RingOuter;
                int next = (i + 1) % RingSegments;
                int t = i * 6;
                tris[t] = i * 2; tris[t + 1] = next * 2 + 1; tris[t + 2] = i * 2 + 1;
                tris[t + 3] = i * 2; tris[t + 4] = next * 2; tris[t + 5] = next * 2 + 1;
            }
            var mesh = new Mesh { name = "AimRing", vertices = verts, triangles = tris };
            mesh.RecalculateBounds();
            return mesh;
        }

        internal static Material CreateTransparentMaterial()
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (shader == null)
            {
                return null;
            }
            var m = new Material(shader);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return m;
        }

        private GameObject CreatePiece(string name, Mesh mesh)
        {
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.SetActive(false);
            return go;
        }

        public void Dispose()
        {
            if (driver != null) Object.Destroy(driver.gameObject);
            foreach (var l in lines) if (l != null) Object.Destroy(l);
            if (ring != null) Object.Destroy(ring);
            if (lineMesh != null) Object.Destroy(lineMesh);
            if (ringMesh != null) Object.Destroy(ringMesh);
            if (material != null) Object.Destroy(material);
        }
    }
}
