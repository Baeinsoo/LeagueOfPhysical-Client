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
            Assert.AreEqual("WingBird_Eye", MatName(Find(root, "FaceNormal_EyeWhiteL", bone: false).GetComponent<Renderer>()));
            Assert.AreEqual("WingBird_Pupil", MatName(Find(root, "FaceNormal_PupilR", bone: false).GetComponent<Renderer>()));
            Assert.AreEqual("WingBird_Cheek", MatName(Find(root, "FaceNormal_CheekL", bone: false).GetComponent<Renderer>()));
            Assert.AreEqual("WingBird_Tongue", MatName(Find(root, "FaceDizzy_TongueC", bone: false).GetComponent<Renderer>()));
            Assert.AreEqual("WingBird_Mouth", MatName(Find(root, "FaceBoost_MouthC", bone: false).GetComponent<Renderer>()));
            Assert.AreEqual("WingBird_Sweat", MatName(Find(root, "FacePanic_SweatC", bone: false).GetComponent<Renderer>()));
            Assert.AreEqual("WingBird_Pupil", MatName(Find(root, "FaceDizzy_LidR", bone: false).GetComponent<Renderer>()));
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var m in r.sharedMaterials) Assert.IsNotNull(m, r.name + " 재질 없음");
            }
        }
    
        public static readonly string[] Faces = { "Normal", "Blink", "Strain", "Panic", "Focus", "Boost", "Shock", "Dizzy" };

        //  표정 8벌이 다 있다(spec 2026-12-18 §3) — 게임이 표정 이름으로 묶음을 찾는다.
        [TestCase("Yellow")]
        [TestCase("Blue")]
        public void 표정_8벌이_다_있다(string color)
        {
            var root = Load(color);
            foreach (var face in Faces)
            {
                int n = 0;
                foreach (var r in root.GetComponentsInChildren<Renderer>(true)) if (r.name.StartsWith("Face" + face + "_")) n++;
                Assert.Greater(n, 0, face + " 표정 부품이 없다");
            }
        }

        //  게임 밖(로비·미리보기)에서도 평상시 얼굴 — 평상시 묶음만 켜 둔다.
        [TestCase("Yellow")]
        [TestCase("Blue")]
        public void 기본은_평상시_얼굴만_켜져_있다(string color)
        {
            var root = Load(color);
            int normal = 0;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.StartsWith("Face") == false) continue;
                bool isNormal = r.name.StartsWith("FaceNormal_");
                Assert.AreEqual(isNormal, r.gameObject.activeSelf, r.name);
                if (isNormal) normal++;
            }
            Assert.Greater(normal, 0);
        }
    
        //  혀는 아래 부리를 벌릴 때 같이 내려가야 한다 — 머리 뼈에 붙으면 부리와 떨어져 떠 보인다.
        [TestCase("Yellow")]
        [TestCase("Blue")]
        public void 혀는_아래_부리_뼈에_붙는다(string color)
        {
            var tongue = Find(Load(color), "FaceDizzy_TongueC", bone: false).GetComponent<SkinnedMeshRenderer>();
            var w = tongue.sharedMesh.boneWeights[0];
            Assert.AreEqual("BeakLower", tongue.bones[w.boneIndex0].name);
        }
    }
}
