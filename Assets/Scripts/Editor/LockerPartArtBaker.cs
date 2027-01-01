using System.IO;
using LOP.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LOP.EditorTools
{
    /// <summary>
    /// 라커룸 외형 카드에 쓰는 그림을 실제 캐릭터를 찍어 만든다. 얼굴형·눈코입·머리 모양·몸을 더하거나 그림을 바꾸면 다시 돌린다.
    /// </summary>
    public static class LockerPartArtBaker
    {
        private const string PrefabPath = "Assets/Characters/Chibi/Chibi.prefab";
        private const string OutFolder = "Assets/Resources/" + LockerPartArt.Folder;
        private const int Width = 512, Height = 256;
        private static readonly Color Backdrop = new Color32(190, 224, 250, 255);

        [MenuItem("LOP/라커룸 외형 카드 그림 굽기")]
        public static void Bake()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var fitSet = AssetDatabase.LoadAssetAtPath<HeadFitSet>(HeadFitSet.Address);
            Directory.CreateDirectory(OutFolder);

            var scene = EditorSceneManager.NewPreviewScene();
            var target = new RenderTexture(Width, Height, 24) { antiAliasing = 8 };
            try
            {
                var camera = NewObject("camera", scene).AddComponent<Camera>();
                camera.scene = scene;
                camera.fieldOfView = 20f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Backdrop;
                camera.targetTexture = target;

                var light = NewObject("light", scene).AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.2f;
                light.transform.rotation = Quaternion.Euler(40f, 160f, 0f);

                foreach (var renderer in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    string[] name = renderer.name.Split('_');
                    if (name.Length != 2) continue;
                    string asset = name[1];
                    switch (name[0])
                    {
                        case "Head":
                            Shoot(new ChibiParts("Boy", asset, asset, null), new Vector3(0f, 0.97f, 0f), 1.4f, 0f, LockerPartArt.Face, asset);
                            break;
                        case "Hair":
                            Shoot(new ChibiParts("Boy", "Girl", asset, null), new Vector3(0f, 1.1f, 0f), 2.35f, 35f, LockerPartArt.Hair, asset);
                            break;
                        case "Skin":
                            Shoot(new ChibiParts(asset, asset, asset, null), new Vector3(0f, 0.4f, 0f), 2.4f, 15f, LockerPartArt.Body, asset);
                            var style = asset == "Girl" ? ChibiBodyStyle.Girl : ChibiBodyStyle.Boy;
                            Shoot(ChibiBodyStyles.OriginalParts(style), new Vector3(0f, 1.05f, 0f), 2.6f, 15f, LockerPartArt.Character, asset);
                            break;
                    }
                }

                //  윤곽이 가장 잘 보이는 머리 모양을 씌운다.
                foreach (string shape in HeadShapes.Names)
                {
                    Shoot(new ChibiParts("Boy", "Girl", "Boy", null, HeadShapes.Of(shape)), new Vector3(0f, 0.99f, 0f), 1.55f, 0f, LockerPartArt.HeadShape, shape);
                }

                void Shoot(ChibiParts parts, Vector3 center, float distance, float yaw, string kind, string asset)
                {
                    var body = Object.Instantiate(prefab);
                    SceneManager.MoveGameObjectToScene(body, scene);
                    ChibiBodyStyles.Apply(body, parts);
                    ChibiHeadFit.Apply(body, parts.Shape, fitSet);
                    camera.transform.position = center + Quaternion.Euler(3f, yaw, 0f) * Vector3.forward * distance;
                    camera.transform.LookAt(center);
                    camera.Render();
                    Object.DestroyImmediate(body);
                    Save(target, $"{OutFolder}/{LockerPartArt.FileName(kind, asset)}.png");
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
                target.Release();
                Object.DestroyImmediate(target);
            }
            AssetDatabase.Refresh();
        }

        private static GameObject NewObject(string name, Scene scene)
        {
            var created = new GameObject(name);
            SceneManager.MoveGameObjectToScene(created, scene);
            return created;
        }

        private static void Save(RenderTexture source, string path)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = source;
            var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            RenderTexture.active = previous;
            File.WriteAllBytes(path, image.EncodeToPNG());
            Object.DestroyImmediate(image);
        }
    }
}
