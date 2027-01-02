using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>이긴 동작 — "Happy" 신호를 받으면 한 바퀴 돌고 팔을 편다.</summary>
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
            Assert.AreEqual(360f, Mathf.Abs(Turned(Clip("HappyTwirl"))), 15f);
        }

        [Test]
        public void 이긴_동작은_다음_환호가_오기_전에_끝난다()
        {
            Assert.Less(Clip("HappyTwirl").length + 0.2f, LOP.LobbyPlayer.CelebrateEverySeconds);
        }

        [Test]
        public void 이긴_동작은_제자리에서_하고_발이_바닥을_뚫지_않는다()
        {
            var clip = Clip("HappyTwirl");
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
            foreach (var curve in AnimationUtility.GetCurveBindings(Clip("HappyTwirl")))
                Assert.AreEqual(typeof(Animator), curve.type, curve.path + "/" + curve.propertyName);
        }

        //  한 바퀴를 다 돈 몸을 서기로 섞을 때 거꾸로 되감기거나 뒤집히면 안 된다.
        [Test]
        public void 이긴_동작이_끝나면_앞을_본_채로_서_있는_동작으로_돌아간다()
        {
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Rebind();
            animator.Update(0f);
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            var rest = Quaternion.Inverse(hips.rotation);
            animator.SetTrigger("Happy");
            for (float t = 0f; t < 1.2f; t += Step) animator.Update(Step);
            Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("HappyTwirl"));
            for (float t = 1.2f; t < 3f; t += Step)
            {
                animator.Update(Step);
                Assert.Less(Vector3.Angle(hips.rotation * rest * Vector3.forward, Vector3.forward), 35f, $"{t:F2}초");
                Assert.Less(Vector3.Angle(hips.rotation * rest * Vector3.up, Vector3.up), 35f, $"{t:F2}초");
            }
            Assert.IsTrue(animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"));
        }

        //  망치를 쥔 브레인 러시는 "Happy" 상태를 이름으로 틀고, 선수 소개는 그 클립을 직접 쓴다.
        [Test]
        public void 이름이_Happy인_상태와_클립은_돌지_않는다()
        {
            var states = ((AnimatorController)animator.runtimeAnimatorController).layers[0].stateMachine.states;
            var happy = states.Select(s => s.state).Single(s => s.name == "Happy");
            Assert.AreEqual(Anim + "Happy.anim", AssetDatabase.GetAssetPath(happy.motion));
            Assert.Less(Mathf.Abs(Turned((AnimationClip)happy.motion)), 30f);
            Assert.AreEqual("Idle", happy.transitions.Single().destinationState.name);
        }
    }
}
