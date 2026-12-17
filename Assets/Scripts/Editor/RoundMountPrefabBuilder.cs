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

        // 부위 메시 이름으로 재질을 고른다. 노랑·파랑은 몸·배·날개만 다르다.
        private static void Dress(Renderer r, string color)
        {
            string n = r.gameObject.name;
            if (n == "Body")
            {
                r.sharedMaterials = new[] { Mat("WingBird" + color + "_Body"), Mat("WingBird" + color + "_Belly") };
                return;
            }
            string mat =
                n == "Plume" || n == "Tuft" || n.StartsWith("Wing") ? "WingBird" + color + "_Wing" :
                n.StartsWith("Beak") || n.StartsWith("Foot") ? "WingBird_Beak" :
                n.StartsWith("EyeWhite") || n.StartsWith("Shine") ? "WingBird_Eye" :
                n.StartsWith("Pupil") || n.StartsWith("Brow") ? "WingBird_Pupil" :
                n.StartsWith("Cheek") ? "WingBird_Cheek" :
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
