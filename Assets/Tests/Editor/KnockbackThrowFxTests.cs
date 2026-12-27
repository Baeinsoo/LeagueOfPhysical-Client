using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>쏠 때 몸이 커지던 번쩍임 대신, 쏘는 쪽으로 돌아 오른 주먹을 뻗는다(사용자 12-27).</summary>
    public class KnockbackThrowFxTests
    {
        private GameObject visual;
        private Animator animator;

        [SetUp]
        public void SetUp()
        {
            visual = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Chibi/Chibi.prefab"));
            animator = ChibiRig.AnimatorOf(visual);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(visual);

        private Transform Bone(HumanBodyBones b) => animator.GetBoneTransform(b);

        [TestCase(0f)]
        [TestCase(90f)]
        [TestCase(-90f)]
        [TestCase(180f)]
        public void 오른팔이_쏘는_쪽으로_곧게_뻗는다(float yaw)
        {
            var aim = Quaternion.Euler(0f, yaw, 0f) * visual.transform.forward;
            var pose = new KnockbackThrowPose(animator);

            pose.Apply(yaw, aim, 1f);

            var arm = (Bone(HumanBodyBones.RightHand).position - Bone(HumanBodyBones.RightUpperArm).position).normalized;
            Assert.Greater(Vector3.Dot(arm, aim), 0.99f);
        }

        [Test]
        public void 뒤로_쏘면_몸도_뒤로_돈다()
        {
            Vector3 Across() => (Bone(HumanBodyBones.LeftUpperLeg).position - Bone(HumanBodyBones.RightUpperLeg).position).normalized;
            var before = Across();

            new KnockbackThrowPose(animator).Apply(180f, -visual.transform.forward, 0f);

            Assert.Less(Vector3.Dot(before, Across()), -0.99f);
        }

        [Test]
        public void 애니가_뼈를_안_쓴_프레임에도_쌓이지_않고_끝나면_원래_자세다()
        {
            var bones = new[] { HumanBodyBones.Hips, HumanBodyBones.Chest, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm };
            var rest = System.Array.ConvertAll(bones, b => Bone(b).localRotation);
            var pose = new KnockbackThrowPose(animator);

            pose.Apply(60f, Quaternion.Euler(0f, 60f, 0f) * Vector3.forward, 1f);
            var once = System.Array.ConvertAll(bones, b => Bone(b).localRotation);
            for (int i = 0; i < 5; i++) pose.Apply(60f, Quaternion.Euler(0f, 60f, 0f) * Vector3.forward, 1f);
            for (int i = 0; i < bones.Length; i++)
                Assert.Less(Quaternion.Angle(once[i], Bone(bones[i]).localRotation), 0.1f, bones[i].ToString());

            pose.Apply(0f, Vector3.forward, 0f);
            for (int i = 0; i < bones.Length; i++)
                Assert.Less(Quaternion.Angle(rest[i], Bone(bones[i]).localRotation), 0.1f, bones[i].ToString());
        }

        [Test]
        public void 주먹은_바로_뻗고_다음_발_전에_돌아온다()
        {
            float w = 0f, peak = 0f;
            for (float age = 0f; age < 0.26f; age += 1f / 60f)
            {
                w = KnockbackThrowFxView.NextPunch(w, age, 1f / 60f);
                if (age < 0.06f) peak = Mathf.Max(peak, w);
            }
            Assert.AreEqual(1f, peak, 1e-3f, "0.06초 안에 다 뻗는다");
            Assert.AreEqual(0f, w, 1e-3f, "연사 간격 0.26초 안에 돌아온다");
        }

        private const float Dt = 1f / 60f;

        [Test]
        public void 연사하는_동안은_쏘는_쪽을_계속_본다()
        {
            float yaw = 0f;
            for (float age = 0f; age < 0.26f; age += Dt) yaw = KnockbackThrowFxView.NextYaw(yaw, 120f, age, Dt);
            Assert.AreEqual(120f, yaw, 1e-3f);
            for (float age = 0.26f; age < 0.8f; age += Dt) yaw = KnockbackThrowFxView.NextYaw(yaw, 120f, age, Dt);
            Assert.AreEqual(0f, yaw, 1e-3f, "그만 쏘면 가던 쪽을 다시 본다");
        }

        [Test]
        public void 빙_돌며_쏴도_끝나면_가까운_쪽으로_돌아온다()
        {
            float yaw = 0f;
            for (float body = 0f; body <= 270f; body += 5f) yaw = KnockbackThrowFxView.NextYaw(yaw, Mathf.DeltaAngle(body, 0f), 0f, Dt);
            float swept = 0f;
            for (float age = 1f; age < 2f; age += Dt)
            {
                float next = KnockbackThrowFxView.NextYaw(yaw, 0f, age, Dt);
                swept += Mathf.Abs(Mathf.DeltaAngle(yaw, next));
                yaw = next;
            }
            Assert.AreEqual(0f, yaw, 1e-3f);
            Assert.AreEqual(90f, swept, 1f, "270도가 아니라 90도만 돈다");
        }

        [Test]
        public void 연사_중_반대로_쏴도_한_프레임에_튀지_않는다()
        {
            float first = KnockbackThrowFxView.NextYaw(0f, 180f, 0f, Dt);
            Assert.Greater(Mathf.Abs(first), 30f, "바로 돌기 시작한다");
            Assert.Less(Mathf.Abs(first), 90f);
        }

        [Test]
        public void 쏘자마자_맞아_젖혀진_몸은_돌아도_젖혀진_쪽이_그대로다()
        {
            //  날림 연출(KnockbackFlightFxView)이 Model을 기울여 둔 상태 — 머리가 가는 방향 뒤로 처진다.
            var model = animator.transform;
            model.localRotation = Quaternion.AngleAxis(35f, Vector3.right) * model.localRotation;
            Vector3 Spine() => (Bone(HumanBodyBones.Head).position - Bone(HumanBodyBones.Hips).position).normalized;
            float before = Spine().z;
            Assert.Greater(Mathf.Abs(before), 0.4f, "양성 대조 — 기울어 있다");

            new KnockbackThrowPose(animator).Apply(180f, Vector3.back, 0f);

            Assert.Greater(Spine().z * Mathf.Sign(before), 0.4f);
        }
    }
}
