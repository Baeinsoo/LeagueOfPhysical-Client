using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LOP.Tests
{
    public class ChibiDresserTests
    {
        private const string ChibiPath = "Assets/Characters/Chibi/Chibi.prefab";
        private const string FacePath = "Assets/Characters/Chibi/Materials/ChibiFace.mat";

        private static CosmeticCatalog Catalog() =>
            new CosmeticCatalog(TestEconomyTables.Cosmetics, TestEconomyTables.CosmeticSlots, TestEconomyTables.Currencies);

        private static AppearanceCatalog Palette() => new AppearanceCatalog(TestEconomyTables.AppearanceColors, TestEconomyTables.AppearanceParts);

        private static void AssertTop(GameObject go, Color want)
        {
            var block = new MaterialPropertyBlock();
            go.GetComponentInChildren<SkinnedMeshRenderer>().GetPropertyBlock(block);
            //  블록은 색을 선형 공간으로 돌려 담아 소수점 끝자리가 다르다 — 채널별로 비교한다.
            Color got = block.GetColor("_TopColor");
            Assert.AreEqual(want.r, got.r, 1e-3f);
            Assert.AreEqual(want.g, got.g, 1e-3f);
            Assert.AreEqual(want.b, got.b, 1e-3f);
        }


        [Test]
        public void 치비_프리팹은_치비다()
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ChibiPath));
            try { Assert.IsTrue(ChibiDresser.IsChibi(go)); }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void 치비가_아니면_건드리지_않는다()
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Characters/Knight/Knight.prefab"));
            try
            {
                Assert.IsFalse(ChibiDresser.IsChibi(go));
                Assert.IsNull(go.GetComponentInChildren<ChibiFace>(true));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void 얼굴_그림이_든_몸은_판_재질_없이도_얼굴이_붙고_룩_표정이_칸으로_간다()
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ChibiPath));
            try
            {
                var look = new PlayerLook(new System.Collections.Generic.Dictionary<string, string> { ["face"] = "face_dummy_b" }, "테스터", 1);
                ChibiDresser.Dress(go, null, look, Catalog(), Palette());

                var face = go.GetComponent<ChibiFace>();
                Assert.IsNotNull(face, "얼굴 그림이 몸에 있는데 표정을 고를 ChibiFace가 없다");
                Assert.AreEqual(ChibiExpression.Cheer, face.expression);
                var renderer = ChibiFace.ModelFaceRenderer(go);
                Assert.IsNotNull(renderer);
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                Assert.AreEqual(ChibiFaceAtlas.CellST(ChibiExpression.Cheer), block.GetVector("_FaceMap_ST"));
                Assert.IsTrue(go.GetComponentsInChildren<MeshRenderer>(true).All(r => r.name != "FacePlate"));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void 캐릭터를_바꿔_입히면_그림과_표정_렌더러가_함께_바뀐다()
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ChibiPath));
            try
            {
                PlayerLook Look(int style) => new PlayerLook(new System.Collections.Generic.Dictionary<string, string> { ["face"] = "face_dummy_b" },
                    "테스터", 1, new CharacterAppearance(0, 0, style));
                string[] Shown() => go.GetComponentsInChildren<SkinnedMeshRenderer>().Select(r => r.name).ToArray();

                ChibiDresser.Dress(go, null, Look(1), Catalog(), Palette());
                CollectionAssert.AreEquivalent(new[] { "Head_Boy", "Hair_Boy", "Skin_Boy", "Top_Boy", "Bottom_Boy", "Shoes_Boy", "Goggles_Boy" }, Shown());

                ChibiDresser.Dress(go, null, Look(2), Catalog(), Palette());
                CollectionAssert.AreEquivalent(new[] { "Head_Girl", "Hair_Girl", "Skin_Girl", "Top_Girl", "Bottom_Girl", "Shoes_Girl" }, Shown());
                var face = ChibiFace.ModelFaceRenderer(go);
                Assert.AreEqual("Head_Girl", face.name);
                var block = new MaterialPropertyBlock();
                face.GetPropertyBlock(block);
                Assert.AreEqual(ChibiFaceAtlas.CellST(ChibiExpression.Cheer), block.GetVector("_FaceMap_ST"), "바뀐 몸에 표정이 옮겨 가야 한다");

                go.GetComponent<ChibiFace>().SetExpression(ChibiExpression.Dizzy);
                face.GetPropertyBlock(block);
                Assert.AreEqual(ChibiFaceAtlas.CellST(ChibiExpression.Dizzy), block.GetVector("_FaceMap_ST"));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void 입히면_얼굴_판과_저지가_붙고_두_번_입혀도_하나다()
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ChibiPath));
            try
            {
                var faceMat = AssetDatabase.LoadAssetAtPath<Material>(FacePath);
                ChibiDresser.Dress(go, faceMat, null, Catalog(), Palette());
                ChibiDresser.Dress(go, faceMat, null, Catalog(), Palette());
                Assert.AreEqual(1, go.GetComponentsInChildren<ChibiFace>(true).Length);
                AssertTop(go, ChibiLookApplier.ColorsFor(null, Catalog(), Palette()).Top);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void 룩의_모자와_표정이_반영된다()
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ChibiPath));
            try
            {
                var faceMat = AssetDatabase.LoadAssetAtPath<Material>(FacePath);
                var look = new PlayerLook(
                    new System.Collections.Generic.Dictionary<string, string> { ["hat"] = "hat_cube_red", ["face"] = "face_dummy_b" },
                    "테스터", 1);

                ChibiDresser.Dress(go, faceMat, look, Catalog(), Palette());

                var head = ChibiRig.AnimatorOf(go).GetBoneTransform(HumanBodyBones.Head);
                Assert.IsNotNull(head.Find("Look_hat"));
                Assert.AreEqual(ChibiExpression.Cheer, go.GetComponent<ChibiFace>().expression);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void 룩_없이_다시_입히면_모자_표정_색이_기본으로_돌아간다()
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ChibiPath));
            try
            {
                var faceMat = AssetDatabase.LoadAssetAtPath<Material>(FacePath);
                var look = new PlayerLook(
                    new System.Collections.Generic.Dictionary<string, string> { ["hat"] = "hat_cube_red", ["face"] = "face_dummy_b", ["top"] = "top_tint_gold" },
                    "테스터", 1);

                ChibiDresser.Dress(go, faceMat, look, Catalog(), Palette());
                var head = ChibiRig.AnimatorOf(go).GetBoneTransform(HumanBodyBones.Head);
                Assert.IsNotNull(head.Find("Look_hat"), "전제: 룩으로 먼저 모자가 붙어 있어야 한다");

                ChibiDresser.Dress(go, faceMat, null, Catalog(), Palette());

                Assert.AreEqual(ChibiExpression.Normal, go.GetComponent<ChibiFace>().expression);
                Assert.IsNull(head.Find("Look_hat"));
                AssertTop(go, ChibiLookApplier.ColorsFor(null, Catalog(), Palette()).Top);
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
