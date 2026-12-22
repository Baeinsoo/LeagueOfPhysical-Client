using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LOP.Tests
{
    public class ChibiPrefabTests
    {
        private const string Path = "Assets/Characters/Chibi/Chibi.prefab";

        [Test]
        public void 프리팹은_휴머노이드_애니메이터와_필요한_파라미터를_가진다()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            Assert.IsNotNull(prefab, Path);
            var animator = ChibiRig.AnimatorOf(prefab);
            Assert.IsNotNull(animator);
            Assert.IsTrue(animator.avatar != null && animator.avatar.isHuman);
            var controller = (UnityEditor.Animations.AnimatorController)animator.runtimeAnimatorController;
            CollectionAssert.IsSubsetOf(new[] { "Run", "Hit", "Happy", "Sad" }, controller.parameters.Select(p => p.name).ToArray());
        }

        [Test]
        public void 프리팹에는_커스텀_스크립트가_없다()
        {
            //  서버 파드도 이 프리팹을 로드한다 — 클라 전용 스크립트가 붙어 있으면 서버에서 "missing script"가 된다.
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            Assert.IsNotNull(prefab, Path);
            var custom = prefab.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m != null).ToArray();
            Assert.IsEmpty(custom);
        }

        private static SkinnedMeshRenderer Find(GameObject go, string name) =>
            go.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == name);

        [Test]
        public void 두_캐릭터의_그림이_함께_있고_처음엔_소년만_켜져_있다()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var all = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            CollectionAssert.AreEquivalent(new[] { "Body_Boy", "Hair_Boy", "Goggles_Boy", "Body_Girl", "Hair_Girl" }, all.Select(r => r.name));
            CollectionAssert.AreEquivalent(new[] { "Body_Boy", "Hair_Boy", "Goggles_Boy" }, all.Where(r => r.gameObject.activeSelf).Select(r => r.name));
            Assert.AreSame(Find(prefab, "Body_Boy").sharedMesh, Find(prefab, "Body_Girl").sharedMesh, "몸 메시는 하나를 같이 쓴다");
            Assert.AreSame(Find(prefab, "Body_Boy"), ChibiFace.ModelFaceRenderer(prefab));
        }

        [TestCase("_Boy")]
        [TestCase("_Girl")]
        public void 몸_재질은_색_구역과_표정_그림을_갖고_머리_재질은_얼굴을_그리지_않는다(string suffix)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var body = Find(prefab, "Body" + suffix).sharedMaterials.Single();
            Assert.AreEqual("LOP/ToonCharacter", body.shader.name);
            Assert.AreEqual("Player_Mask" + suffix, body.GetTexture("_RegionMask").name);
            Assert.AreEqual("Player_Face" + suffix, body.GetTexture("_FaceMap").name);
            Assert.AreEqual(1f, body.GetFloat("_UseFace"));
            Assert.AreEqual(ChibiFaceAtlas.CellST(ChibiExpression.Normal), body.GetVector("_FaceMap_ST"));
            Assert.Greater(body.GetFloat("_OutlineWidth"), 0f);

            var hair = Find(prefab, "Hair" + suffix).sharedMaterials.Single();
            Assert.AreEqual("LOP/ToonCharacter", hair.shader.name);
            Assert.AreEqual(1f, hair.GetFloat("_HairAmount"));
            Assert.AreEqual(0f, hair.GetFloat("_UseFace"));
        }

        //  에디터(기본 설정)와 기기·서버 번들(플랫폼 설정)이 같은 크기로 줄여 가져와야 화면에서 본 얼굴 화질이 기기와 같다.
        [TestCase("Boy")]
        [TestCase("Girl")]
        public void 표정_아틀라스는_모든_빌드에서_2048로_같게_들어간다(string who)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath("Assets/Art/Characters/Player/Textures/Player_Face_" + who + ".png");
            Assert.IsNotNull(importer);
            Assert.AreEqual(2048, importer.GetDefaultPlatformTextureSettings().maxTextureSize, "기본(에디터)");
            foreach (var platform in new[] { "Standalone", "Android", "iPhone" })
            {
                var settings = importer.GetPlatformTextureSettings(platform);
                int effective = settings.overridden ? settings.maxTextureSize : importer.GetDefaultPlatformTextureSettings().maxTextureSize;
                Assert.AreEqual(2048, effective, platform);
            }
        }

        //  발은 뿌리 높이(바닥)에 닿고, 키는 옛 몸과 비슷하다(캡슐 1.5 m 안).
        [TestCase("_Boy")]
        [TestCase("_Girl")]
        public void 키는_옛_몸과_비슷하고_발이_바닥에_닿는다(string suffix)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Path));
            try
            {
                Assert.AreEqual(0f, WorldHeights(Find(go, "Body" + suffix)).Min(), 0.01f, "발");
                Assert.That(WorldHeights(Find(go, "Hair" + suffix)).Max(), Is.InRange(1.36f, 1.5f), "정수리");
            }
            finally { Object.DestroyImmediate(go); }
        }

        private static float[] WorldHeights(SkinnedMeshRenderer renderer)
        {
            var baked = new Mesh();
            renderer.BakeMesh(baked, true);
            var heights = baked.vertices.Select(v => renderer.transform.TransformPoint(v).y).ToArray();
            Object.DestroyImmediate(baked);
            return heights;
        }

        [Test]
        public void 머리_뼈에_모자_자리가_정수리에_있다()
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Path));
            try
            {
                var head = ChibiRig.AnimatorOf(go).GetBoneTransform(HumanBodyBones.Head);
                var spot = head.Find(ChibiLookApplier.HatAnchorName);
                Assert.IsNotNull(spot);
                Assert.That(Vector3.Dot(spot.up, Vector3.up), Is.GreaterThan(0.999f), "모자 자리의 위가 세상 위");
                Assert.That(Vector3.Dot(spot.forward, Vector3.forward), Is.GreaterThan(0.999f), "모자 자리의 앞이 몸 앞");
                float top = WorldHeights(Find(go, "Hair_Boy")).Max();
                Assert.That(spot.position.y, Is.InRange(top - 0.15f, top - 0.01f), "정수리 높이(삐죽 솟은 끝은 빼고)");
            }
            finally { Object.DestroyImmediate(go); }
        }

        //  뿌리는 크기 1 — 쓰는 화면(로비 자리·거인·경기)이 뿌리 크기를 정한다. 모델 배율(0.475m → 1.43m)은 자식이 맡는다.
        [Test]
        public void 뿌리는_크기_1이고_모델_자식이_배율과_애니메이터를_가진다()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            Assert.AreEqual(Vector3.one, prefab.transform.localScale);
            Assert.AreEqual(1, prefab.GetComponents<Component>().Length, "뿌리는 Transform뿐");

            var model = prefab.transform.Find("Model");
            Assert.IsNotNull(model, "자식 Model");
            Assert.AreEqual(3f, model.localScale.x, 1e-4f);
            Assert.IsNotNull(model.GetComponent<Animator>());
            Assert.AreSame(model.GetComponent<Animator>(), ChibiRig.AnimatorOf(prefab));
        }

        [Test]
        public void 원격_캐릭터_그룹에_경로로_등록된다()
        {
            var settings = UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.Settings;
            var entry = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(Path));
            Assert.IsNotNull(entry);
            Assert.AreEqual(Path, entry.address);
            Assert.AreEqual("Character", entry.parentGroup.Name);
        }

        [Test]
        public void 떨어지는_동작이_있다()
        {
            //  PolyOne "Jumping Down"은 루프가 아니다 — 빌더가 루프를 켠 복사본(Fall)을 만들어 쓴다(원본은 안 건드림).
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var controller = (UnityEditor.Animations.AnimatorController)ChibiRig.AnimatorOf(prefab).runtimeAnimatorController;
            CollectionAssert.Contains(controller.parameters.Select(p => p.name).ToArray(), "Falling");
            var fall = controller.layers[0].stateMachine.states.Select(s => s.state).FirstOrDefault(s => s.name == "Fall");
            Assert.IsNotNull(fall);
            Assert.AreEqual("Fall", fall.motion.name);
            Assert.IsTrue(fall.motion.isLooping);
        }

        [Test]
        public void 달리기와_대기가_반복된다()
        {
            //  PolyOne Run(0.63초)·Idle은 루프가 꺼져 있어 한 번 돌고 마지막 자세로 멈췄다(스카이다이브 착지 뒤 걷기에서 드러남).
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var controller = (UnityEditor.Animations.AnimatorController)ChibiRig.AnimatorOf(prefab).runtimeAnimatorController;
            foreach (var name in new[] { "Run", "Idle" })
            {
                var state = controller.layers[0].stateMachine.states.Select(s => s.state).FirstOrDefault(s => s.name == name);
                Assert.IsNotNull(state, name);
                Assert.IsTrue(state.motion.isLooping, name + " 클립이 반복되지 않는다");
            }
        }
    }
}
