using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.TestTools;

namespace LOP.Tests
{
    public class SkydiveChibiParamsTests
    {
        private const string ControllerPath = "Assets/Characters/Chibi/ChibiArcher.controller";
        private GameObject go;

        [TearDown]
        public void TearDown()
        {
            if (go != null) Object.DestroyImmediate(go);
        }

        private Animator AnimatorWith(RuntimeAnimatorController controller)
        {
            go = new GameObject("chibi-params");
            var animator = go.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.Rebind();
            return animator;
        }

        //  옛 원격 에셋의 치비엔 새 파라미터가 없다 — 없는 이름을 부르면 경고가 매 프레임 쌓인다.
        [Test]
        public void 있는_파라미터만_쓴다()
        {
            var old = new AnimatorController();
            old.AddLayer("Base");
            old.AddParameter("Falling", AnimatorControllerParameterType.Bool);
            var animator = AnimatorWith(old);

            SkydiveChibiView.ApplyPose(animator, new HashSet<string> { "Falling" },
                SkydiveGliderRules.For(SkydiveMotionState.Skydiving, true, 0.4f), 0.016f);

            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void 패러세일이면_Gliding이_켜진다()
        {
            var animator = AnimatorWith(AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath));
            var names = new HashSet<string>();
            foreach (var p in animator.parameters) names.Add(p.name);

            SkydiveChibiView.ApplyPose(animator, names, SkydiveGliderRules.For(SkydiveMotionState.Skydiving, true, 0.4f), 0.016f);

            Assert.IsTrue(animator.GetBool(SkydiveGliderRules.SkydivingParam));
            Assert.IsTrue(animator.GetBool(SkydiveGliderRules.GlidingParam));
        }

        [Test]
        public void 걸으면_다시_꺼진다()
        {
            var animator = AnimatorWith(AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath));
            var names = new HashSet<string>();
            foreach (var p in animator.parameters) names.Add(p.name);
            SkydiveChibiView.ApplyPose(animator, names, SkydiveGliderRules.For(SkydiveMotionState.Skydiving, true, 0.4f), 0.016f);

            SkydiveChibiView.ApplyPose(animator, names, SkydiveGliderRules.For(SkydiveMotionState.Walking, true, 0.4f), 0.016f);

            Assert.IsFalse(animator.GetBool(SkydiveGliderRules.SkydivingParam));
            Assert.IsFalse(animator.GetBool(SkydiveGliderRules.GlidingParam));
        }
    }
}
