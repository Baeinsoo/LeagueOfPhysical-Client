using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>둥근 새 탈것 프리팹(노랑·파랑): 날개는 뼈, 안장 없음, 부위마다 정해진 재질(spec 2026-12-17 §3.2).</summary>
    public class RoundMountPrefabTests
    {
        private const string Dir = "Assets/Art/Mounts/WingBird/";
        private const string MatDir = Dir + "Materials/";

        private static GameObject Load(string color) => AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "WingBird" + color + ".prefab");

        private static Transform Find(GameObject root, string name, bool bone)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name && (t.GetComponent<Renderer>() == null) == bone) return t;
            }
            return null;
        }

        private static string MatName(Renderer r, int slot = 0) => r.sharedMaterials.Length > slot && r.sharedMaterials[slot] != null ? r.sharedMaterials[slot].name : null;

        [TestCase("Yellow")]
        [TestCase("Blue")]
        public void 날개_뼈를_자식_전체에서_찾는다(string color)
        {
            var root = Load(color);
            Assert.IsNotNull(root);
            Assert.IsNotNull(Find(root, "WingL", bone: true));
            Assert.IsNotNull(Find(root, "WingR", bone: true));
        }

        [TestCase("Yellow")]
        [TestCase("Blue")]
        public void 안장이_없다(string color)
        {
            var root = Load(color);
            Assert.IsNull(Find(root, "Saddle", bone: true));
            Assert.IsNull(Find(root, "Saddle", bone: false));
            Assert.IsNull(Find(root, "SaddlePad", bone: false));
        }

        [TestCase("Yellow")]
        [TestCase("Blue")]
        public void 부위마다_재질이_붙는다(string color)
        {
            var root = Load(color);
            var body = Find(root, "Body", bone: false).GetComponent<Renderer>();
            Assert.AreEqual("WingBird" + color + "_Body", MatName(body, 0));
            Assert.AreEqual("WingBird" + color + "_Belly", MatName(body, 1));
            Assert.AreEqual("WingBird" + color + "_Wing", MatName(Find(root, "WingL", bone: false).GetComponent<Renderer>()));
            Assert.AreEqual("WingBird" + color + "_Wing", MatName(Find(root, "Plume", bone: false).GetComponent<Renderer>()));
            Assert.AreEqual("WingBird_Beak", MatName(Find(root, "Beak", bone: false).GetComponent<Renderer>()));
            Assert.AreEqual("WingBird_Beak", MatName(Find(root, "FootL", bone: false).GetComponent<Renderer>()));
            Assert.AreEqual("WingBird_Eye", MatName(Find(root, "EyeWhiteL", bone: false).GetComponent<Renderer>()));
            Assert.AreEqual("WingBird_Pupil", MatName(Find(root, "PupilR", bone: false).GetComponent<Renderer>()));
            Assert.AreEqual("WingBird_Cheek", MatName(Find(root, "CheekL", bone: false).GetComponent<Renderer>()));
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var m in r.sharedMaterials) Assert.IsNotNull(m, r.name + " 재질 없음");
            }
        }
    }
}
