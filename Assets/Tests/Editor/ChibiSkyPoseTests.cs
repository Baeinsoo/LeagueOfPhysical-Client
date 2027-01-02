using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>치비 공용 컨트롤러에 더한 스카이다이브 자세(낙하·다이브·패러세일). 기존 상태는 그대로여야 한다.</summary>
    public class ChibiSkyPoseTests
    {
        private const string ControllerPath = "Assets/Characters/Chibi/ChibiArcher.controller";
        private const string PrefabPath = "Assets/Characters/Chibi/Chibi.prefab";
        private const string AnimDir = "Assets/Characters/Chibi/Anim/";

        private static AnimatorController Controller() => AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);

        private static AnimatorState State(string name)
            => Controller().layers[0].stateMachine.states.Select(s => s.state).FirstOrDefault(s => s.name == name);

        private static AnimatorStateTransition To(AnimatorState from, string to)
            => from.transitions.FirstOrDefault(t => t.destinationState != null && t.destinationState.name == to);

        [Test]
        public void 새_파라미터_셋이_있다()
        {
            var ps = Controller().parameters;
            Assert.AreEqual(AnimatorControllerParameterType.Bool, ps.Single(p => p.name == SkydiveGliderRules.SkydivingParam).type);
            Assert.AreEqual(AnimatorControllerParameterType.Bool, ps.Single(p => p.name == SkydiveGliderRules.GlidingParam).type);
            Assert.AreEqual(AnimatorControllerParameterType.Float, ps.Single(p => p.name == SkydiveGliderRules.DiveAxisParam).type);
        }

        [Test]
        public void 기존_상태와_파라미터는_그대로다()
        {
            var names = Controller().layers[0].stateMachine.states.Select(s => s.state.name).OrderBy(n => n).ToArray();
            CollectionAssert.AreEqual(new[] { "Fall", "Glide", "Happy", "HappyTwirl", "Idle", "Run", "Sad", "SkyPose" }, names);
            var ps = Controller().parameters.Select(p => p.name).ToArray();
            foreach (var old in new[] { "Run", "Hit", "Happy", "Sad", "Falling", LOP.KnockbackRunFxView.RunSpeedParameter })
            {
                CollectionAssert.Contains(ps, old);
            }
            foreach (var from in new[] { "Idle", "Run" })
            {
                var t = To(State(from), "Fall");
                Assert.IsNotNull(t, from + "→Fall");
                Assert.AreEqual("Falling", t.conditions.Single().parameter);
            }
            Assert.IsNotNull(To(State("Fall"), "Idle"), "Fall→Idle");
        }

        [Test]
        public void SkyPose는_DiveAxis로_섞는_블렌드다()
        {
            var tree = State("SkyPose").motion as BlendTree;
            Assert.IsNotNull(tree);
            Assert.AreEqual(SkydiveGliderRules.DiveAxisParam, tree.blendParameter);
            Assert.AreEqual(2, tree.children.Length);
            Assert.AreEqual(0f, tree.children[0].threshold);
            Assert.AreEqual("SkySpread", tree.children[0].motion.name);
            Assert.AreEqual(1f, tree.children[1].threshold);
            Assert.AreEqual("SkyDive", tree.children[1].motion.name);
            Assert.AreEqual("SkyGlide", State("Glide").motion.name);
        }

        [Test]
        public void 들어가고_나가는_전이()
        {
            AssertCondition(To(State("Fall"), "SkyPose"), SkydiveGliderRules.SkydivingParam, AnimatorConditionMode.If, 0.15f);
            AssertCondition(To(State("SkyPose"), "Glide"), SkydiveGliderRules.GlidingParam, AnimatorConditionMode.If, 0.2f);
            AssertCondition(To(State("Glide"), "SkyPose"), SkydiveGliderRules.GlidingParam, AnimatorConditionMode.IfNot, 0.15f);
            AssertCondition(To(State("SkyPose"), "Fall"), SkydiveGliderRules.SkydivingParam, AnimatorConditionMode.IfNot, 0.15f);
            AssertCondition(To(State("Glide"), "Fall"), SkydiveGliderRules.SkydivingParam, AnimatorConditionMode.IfNot, 0.15f);
        }

        private static void AssertCondition(AnimatorStateTransition t, string param, AnimatorConditionMode mode, float duration)
        {
            Assert.IsNotNull(t);
            Assert.IsTrue(t.conditions.Any(c => c.parameter == param && c.mode == mode), param + " " + mode);
            Assert.AreEqual(duration, t.duration, 0.001f);
        }

        //  두 손이 손잡이 양 끝을 쥔다 — 글라이더는 이 자리에 붙는다.
        [Test]
        public void 패러세일_두_손이_손잡이를_쥔다()
        {
            Sample("SkyGlide", (left, right, head) =>
            {
                var grip = SkydiveGliderLook.GliderGrip;
                var half = new Vector3(SkydiveGliderLook.GripHalfWidth, 0f, 0f);
                Assert.Less(Vector3.Distance(left, grip - half), 0.04f, "왼손 " + left);
                Assert.Less(Vector3.Distance(right, grip + half), 0.04f, "오른손 " + right);
            });
        }

        //  치비는 손이 머리 위로 못 올라간다 — 손잡이는 가슴 앞, 턱(머리 뼈) 아래, 몸 앞쪽에 있어야 보인다.
        [Test]
        public void 손잡이는_가슴_앞_턱_아래다()
        {
            Sample("SkyGlide", (left, right, head) =>
            {
                Assert.Less(SkydiveGliderLook.GliderGrip.y, head.y - 0.1f);
                Assert.Greater(SkydiveGliderLook.GliderGrip.z, 0.12f);
                Assert.Greater(SkydiveGliderLook.BarHalfLength, 0.48f, "줄이 머리카락 바깥을 지나게");
            });
        }

        [Test]
        public void 세_자세가_서로_다르다()
        {
            Vector3 spread = default, dive = default, glide = default;
            Sample("SkySpread", (l, r, h) => spread = l);
            Sample("SkyDive", (l, r, h) => dive = l);
            Sample("SkyGlide", (l, r, h) => glide = l);
            Assert.Greater(Vector3.Distance(spread, dive), 0.15f);
            Assert.Greater(Vector3.Distance(spread, glide), 0.15f);
            Assert.Greater(Vector3.Distance(dive, glide), 0.15f);
        }

        //  치비를 하나 만들어 클립 0초 자세를 입히고 두 손·머리 자리(치비 뿌리 기준)를 넘긴다.
        internal static void Sample(string clipName, System.Action<Vector3, Vector3, Vector3> check)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var go = Object.Instantiate(prefab);
            try
            {
                var animator = ChibiRig.AnimatorOf(go);
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(AnimDir + clipName + ".anim");
                Assert.IsNotNull(clip, clipName);
                clip.SampleAnimation(animator.gameObject, 0f);
                Vector3 Local(HumanBodyBones b) => go.transform.InverseTransformPoint(animator.GetBoneTransform(b).position);
                check(Local(HumanBodyBones.LeftHand), Local(HumanBodyBones.RightHand), Local(HumanBodyBones.Head));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
