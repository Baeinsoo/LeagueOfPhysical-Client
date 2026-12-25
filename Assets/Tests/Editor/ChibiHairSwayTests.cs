using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>머리카락 끝이 머리를 조금 늦게 따라온다.</summary>
    public class ChibiHairSwayTests
    {
        private const float Dt = 1f / 60f;
        private GameObject body;
        private ChibiHairSway sway;
        private Transform tuft;
        private Quaternion rest;

        [SetUp]
        public void SetUp()
        {
            body = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Chibi/Chibi.prefab"));
            ChibiDresser.Dress(body, null, null, null, null);
            sway = body.GetComponent<ChibiHairSway>();
            tuft = ChibiRig.AnimatorOf(body).GetBoneTransform(HumanBodyBones.Head).Find("HairTop_Boy");
            rest = tuft.localRotation;
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(body);

        private float Bend => Quaternion.Angle(rest, tuft.localRotation);

        [Test]
        public void 입히면_하나만_붙고_두_번_입혀도_하나다()
        {
            ChibiDresser.Dress(body, null, null, null, null);
            Assert.AreEqual(1, body.GetComponents<ChibiHairSway>().Length);
        }

        [Test]
        public void 가만히_있으면_휘지_않는다()
        {
            for (int i = 0; i < 60; i++) sway.Tick(Dt);
            Assert.Less(Bend, 0.5f);
        }

        [Test]
        public void 달리기_시작하면_휘고_멈추면_돌아온다()
        {
            sway.Tick(Dt);
            float most = 0f;
            for (int i = 0; i < 20; i++)
            {
                body.transform.position += Vector3.forward * (5f * Dt);
                sway.Tick(Dt);
                most = Mathf.Max(most, Bend);
            }
            Assert.That(most, Is.InRange(5f, 27f));
            for (int i = 0; i < 180; i++) sway.Tick(Dt);
            Assert.Less(Bend, 1f);
        }

        //  부활·순간 이동에서 머리카락이 채찍처럼 튀지 않는다.
        [Test]
        public void 순간_이동하면_바로_제자리다()
        {
            for (int i = 0; i < 5; i++) sway.Tick(Dt);
            body.transform.position += new Vector3(30f, 0f, 0f);
            sway.Tick(Dt);
            Assert.Less(Bend, 0.5f);
        }

        //  프레임이 뚝 끊겨도(1초) 값이 터지지 않는다.
        [Test]
        public void 긴_프레임에도_한계_안이다()
        {
            sway.Tick(Dt);
            body.transform.position += Vector3.forward * 1.5f;
            sway.Tick(1f);
            Assert.That(Bend, Is.InRange(0f, 27f));
            Assert.IsFalse(float.IsNaN(tuft.localRotation.x));
        }
    }
}
