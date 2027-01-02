using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>이긴 동작 — 한 바퀴 돌고 팔을 편다. 망치를 쥔 브레인 러시만 안 도는 동작을 따로 쓴다.</summary>
    public class ChibiWinMotionTests
    {
        private const string Anim = "Assets/Characters/Chibi/Anim/";
        private const float Step = 1f / 60f;

        private GameObject go;
        private Animator animator;

        [SetUp]
        public void SetUp()
        {
            go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Chibi/Chibi.prefab"));
            animator = ChibiRig.AnimatorOf(go);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(go);

        private static AnimationClip Clip(string name) => AssetDatabase.LoadAssetAtPath<AnimationClip>(Anim + name + ".anim");

        //  골반이 보는 쪽이 처음부터 끝까지 모두 얼마나 돌았나(도).
        private float Turned(AnimationClip clip)
        {
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            var rest = Quaternion.identity;
            float total = 0f, last = 0f;
            for (float t = 0f; t <= clip.length; t += Step)
            {
                clip.SampleAnimation(animator.gameObject, t);
                if (t == 0f) rest = Quaternion.Inverse(hips.rotation);
                var ahead = hips.rotation * rest * Vector3.forward;
                float yaw = Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg;
                total += Mathf.DeltaAngle(last, yaw);
                last = yaw;
            }
            return total;
        }

        [Test]
        public void 이긴_동작은_한_바퀴_돌아_다시_앞을_본다()
        {
            Assert.AreEqual(360f, Mathf.Abs(Turned(Clip("Happy"))), 15f);
        }

        [Test]
        public void 이긴_동작은_다음_환호가_오기_전에_끝난다()
        {
            Assert.Less(Clip("Happy").length + 0.2f, LOP.LobbyPlayer.CelebrateEverySeconds);
        }

        [Test]
        public void 이긴_동작은_제자리에서_하고_발이_바닥을_뚫지_않는다()
        {
            var clip = Clip("Happy");
            var feet = new[] { HumanBodyBones.LeftToes, HumanBodyBones.RightToes }.Select(animator.GetBoneTransform).ToArray();
            clip.SampleAnimation(animator.gameObject, 0f);
            float ground = feet.Min(f => f.position.y);
            var start = animator.GetBoneTransform(HumanBodyBones.Hips).position;
            for (float t = 0f; t <= clip.length; t += Step)
            {
                clip.SampleAnimation(animator.gameObject, t);
                var moved = animator.GetBoneTransform(HumanBodyBones.Hips).position - start;
                Assert.Less(new Vector2(moved.x, moved.z).magnitude, 0.15f, $"{t:F2}초");
                Assert.Greater(feet.Min(f => f.position.y), ground - 0.03f, $"{t:F2}초");
            }
        }

        //  뼈대 크기 곡선은 이 몸에서 무시된다 — 들어 있으면 "눌리는 맛이 있다"고 착각하게 된다.
        [Test]
        public void 이긴_동작은_사람형_근육_값만_담는다()
        {
            foreach (var curve in AnimationUtility.GetCurveBindings(Clip("Happy")))
                Assert.AreEqual(typeof(Animator), curve.type, curve.path + "/" + curve.propertyName);
        }

        [Test]
        public void 이긴_동작이_끝나면_서_있는_동작으로_돌아간다()
        {
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Rebind();
            animator.Update(0f);
            animator.SetTrigger("Happy");
            for (float t = 0f; t < 1f; t += Step) animator.Update(Step);
            Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("Happy"));
            for (float t = 0f; t < 2f; t += Step) animator.Update(Step);
            Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"));
        }

        //  두 손이 망치에 붙어 있어 몸이 돌면 팔이 꼬인다.
        [Test]
        public void 망치를_쥔_이긴_동작은_돌지_않는다()
        {
            var states = ((AnimatorController)animator.runtimeAnimatorController).layers[0].stateMachine.states;
            var hop = states.Select(s => s.state).SingleOrDefault(s => s.name == BrickJarBody.CheerState);
            Assert.IsNotNull(hop);
            Assert.AreEqual(Anim + "HappyHop.anim", AssetDatabase.GetAssetPath(hop.motion));
            Assert.Less(Mathf.Abs(Turned((AnimationClip)hop.motion)), 30f);
            Assert.AreEqual("Idle", hop.transitions.Single().destinationState.name);
        }
    }
}
