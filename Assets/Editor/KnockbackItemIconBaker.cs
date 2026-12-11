using System.IO;
using UnityEditor;
using UnityEngine;

namespace LOP.EditorTools
{
    /// <summary>
    /// 넉백 바닥 아이템 프리팹 여섯 개를 같은 각도·조명으로 찍어 HUD 아이콘(투명 배경 256 px)으로 굽는다.
    /// 맵에서 멀리 떨어진 빈 자리(5 km 아래)에 모델 하나를 두고 찍는다 — URP는 미리보기 씬을 그리지 않고, 남는 레이어는 렌더러가 걸러 낸다.
    /// </summary>
    public static class KnockbackItemIconBaker
    {
        private const int Size = 256;
        private const float PitchDegrees = 25f;
        private const float FieldOfView = 30f;
        private const float Margin = 1.15f;
        private static readonly Vector3 Away = new Vector3(0f, -5000f, 0f);

        private static readonly KnockbackItemKind[] Kinds =
        {
            KnockbackItemKind.Speed, KnockbackItemKind.Range, KnockbackItemKind.Ammo,
            KnockbackItemKind.Bomb, KnockbackItemKind.Spread, KnockbackItemKind.Shield,
        };

        [MenuItem("LOP/Knockback/Bake Item Icons")]
        public static void Bake()
        {
            Directory.CreateDirectory(UI.KnockbackItemIcon.IconFolder);
            GameObject lightGo = null, camGo = null;
            //  다중 표본(MSAA)을 켜면 ReadPixels가 빈 그림을 읽는다 — 끈다.
            var rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32);
            try
            {
                lightGo = new GameObject("IconBakeLight");
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.2f;
                light.shadows = LightShadows.None;
                lightGo.transform.rotation = Quaternion.Euler(45f, -30f, 0f);

                //  숨김 플래그를 달면 URP가 이 카메라를 그리지 않는다 — 대신 끝나면 바로 지운다.
                camGo = new GameObject("IconBakeCamera");
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                cam.fieldOfView = FieldOfView;
                cam.targetTexture = rt;
                cam.nearClipPlane = 0.01f;
                cam.farClipPlane = 100f;

                foreach (var kind in Kinds)
                {
                    string path = UI.KnockbackItemIcon.IconPathOf(kind);
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(KnockbackItemModelLibrary.AddressOf(kind));
                    if (prefab == null)
                    {
                        Debug.LogError($"[KnockbackItemIconBaker] 프리팹 없음: {KnockbackItemModelLibrary.AddressOf(kind)}");
                        continue;
                    }
                    var model = Object.Instantiate(prefab, Away, Quaternion.identity);
                    var bounds = BoundsOf(model);
                    float radius = bounds.extents.magnitude * Margin;
                    float distance = radius / Mathf.Sin(FieldOfView * 0.5f * Mathf.Deg2Rad);
                    var dir = Quaternion.Euler(PitchDegrees, 0f, 0f) * Vector3.forward;
                    cam.transform.position = bounds.center - dir * distance;
                    cam.transform.rotation = Quaternion.LookRotation(dir);
                    cam.Render();

                    var previous = RenderTexture.active;
                    RenderTexture.active = rt;
                    var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
                    tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                    tex.Apply();
                    RenderTexture.active = previous;
                    File.WriteAllBytes(path, tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                    Object.DestroyImmediate(model);
                    Debug.Log($"[KnockbackItemIconBaker] {path}");
                }
            }
            finally
            {
                rt.Release();
                Object.DestroyImmediate(rt);
                if (lightGo != null) Object.DestroyImmediate(lightGo);
                if (camGo != null) Object.DestroyImmediate(camGo);
            }
            AssetDatabase.Refresh();
            foreach (var kind in Kinds)
            {
                if (AssetImporter.GetAtPath(UI.KnockbackItemIcon.IconPathOf(kind)) is TextureImporter importer)
                {
                    importer.alphaIsTransparency = true;
                    importer.mipmapEnabled = false;
                    importer.SaveAndReimport();
                }
            }
        }

        private static Bounds BoundsOf(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }
    }
}
