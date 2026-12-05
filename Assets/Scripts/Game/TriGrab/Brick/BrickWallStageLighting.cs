using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 벽 허물기 판에서만 켜는 조명·후처리: 해(주 조명) 그림자, 이 판 전용 전역 볼륨(약한 블룸·약한 비네팅), 카메라 후처리.
    /// 맵 24 스코프에만 등록되고, 스코프가 사라지면(<see cref="Dispose"/>) 바꾼 값을 모두 처음대로 돌린다 — 맵 23·다른 모드·공용 프로파일은 건드리지 않는다.
    /// 블룸은 문턱을 1보다 높게 두어 보통 그림(얼굴판 글자 포함)은 번지지 않고, 1을 넘게 밝은 번개(더하기 섞기)·달아오른 망치·무대 조명 렌즈만 은은히 번진다.
    /// 폰에서 무거우면 <see cref="HighFxKey"/>(기본 켜짐)를 끄면 그림자·블룸·비네팅이 모두 꺼진다.
    /// </summary>
    public sealed class BrickWallStageLighting : IStartable, IDisposable
    {
        /// <summary>그림자·블룸·비네팅을 켜는 스위치(PlayerPrefs, 1 = 켬, 없으면 켬).</summary>
        public const string HighFxKey = "LOP.BrickWall.HighFx";

        public const float BloomThreshold = 1.25f, BloomIntensity = 0.4f, BloomScatter = 0.55f;
        public const float VignetteIntensity = 0.2f, VignetteSmoothness = 0.45f;
        public const float VolumePriority = 20f;
        /// <summary>그림자 진하기 — 툰 그림자색이 너무 짙게 끊기지 않게 조금 옅게.</summary>
        public const float ShadowStrength = 0.85f;
        private const float FindFor = 30f;

        public static bool HighFx
        {
            get => PlayerPrefs.GetInt(HighFxKey, 1) != 0;
            set => PlayerPrefs.SetInt(HighFxKey, value ? 1 : 0);
        }

        private readonly CameraController cameraController;
        private KnockbackLateUpdateDriver driver;
        private float startTime;

        private Light sun;
        private LightShadows sunShadows;
        private float sunStrength;
        private UniversalAdditionalCameraData camData;
        private bool camPost, camShadows;
        private GameObject volumeGo;
        private VolumeProfile profile;

        public BrickWallStageLighting(CameraController cameraController = null)
        {
            this.cameraController = cameraController;
        }

        /// <summary>이 판 볼륨(꺼져 있으면 null, 시험용).</summary>
        public Volume Volume { get; private set; }

        /// <summary>손댄 해(시험용).</summary>
        public Light Sun => sun;

        /// <summary>손댄 카메라(시험용).</summary>
        public Camera Camera => camData != null ? camData.GetComponent<Camera>() : null;

        public bool Enabled { get; private set; }

        public void Start()
        {
            startTime = Time.time;
            Enabled = HighFx;
            TryApply();
            if (sun == null || camData == null) driver = KnockbackLateUpdateDriver.Create("BrickWallStageLightingDriver", Retry);
        }

        //  카메라·해가 늦게 생길 수 있어 잠깐 동안 다시 찾는다.
        private void Retry()
        {
            TryApply();
            if ((sun != null && camData != null) || Time.time - startTime > FindFor)
            {
                if (driver != null) BrickWallLook.Kill(driver.gameObject);
                driver = null;
            }
        }

        private void TryApply()
        {
            if (sun == null) ApplySun(FindSun());
            if (camData == null && cameraController != null && cameraController.MainCamera != null) ApplyCamera(cameraController.MainCamera);
            if (Enabled && volumeGo == null) MakeVolume();
        }

        /// <summary>해·카메라를 직접 넣어 켠다(시험용). <paramref name="highFx"/>가 거짓이면 그림자·볼륨이 없다.</summary>
        public void Apply(Camera camera, Light light, bool highFx)
        {
            Enabled = highFx;
            ApplySun(light);
            ApplyCamera(camera);
            if (Enabled && volumeGo == null) MakeVolume();
        }

        private void ApplySun(Light light)
        {
            if (light == null || sun != null) return;
            sun = light;
            sunShadows = light.shadows;
            sunStrength = light.shadowStrength;
            if (Enabled)
            {
                if (light.shadows == LightShadows.None) light.shadows = LightShadows.Soft;
                light.shadowStrength = ShadowStrength;
            }
            else
            {
                light.shadows = LightShadows.None;
            }
        }

        private void ApplyCamera(Camera camera)
        {
            if (camera == null || camData != null) return;
            camData = camera.GetUniversalAdditionalCameraData();
            if (camData == null) return;
            camPost = camData.renderPostProcessing;
            camShadows = camData.renderShadows;
            camData.renderShadows = Enabled;
            if (Enabled) camData.renderPostProcessing = true;
        }

        private void MakeVolume()
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "BrickWallStage";
            profile.hideFlags = HideFlags.DontSave;
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(BloomThreshold);
            bloom.intensity.Override(BloomIntensity);
            bloom.scatter.Override(BloomScatter);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(VignetteIntensity);
            vignette.smoothness.Override(VignetteSmoothness);
            volumeGo = new GameObject("BrickWallStageVolume");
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
            if (driver != null) BrickWallLook.Kill(driver.gameObject);
            driver = null;
            if (sun != null)
            {
                sun.shadows = sunShadows;
                sun.shadowStrength = sunStrength;
            }
            sun = null;
            if (camData != null)
            {
                camData.renderPostProcessing = camPost;
                camData.renderShadows = camShadows;
            }
            camData = null;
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
