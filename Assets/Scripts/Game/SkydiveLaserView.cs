using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 레이저를 화면에 그린다. 서버에서 받는 것이 없다 — 판정과 <b>같은 식</b>에 같은 틱을 넣어
    /// 자세를 구하므로(<see cref="LaserGeometry"/>) 그림과 판정이 구조적으로 같은 자리에 있다.
    ///
    /// <para>씬에 미리 놓을 대상이 아니고 프레임마다 트랜스폼만 옮기므로 MonoBehaviour가 아니라
    /// 진입점이다(<see cref="FlappyChaserView"/>와 같은 이유). 맵 씬에 클라 전용 컴포넌트를 붙이면
    /// 같은 씬을 읽는 서버에서 missing script가 되어 씬 주입이 끊긴다.</para>
    /// </summary>
    public class SkydiveLaserView : ILateTickable, IDisposable
    {
        //  점멸 빔이 예고 없이 켜지면 피할 수 없다 — 피할 수 없는 것은 장애물이 아니라 주사위다.
        private const float TelegraphSeconds = 0.4f;

        private static readonly Color BeamColor = new Color(1f, 0.16f, 0.22f);

        /// <summary>켜진 빔 — 1을 넘는 HDR 색이라 블룸(임계 0.9)에 빛난다(새 룩 슬라이스 4). 예고는 그대로 옅은 빨강.</summary>
        public static readonly Color LitColor = BeamColor * 1.6f;

        /// <summary>빛 번짐 재질 — Resources에 둬야 빌드에 셰이더(LOP/LaserGlow)가 따라간다.</summary>
        public const string GlowMaterialResource = "Laser/LaserGlow";
        public const string CoreMaterialResource = "Laser/LaserCore";

        /// <summary>빛 번짐(겉) 굵기 = 판정 굵기. 보이는 범위가 곧 맞는 범위다 — 더 가늘게 그리면 "틈이 있어 보이는데 죽는다".</summary>
        public static float GlowThickness(float radius) => radius * 2f;

        /// <summary>하얗게 빛나는 심지 — 젤다·미션 임파서블 레이저는 가는 선이다. 빛 번짐의 1/4, 너무 가늘면 멀리서 깜빡인다.</summary>
        public static float CoreThickness(float radius) => Mathf.Max(0.06f, radius * 0.5f);


        //  깊이 옅어짐(LOP/LaserGlow) — 계단(10m 간격)에서 바로 아래 한 장만 밝고 다음 장은 1/3쯤 되게 짧게.
        //  재질 에셋에 값이 저장돼 셰이더 기본값을 덮으므로, 값은 여기 한 곳에 두고 재질마다 덮어쓴다(ApplyFade).
        public const float FadeNear = 2f, FadeFar = 20f, FadeMin = 0.18f, FadeAbove = 0.05f;

        public static void ApplyFade(Material m)
        {
            m.SetFloat("_FadeNear", FadeNear);
            m.SetFloat("_FadeFar", FadeFar);
            m.SetFloat("_FadeMin", FadeMin);
            m.SetFloat("_FadeAbove", FadeAbove);
        }

        //  깊이 옅어짐의 기준점(내 캐릭터) — LOP/LaserGlow가 읽는다. w=1이면 유효, 0이면 셰이더가 카메라 높이를 쓴다.
        private static readonly int FadeOriginId = Shader.PropertyToID("_LaserFadeOrigin");

        private readonly GameFramework.Runner.IRunner runner;
        private readonly LaserField laserField;
        private readonly IPlayerContext playerContext;
        private readonly GameFramework.World.EntityRegistry entityRegistry;

        private readonly List<Transform> beams = new List<Transform>();
        private readonly List<Transform> cores = new List<Transform>();
        private readonly List<MeshRenderer> renderers = new List<MeshRenderer>();
        private readonly List<MeshRenderer> coreRenderers = new List<MeshRenderer>();
        private GameObject root;
        private Material litMaterial;
        private Material telegraphMaterial;
        private Material coreMaterial;

        public SkydiveLaserView(GameFramework.Runner.IRunner runner, LaserField laserField,
                                IPlayerContext playerContext, GameFramework.World.EntityRegistry entityRegistry)
        {
            this.runner = runner;
            this.laserField = laserField;
            this.playerContext = playerContext;
            this.entityRegistry = entityRegistry;
        }

        public void LateTick()
        {
            IReadOnlyList<Laser> lasers = laserField.All;
            if (lasers.Count == 0)
            {
                HideBeams();   // 목록이 비워진 맵(태풍의 눈)에서 이미 만든 빔이 남지 않게
                return;
            }
            if (runner?.tickUpdater == null)
            {
                return;   // 러너가 아직 안 물렸다
            }

            EnsureBeams(lasers);
            UpdateFadeOrigin();

            double interval = runner.tickUpdater.interval;
            if (interval <= 0d)
            {
                return;   // 아직 Run 전이라 틱 간격이 없다 — 나누면 각도가 NaN이 된다
            }

            //  내 캐릭터를 그리는 시각과 같은 값(한 틱 뒤). 예전엔 tickUpdater.tick을 썼는데
            //  그건 "다음에 계산할" 틱이라 몸보다 한 틱 앞이었다 — 빔이 몸보다 먼저 움직여 보였다.
            double renderTick = (runner.tickUpdater.elapsedTime - interval) / interval;

            //  켜짐/꺼짐은 틱 단위 사실이라 소수로 물을 것이 없다. 자세(각도)만 틱 사이를 담는다.
            long tick = (long)System.Math.Floor(renderTick);
            int ahead = Mathf.Max(1, Mathf.RoundToInt(
                TelegraphSeconds / Mathf.Max(0.001f, (float)interval)));

            for (int i = 0; i < lasers.Count; i++)
            {
                Laser laser = lasers[i];
                bool lit = LaserGeometry.Lit(laser, tick);
                bool telegraphing = lit == false && WillLightWithin(laser, tick, ahead);

                renderers[i].enabled = lit || telegraphing;
                coreRenderers[i].enabled = lit;   // 예고는 옅은 번짐만 — 심지가 있으면 켜진 빔과 구별이 안 된다
                if (renderers[i].enabled == false)
                {
                    continue;
                }
                renderers[i].sharedMaterial = lit ? litMaterial : telegraphMaterial;

                float angle = LaserGeometry.Angle(laser, (float)renderTick);
                var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var pivot = new Vector3(laser.Pivot.X, laser.Pivot.Y, laser.Pivot.Z);

                //  원기둥은 가운데가 원점·Y축이 길이라 절반만큼 밀고, Y를 빔 방향(수평)으로 눕힌다.
                var center = pivot + direction * (laser.Length * 0.5f);
                var rotation = Quaternion.Euler(0f, -angle * Mathf.Rad2Deg, 0f) * Quaternion.Euler(0f, 0f, 90f);
                float glow = GlowThickness(laser.Radius) * (lit ? 1f : 0.5f);
                beams[i].SetPositionAndRotation(center, rotation);
                beams[i].localScale = new Vector3(glow, laser.Length * 0.5f, glow);
                if (lit)
                {
                    float core = CoreThickness(laser.Radius);
                    cores[i].SetPositionAndRotation(center, rotation);
                    cores[i].localScale = new Vector3(core, laser.Length * 0.5f, core);
                }
            }
        }

        /// <summary>
        /// 옅어짐 기준 = 내 캐릭터 높이. 카메라는 플레이어가 높이·각도를 바꿔(위로 최대 20m) 기준으로 못 쓴다 —
        /// 카메라 기준이면 바로 아래 그물이 줌에 따라 옅어지기도 한다.
        /// </summary>
        private void UpdateFadeOrigin()
        {
            var entity = string.IsNullOrEmpty(playerContext.entityId) ? null : entityRegistry.Get(playerContext.entityId);
            if (entity == null)
            {
                Shader.SetGlobalVector(FadeOriginId, Vector4.zero);
                return;
            }
            Vector3 p = GameFramework.World.EntityMotionExtensions.GetPosition(entity);
            Shader.SetGlobalVector(FadeOriginId, new Vector4(p.x, p.y, p.z, 1f));
        }

        /// <summary>
        /// 앞으로 <paramref name="ahead"/>틱 안에 켜지나. 켜지기 전에 가는 선으로 예고하려고 쓴다 —
        /// 예고 없이 켜지는 점멸 빔은 피할 수 없고, 피할 수 없는 것은 장애물이 아니라 주사위다.
        /// </summary>
        public static bool WillLightWithin(in Laser laser, long tick, int ahead)
        {
            if (laser.Period <= 0 || laser.OnTicks >= laser.Period)
            {
                return false;   // 상시 점등이면 예고할 것이 없다
            }
            for (int i = 1; i <= ahead; i++)
            {
                if (LaserGeometry.Lit(laser, tick + i))
                {
                    return true;
                }
            }
            return false;
        }

        private void HideBeams()
        {
            for (int i = 0; i < renderers.Count; i++)
            {
                renderers[i].enabled = false;
                coreRenderers[i].enabled = false;
            }
        }

        public int BeamCount => beams.Count;

        public bool AnyBeamEnabled
        {
            get
            {
                for (int i = 0; i < renderers.Count; i++)
                {
                    if (renderers[i].enabled || coreRenderers[i].enabled) return true;
                }
                return false;
            }
        }

        public void SetAllBeamsEnabledForTest(bool on)
        {
            for (int i = 0; i < renderers.Count; i++)
            {
                renderers[i].enabled = on;
                coreRenderers[i].enabled = on;
            }
        }

        public void EnsureBeams(IReadOnlyList<Laser> lasers)
        {
            if (beams.Count == lasers.Count)
            {
                return;
            }

            DestroyBeams();
            root = new GameObject("SkydiveLasers");

            //  번짐·심지 모두 LOP/LaserGlow(가산, 카메라에서 아래로 멀수록 옅어짐) — 겹친 그물의 앞뒤를 밝기로 가른다.
            //  번짐은 가장자리로 옅어지고, 심지는 고르게 하얗게 빛난다(재질 값은 Resources 에셋에).
            var glowTemplate = Resources.Load<Material>(GlowMaterialResource);
            var coreTemplate = Resources.Load<Material>(CoreMaterialResource);
            if (glowTemplate != null && coreTemplate != null)
            {
                litMaterial = new Material(glowTemplate);
                telegraphMaterial = new Material(glowTemplate);
                telegraphMaterial.SetColor("_Color", BeamColor * 0.6f);
                coreMaterial = new Material(coreTemplate);
                ApplyFade(litMaterial);
                ApplyFade(telegraphMaterial);
                ApplyFade(coreMaterial);
            }
            else
            {
                //  재질을 못 찾으면 예전처럼 불투명 빨강 — 레이저가 안 보이는 것보다 낫다.
                var unlit = Shader.Find("Universal Render Pipeline/Unlit");
                litMaterial = new Material(unlit) { color = LitColor };
                telegraphMaterial = new Material(unlit) { color = BeamColor * 0.6f };
                coreMaterial = litMaterial;
            }

            for (int i = 0; i < lasers.Count; i++)
            {
                beams.Add(CreateCylinder($"Beam{i}", litMaterial, renderers));
                cores.Add(CreateCylinder($"Core{i}", coreMaterial, coreRenderers));
            }
        }

        private Transform CreateCylinder(string name, Material material, List<MeshRenderer> into)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(root.transform, worldPositionStays: false);

            //  콜라이더가 붙으면 키네마틱 이동이 벽으로 인식해 레이저 위에 착지한다.
            var collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                DestroyObject(collider);
            }

            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (material != null)
            {
                renderer.sharedMaterial = material;
            }
            into.Add(renderer);
            return go.transform;
        }

        public void Dispose()
        {
            DestroyBeams();
            Shader.SetGlobalVector(FadeOriginId, Vector4.zero);   // 다른 모드로 가도 남으면 그쪽 레이저가 엉뚱하게 옅어진다
        }

        //  에디트 모드 시험에서는 Destroy가 막혀 있다.
        private static void DestroyObject(UnityEngine.Object o)
        {
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }

        private void DestroyBeams()
        {
            beams.Clear();
            cores.Clear();
            renderers.Clear();
            coreRenderers.Clear();
            if (root != null)
            {
                DestroyObject(root);
                root = null;
            }
        }
    }
}
