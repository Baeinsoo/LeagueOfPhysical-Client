using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>고를 수 있는 얼굴형과, 얼굴형의 눈·입 항목을 셰이더 값으로 바꾸는 계산.</summary>
    public class HeadShapesTests
    {
        private GameObject body;
        private HeadFitSet set;

        [SetUp]
        public void Make()
        {
            set = AssetDatabase.LoadAssetAtPath<HeadFitSet>(HeadFitSet.Address);
            body = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Chibi/Chibi.prefab"));
        }

        [TearDown]
        public void Clear() => UnityEngine.Object.DestroyImmediate(body);

        [Test]
        public void 기본_얼굴형은_그림을_그_자리에_둔다()
        {
            var (eyes, mouth) = ChibiFacePlacement.For(default);
            Assert.AreEqual(new Vector3(0f, 0f, 0f), (Vector3)eyes);
            Assert.AreEqual(Vector4.zero, mouth);
            Assert.AreEqual(0.271f, eyes.w, 1e-5f);
            //  값을 안 넣은 재질(모드 밖의 몸)도 같은 그림이다.
            var material = ChibiFace.ModelFaceRenderer(body).sharedMaterial;
            Assert.Less(Vector4.Distance(eyes, material.GetVector("_EyeMove")), 1e-5f);
            Assert.AreEqual(Vector4.zero, material.GetVector("_MouthMove"));
        }

        [Test]
        public void 눈과_입은_어떤_숫자에서도_겹치지_않는다()
        {
            foreach (int eye in new[] { -100, 0, 100 })
            foreach (int eyeUp in new[] { -100, 0, 100 })
            foreach (int mouth in new[] { -100, 0, 100 })
            foreach (int mouthUp in new[] { -100, 0, 100 })
            {
                var (e, m) = ChibiFacePlacement.For(default(HeadShape).With(HeadShapeItem.EyeSize, eye).With(HeadShapeItem.EyeHeight, eyeUp)
                    .With(HeadShapeItem.MouthSize, mouth).With(HeadShapeItem.MouthHeight, mouthUp));
                //  셰이더가 하는 계산을 거꾸로 풀어, 눈의 맨 아래와 입의 맨 위가 그려지는 높이.
                float eyeBottom = (0.278f + 0.4f * e.x + e.z) / (1f + e.x), mouthTop = (0.264f + 0.22f * m.x + m.z) / (1f + m.x);
                Assert.Greater(eyeBottom, e.w, $"{eye} {eyeUp} {mouth} {mouthUp}");
                Assert.Less(mouthTop, e.w, $"{eye} {eyeUp} {mouth} {mouthUp}");
            }
        }

        [Test]
        public void 눈과_입은_항목이_말하는_쪽으로_간다()
        {
            Assert.Less(Eyes(HeadShapeItem.EyeSize, 100).x, 0f, "크게 그리려면 그림을 덜 나아가며 읽는다");
            Assert.Greater(Eyes(HeadShapeItem.EyeGap, 100).y, 0f);
            Assert.Greater(Eyes(HeadShapeItem.EyeHeight, 100).z, 0f);
            Assert.Less(ChibiFacePlacement.For(default(HeadShape).With(HeadShapeItem.MouthSize, 100)).mouth.x, 0f);
            Assert.Greater(ChibiFacePlacement.For(default(HeadShape).With(HeadShapeItem.MouthHeight, 100)).mouth.z, 0f);

            static Vector4 Eyes(HeadShapeItem item, int value) => ChibiFacePlacement.For(default(HeadShape).With(item, value)).eyes;
        }

        [Test]
        public void 눈만_다른_얼굴형은_메시를_새로_만들지_않는다()
        {
            var eyesOnly = default(HeadShape).With(HeadShapeItem.EyeSize, 50);
            Assert.IsFalse(eyesOnly.IsDefault);
            Assert.IsTrue(eyesOnly.CageOnly.IsDefault);
            Assert.IsFalse(ChibiHeadFit.NeedsFit(body, eyesOnly));

            ChibiBodyStyles.Apply(body, ChibiBodyStyle.Girl);
            var face = ChibiFace.ModelFaceRenderer(body);
            var original = face.sharedMesh;
            ChibiHeadFit.Apply(body, eyesOnly, set);
            Assert.AreSame(original, face.sharedMesh);
            Assert.Less(EyeMoveOf(face).x, 0f);
        }

        [Test]
        public void 얼굴형을_되돌리면_눈도_제자리로_온다()
        {
            ChibiBodyStyles.Apply(body, ChibiBodyStyle.Girl);
            ChibiHeadFit.Apply(body, HeadShapes.Of("Pixie"), set);
            var face = ChibiFace.ModelFaceRenderer(body);
            Assert.Less(EyeMoveOf(face).x, 0f);
            ChibiHeadFit.Apply(body, default, set);
            Assert.AreEqual(0f, EyeMoveOf(face).x);
        }

        [Test]
        public void 표정을_바꿔도_눈_자리가_남는다()
        {
            ChibiDresser.ShowBody(body, new ChibiParts("Girl", "Girl", "Girl", null, default(HeadShape).With(HeadShapeItem.EyeSize, 50)));
            var renderer = ChibiFace.ModelFaceRenderer(body);
            var face = body.AddComponent<ChibiFace>();
            face.Build();
            face.SetExpression(ChibiExpression.Cheer);
            Assert.Less(EyeMoveOf(renderer).x, 0f);
        }

        [Test]
        public void 얼굴형마다_이름과_모양이_다르고_모르는_이름은_기본이다()
        {
            CollectionAssert.AllItemsAreUnique(HeadShapes.Names);
            CollectionAssert.AllItemsAreUnique(HeadShapes.Names.Select(HeadShapes.Of));
            Assert.IsTrue(HeadShapes.Of("Default").IsDefault);
            Assert.IsTrue(HeadShapes.Of(null).IsDefault);
            Assert.IsTrue(HeadShapes.Of("없는 것").IsDefault);
        }

        private static Vector4 EyeMoveOf(Renderer r)
        {
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            return block.GetVector("_EyeMove");
        }
    }
}
