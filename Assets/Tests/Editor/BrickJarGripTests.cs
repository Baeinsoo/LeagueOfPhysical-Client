using System.Linq;
using LOP.TriGrab.Brick;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>장독 와장창의 뿅망치 — 자루가 손목이 아니라 두 손바닥 사이로 지나간다.</summary>
    public class BrickJarGripTests
    {
        private static readonly TestCaseData[] Poses =
        {
            Case("오른쪽에 짚고 쉼", 1), Case("왼쪽에 짚고 쉼", -1),
            Case("오른쪽을 침", 1, since: 0.06f), Case("왼쪽을 침", -1, since: 0.06f),
            Case("완주", 1, done: true), Case("망치 쪽을 쳐다봄", 1, look: 70f), Case("반대쪽을 쳐다봄", 1, look: -70f),
        };

        private static TestCaseData Case(string name, int side, float since = 99f, bool done = false, float look = 0f) =>
            new TestCaseData(side, since, done, look).SetName("{m}(" + name + ")");

        [TestCaseSource(nameof(Poses))]
        public void 두_손바닥이_자루_겉면을_감싼다(int side, float since, bool done, float look)
        {
            Hold(side, since, done, look, (animator, handle) =>
            {
                foreach (var bone in new[] { HumanBodyBones.LeftHand, HumanBodyBones.RightHand })
                {
                    var grip = ChibiHandSpots.Grip(animator.GetBoneTransform(bone));
                    float off = Vector3.Cross(handle.up, grip.position - handle.position).magnitude;
                    Assert.AreEqual(BrickJarMaul.GripRadius, off, 0.025f, bone + " 손바닥이 자루 겉면에서 떨어진 거리");
                    Assert.Greater(Mathf.Abs(Vector3.Dot(grip.up, handle.up)), 0.8f, bone + " 쥔 방향이 자루와 나란하다");
                }
            });
        }

        //  관절 하나에 비틀림이 몰리면 살이 사탕 포장지처럼 조인다(늘어남 시험은 이것을 못 잡는다).
        [TestCaseSource(nameof(Poses))]
        public void 팔꿈치와_손목이_심하게_비틀리지_않는다(int side, float since, bool done, float look)
        {
            Hold(side, since, done, look, (animator, handle) =>
            {
                var skin = animator.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Skin_Boy");
                foreach (var (upper, lower, end) in new[]
                {
                    (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand),
                    (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand),
                })
                {
                    Transform a = animator.GetBoneTransform(upper), f = animator.GetBoneTransform(lower), h = animator.GetBoneTransform(end);
                    var along = (h.position - f.position).normalized;
                    Assert.Less(Mathf.Abs(Twist(skin, a, f, along)), 60f, lower + " 비틀림(도)");
                    Assert.Less(Mathf.Abs(Twist(skin, f, h, along)), 60f, end + " 비틀림(도)");
                }
            });
        }

        private static float Twist(SkinnedMeshRenderer skin, Transform parent, Transform child, Vector3 axis)
        {
            Quaternion Bind(Transform t) => Quaternion.Inverse(skin.sharedMesh.bindposes[System.Array.IndexOf(skin.bones, t)].rotation);
            var untwisted = parent.rotation * Quaternion.Inverse(Bind(parent)) * Bind(child);
            var turn = child.rotation * Quaternion.Inverse(untwisted);
            return Mathf.DeltaAngle(0f, 2f * Mathf.Rad2Deg * Mathf.Atan2(Vector3.Dot(new Vector3(turn.x, turn.y, turn.z), axis), turn.w));
        }

        private static void Hold(int side, float since, bool done, float look, System.Action<Animator, Transform> check)
        {
            using var kit = new BrickJarLook();
            var stage = new GameObject("stage").transform;
            var visual = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Chibi/Chibi.prefab"));
            var maul = new BrickJarMaul(kit, stage, false, false);
            try
            {
                var animator = ChibiRig.AnimatorOf(visual);
                AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Characters/Chibi/Anim/" + (done ? BrickJarBody.CheerState : "Idle") + ".anim")
                    .SampleAnimation(animator.gameObject, done ? 0.6f : 0f);
                var body = new BrickJarBody();
                body.Attach(visual);
                body.Step(new BrickJarBody.Pose { Since = since, Swung = since < 1f, Side = side, SinceBlast = 99f, Done = done, SinceDone = 2f, Look = look }, stage);
                maul.Step(new BrickJarMaul.Pose { Dt = 0.02f, Since = since, Side = side, Ok = true, Done = done, BodyAt = body.At, BodyTurn = body.Turn },
                    Quaternion.identity, Vector3.forward);
                body.HoldHammer(maul, stage);
                check(animator, stage.Find("Handle"));
            }
            finally
            {
                maul.Destroy();
                Object.DestroyImmediate(visual);
                Object.DestroyImmediate(stage.gameObject);
            }
        }
    }
}
