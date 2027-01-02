using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 장독 와장창 판에서만 켜는 조명·후처리: 해(주 조명) 그림자, 이 판 전용 전역 볼륨(약한 블룸·약한 비네팅), 카메라 후처리.
    /// 맵 24 스코프에만 등록되고, 스코프가 사라지면(<see cref="Dispose"/>) 바꾼 값을 모두 처음대로 돌린다 — 맵 23·다른 모드·공용 프로파일은 건드리지 않는다.
    /// 블룸은 문턱을 1보다 높게 두어(HDR일 때) 보통 그림(얼굴판 글자 포함)은 번지지 않고, 1을 넘게 밝은 번개(더하기 섞기)·달아오른 망치·무대 조명 렌즈만 은은히 번진다.
    /// 카메라 후처리가 꺼져 있었으면 볼륨 마스크를 이 판 볼륨 층만으로 바꿔 다른 볼륨은 끼어들지 않는다.
    /// 폰에서 무거우면 <see cref="HighFxKey"/>(기본 켜짐)를 끄면 이 판이 더하는 그림자 켜기·블룸·비네팅이 꺼진다(맵 원래의 그림자 설정은 그대로).
    /// </summary>
    public sealed class BrickWallStageLighting : IStartable, IDisposable
    {
        /// <summary>그림자·블룸·비네팅을 켜는 스위치(PlayerPrefs, 1 = 켬, 없으면 켬).</summary>
        public const string HighFxKey = "LOP.BrickWall.HighFx";

        /// <summary>
        /// 블룸 문턱. HDR이면 1보다 높게 — 보통 그림(얼굴판 글자 포함, 1 이하)은 안 번지고 1을 넘는 번개·열기·렌즈만 번진다.
        /// HDR이 꺼지면 색이 1에서 잘려 1.25는 영영 안 넘으니, 거의 흰색(번개가 포화된 곳)만 넘는 값으로 낮춘다.
        /// </summary>
        public const float BloomThresholdHdr = 1.25f, BloomThresholdLdr = 0.97f;
        public const float BloomIntensity = 0.4f, BloomScatter = 0.55f;
        public const float VignetteIntensity = 0.2f, VignetteSmoothness = 0.45f;
        public const float VolumePriority = 20f;
        /// <summary>
        /// 이 판 볼륨만 올리는 층(프로젝트에서 이름 없는 빈 층). 카메라 후처리가 꺼져 있었으면 카메라 볼륨 마스크를 이 층만으로 바꿔,
        /// 다른 볼륨(다른 모드 장면의 룩 등)이 이 판에 새로 끼어들지 않게 한다.
        /// </summary>
        public const int VolumeLayer = 31;
        /// <summary>그림자 진하기 — 툰 그림자색이 너무 짙게 끊기지 않게 조금 옅게.</summary>
        public const float ShadowStrength = 0.85f;
        private const float FindFor = 30f;

        public static bool HighFx
        {
            get => PlayerPrefs.GetInt(HighFxKey, 1) != 0;
            set => PlayerPrefs.SetInt(HighFxKey, value ? 1 : 0);
        }

        /// <summary>HDR로 그리는가 — 카메라와 지금 URP 에셋 둘 다 HDR이어야 1을 넘는 색이 남는다.</summary>
        public static bool IsHdr(Camera camera)
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            return camera != null && camera.allowHDR && urp != null && urp.supportsHDR;
        }

        public static float BloomThresholdFor(bool hdr) => hdr ? BloomThresholdHdr : BloomThresholdLdr;

        private readonly CameraController cameraController;
        private KnockbackLateUpdateDriver driver;
        private float startTime;
        private bool disposed;

        private Light sun;
        private LightShadows sunShadows;
        private float sunStrength, sunIntensity, dim;
        private Quaternion sunRotation;
        private float? facing;
        private UniversalAdditionalCameraData camData;
        private bool camDataAdded;
        private bool camPost, camShadows;
        private LayerMask camMask;
        private GameObject volumeGo;
        private VolumeProfile profile;

        public BrickWallStageLighting(CameraController cameraController = null)
        {
            this.cameraController = cameraController;
        }

        /// <summary>카메라를 찾는 곳(기본은 카메라 컨트롤러). 시험이 바꿔 끼운다.</summary>
        public Func<Camera> CameraSource { get; set; }

        /// <summary>해를 찾는 곳(기본은 장면의 해). 시험이 바꿔 끼운다.</summary>
        public Func<Light> SunSource { get; set; }

        /// <summary>이 판 볼륨(꺼져 있으면 null, 시험용).</summary>
        public Volume Volume { get; private set; }

        /// <summary>손댄 해(시험용).</summary>
        public Light Sun => sun;

        /// <summary>손댄 카메라(시험용).</summary>
        public Camera Camera => camData != null ? camData.GetComponent<Camera>() : null;

        public bool Enabled { get; private set; }

        public void Start()
        {
            if (disposed) return;
            startTime = Time.time;
            Enabled = HighFx;
            TryApply();
            if (sun == null || camData == null) driver = KnockbackLateUpdateDriver.Create("BrickWallStageLightingDriver", RetryFind);
        }

        /// <summary>
        /// 카메라·해가 늦게 생길 수 있어 잠깐(30초) 다시 찾는다 — LateUpdate가 부르고 시험도 부른다.
        /// 스코프가 이미 사라졌으면 아무것도 안 한다(같은 프레임에 예약된 LateUpdate가 해제 뒤에 다시 켜지 않게).
        /// </summary>
        public void RetryFind()
        {
            if (disposed) return;
            TryApply();
            if ((sun != null && camData != null) || Time.time - startTime > FindFor)
            {
                if (driver != null) BrickWallLook.Kill(driver.gameObject);
                driver = null;
            }
        }

        //  카메라를 찾은 뒤에야 켠다 — 해만 찾고 카메라를 영영 못 찾으면 아무것도 안 바꾼 채로 끝난다(반쯤 켜진 상태가 없다).
        private void TryApply()
        {
            if (disposed) return;
            if (camData == null) ApplyCamera(CameraSource != null ? CameraSource() : cameraController != null ? cameraController.MainCamera : null);
            if (camData == null) return;
            if (sun == null) ApplySun(SunSource != null ? SunSource() : FindSun());
            if (Enabled && volumeGo == null) MakeVolume();
        }

        /// <summary>해·카메라를 직접 넣어 켠다(시험용). <paramref name="highFx"/>가 거짓이면 그림자·볼륨이 없다.</summary>
        public void Apply(Camera camera, Light light, bool highFx)
        {
            if (disposed || camera == null) return;
            Enabled = highFx;
            ApplyCamera(camera);
            ApplySun(light);
            if (Enabled && volumeGo == null) MakeVolume();
        }

        private void ApplySun(Light light)
        {
            if (light == null || sun != null) return;
            sun = light;
            sunShadows = light.shadows;
            sunStrength = light.shadowStrength;
            sunRotation = light.transform.rotation;
            sunIntensity = light.intensity;
            TurnSun();
            //  연출을 꺼도 맵 원래의 그림자는 그대로 둔다 — 이 판이 더하는 것(그림자 켜기·진하기)만 끈다.
            if (!Enabled) return;
            if (light.shadows == LightShadows.None) light.shadows = LightShadows.Soft;
            light.shadowStrength = ShadowStrength;
        }

        /// <summary>내 자리에서 보는 해의 방향: 내 등 뒤 왼쪽에서 비스듬히.</summary>
        public const float SunSideYaw = 32f;

        /// <summary>
        /// 해를 내 자리 기준으로 돌린다(<paramref name="stageYaw"/> = 내 탑의 방향, 도). 자리마다 내 탑 앞면이 그늘지거나 밝아 색이 달라 보이지 않게 —
        /// 내 화면의 그림만 바뀐다.
        /// </summary>
        public void FaceSeat(float stageYaw)
        {
            if (disposed || (facing.HasValue && Mathf.Approximately(facing.Value, stageYaw))) return;
            facing = stageYaw;
            TurnSun();
        }

        /// <summary>조명이 한 탑으로 모이는 동안 달빛을 낮춰 그 탑을 도드라지게 한다(0 = 평소, 1 = 꺼짐).</summary>
        public void Dim(float amount)
        {
            if (disposed || sun == null || Mathf.Approximately(dim, amount)) return;
            dim = amount;
            sun.intensity = sunIntensity * (1f - amount);
        }

        private void TurnSun()
        {
            if (sun == null || !facing.HasValue) return;
            sun.transform.rotation = Quaternion.Euler(sunRotation.eulerAngles.x, facing.Value + SunSideYaw, 0f);
        }

        private void ApplyCamera(Camera camera)
        {
            if (camera == null || camData != null) return;
            camDataAdded = !camera.TryGetComponent<UniversalAdditionalCameraData>(out _);
            camData = camera.GetUniversalAdditionalCameraData();
            if (camData == null) return;
            camPost = camData.renderPostProcessing;
            camShadows = camData.renderShadows;
            camMask = camData.volumeLayerMask;
            if (!Enabled) return;
            camData.renderShadows = true;
            //  후처리가 꺼져 있던 카메라는 이 판 볼륨만 보게 한다. 이미 켜져 있었으면 원래 보던 볼륨에 이 판 볼륨만 더한다.
            camData.volumeLayerMask = camPost ? camMask | (1 << VolumeLayer) : (LayerMask)(1 << VolumeLayer);
            camData.renderPostProcessing = true;
        }

        /// <summary>이 판 볼륨 프로파일을 만든다. HDR이 아니면 블룸 없이 비네팅만(낮은 문턱이 흰 글자까지 번지게 하므로). 시험이 HDR 여부를 직접 넣는다.</summary>
        internal static VolumeProfile BuildProfile(bool hdr)
        {
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            p.name = "BrickWallStage";
            p.hideFlags = HideFlags.DontSave;
            if (hdr)
            {
                var bloom = p.Add<Bloom>(true);
                bloom.threshold.Override(BloomThresholdFor(true));
                bloom.intensity.Override(BloomIntensity);
                bloom.scatter.Override(BloomScatter);
            }
            var vignette = p.Add<Vignette>(true);
            vignette.intensity.Override(VignetteIntensity);
            vignette.smoothness.Override(VignetteSmoothness);
            return p;
        }

        private void MakeVolume()
        {
            profile = BuildProfile(IsHdr(Camera));
            volumeGo = new GameObject("BrickWallStageVolume") { layer = VolumeLayer };
            Volume = volumeGo.AddComponent<Volume>();
            Volume.isGlobal = true;
            Volume.priority = VolumePriority;
            Volume.sharedProfile = profile;
        }

        //  이 판의 해: 장면 설정의 해, 없으면 켜진 방향 조명 하나.
        private static Light FindSun()
        {
            var s = RenderSettings.sun;
            if (s != null && s.isActiveAndEnabled && s.type == LightType.Directional) return s;
            foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.isActiveAndEnabled && l.type == LightType.Directional) return l;
            return null;
        }

        public void Dispose()
        {
            disposed = true;
            if (driver != null) BrickWallLook.Kill(driver.gameObject);
            driver = null;
            if (sun != null)
            {
                sun.shadows = sunShadows;
                sun.shadowStrength = sunStrength;
                sun.transform.rotation = sunRotation;
                sun.intensity = sunIntensity;
            }
            sun = null;
            if (camData != null)
            {
                camData.renderPostProcessing = camPost;
                camData.renderShadows = camShadows;
                camData.volumeLayerMask = camMask;
                //  우리가 붙인 카메라 부가 정보면 떼어 낸다(원래 없던 것).
                if (camDataAdded) BrickWallLook.Kill(camData);
            }
            camData = null;
            camDataAdded = false;
            if (volumeGo != null) BrickWallLook.Kill(volumeGo);
            volumeGo = null;
            Volume = null;
            if (profile != null)
            {
                foreach (var c in profile.components) BrickWallLook.Kill(c);
                BrickWallLook.Kill(profile);
            }
            profile = null;
        }
    }
}
