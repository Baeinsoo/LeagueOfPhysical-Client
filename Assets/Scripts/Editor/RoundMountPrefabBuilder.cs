using UnityEditor;
using UnityEngine;

namespace LOP.EditorTools
{
    /// <summary>
    /// 둥근 새 탈것 fbx(Tools/Blender/round_mount.py로 뽑음)에서 노랑·파랑 프리팹을 다시 짓는다.
    /// 주소를 그대로 두고 덮어써서 꾸밈 표·가진 품목은 건드리지 않는다(spec 2026-12-17 §3.2).
    /// </summary>
    public static class RoundMountPrefabBuilder
    {
        private const string Dir = "Assets/Art/Mounts/WingBird/";
        private const string FbxPath = Dir + "WingBird.fbx";
        private const string MatDir = Dir + "Materials/";

        [MenuItem("LOP/Art/둥근 새 탈것 프리팹 다시 짓기")]
        public static void Build()
        {
            EnsureFaceMaterials();
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (fbx == null)
            {
                throw new System.InvalidOperationException("fbx 없음: " + FbxPath);
            }
            foreach (var color in new[] { "Yellow", "Blue" })
            {
                var go = Object.Instantiate(fbx);
                go.name = "WingBird" + color;
                try
                {
                    foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                    {
                        Dress(r, color);
                        //  표정 부품은 평상시 묶음만 켜 둔다 — 게임 밖(로비·미리보기)에서도 평상시 얼굴(spec 2026-12-18 §3).
                        if (r.name.StartsWith(FacePrefix))
                        {
                            r.gameObject.SetActive(r.name.StartsWith(FacePrefix + "Normal_"));
                        }
                    }
                    PrefabUtility.SaveAsPrefabAsset(go, Dir + "WingBird" + color + ".prefab");
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
            AssetDatabase.SaveAssets();
        }

        private const string FacePrefix = "Face";

        //  표정 부품의 새 재질 — 볼 재질을 복제해 색만 바꾼다(없을 때만).
        private static readonly (string Name, Color Color)[] FaceMaterials =
        {
            ("WingBird_Mouth", new Color(0.35f, 0.06f, 0.08f)),
            ("WingBird_Tongue", new Color(1.0f, 0.42f, 0.5f)),
            ("WingBird_Sweat", new Color(0.55f, 0.8f, 1.0f)),
        };

        private static void EnsureFaceMaterials()
        {
            foreach (var (name, color) in FaceMaterials)
            {
                string path = MatDir + name + ".mat";
                if (AssetDatabase.LoadAssetAtPath<Material>(path) != null)
                {
                    continue;
                }
                var m = new Material(Mat("WingBird_Cheek")) { name = name };
                m.SetColor("_BaseColor", color);
                m.color = color;
                AssetDatabase.CreateAsset(m, path);
            }
        }

        // 부위 메시 이름으로 재질을 고른다. 표정 부품(Face<표정>_<부위>)은 접두를 떼고 부위로 고른다.
        private static void Dress(Renderer r, string color)
        {
            string n = r.gameObject.name;
            if (n.StartsWith(FacePrefix) && n.IndexOf('_') > 0)
            {
                n = n.Substring(n.IndexOf('_') + 1);
            }
            if (n == "Body")
            {
                r.sharedMaterials = new[] { Mat("WingBird" + color + "_Body"), Mat("WingBird" + color + "_Belly") };
                return;
            }
            string mat =
                n == "Plume" || n == "Tuft" || n.StartsWith("Wing") ? "WingBird" + color + "_Wing" :
                n.StartsWith("Beak") || n.StartsWith("Foot") ? "WingBird_Beak" :
                n.StartsWith("EyeWhite") || n.StartsWith("Shine") ? "WingBird_Eye" :
                n.StartsWith("Pupil") || n.StartsWith("Brow") || n.StartsWith("Lid") ? "WingBird_Pupil" :
                n.StartsWith("Cheek") ? "WingBird_Cheek" :
                n.StartsWith("Mouth") ? "WingBird_Mouth" :
                n.StartsWith("Tongue") ? "WingBird_Tongue" :
                n.StartsWith("Sweat") ? "WingBird_Sweat" :
                null;
            if (mat == null)
            {
                throw new System.InvalidOperationException("재질 규칙이 없는 부위: " + n);
            }
            r.sharedMaterial = Mat(mat);
        }

        private static Material Mat(string name)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(MatDir + name + ".mat");
            if (m == null)
            {
                throw new System.InvalidOperationException("재질 없음: " + name);
            }
            return m;
        }
    }
}
