using LOP.TriGrab.Brick;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>장독 와장창의 뿅망치 — 자루가 손목이 아니라 두 손바닥 사이로 지나간다.</summary>
    public class BrickJarGripTests
    {
        [TestCase(1)]
        [TestCase(-1)]
        public void 두_손바닥이_자루_겉면을_감싼다(int side)
        {
            using var look = new BrickJarLook();
            var stage = new GameObject("stage").transform;
            var visual = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Chibi/Chibi.prefab"));
            var maul = new BrickJarMaul(look, stage, false, false);
            try
            {
                var animator = ChibiRig.AnimatorOf(visual);
                AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Characters/Chibi/Anim/Idle.anim").SampleAnimation(animator.gameObject, 0f);
                var body = new BrickJarBody();
                body.Attach(visual);
                body.Step(new BrickJarBody.Pose { Since = 99f, Side = side, SinceBlast = 99f }, stage);
                maul.Step(new BrickJarMaul.Pose { Dt = 0.02f, Since = 99f, Side = side, Ok = true }, Quaternion.identity, Vector3.forward);
                body.HoldHammer(maul, stage);

                var handle = stage.Find("Handle");
                foreach (var bone in new[] { HumanBodyBones.LeftHand, HumanBodyBones.RightHand })
                {
                    var grip = ChibiHandSpots.Grip(animator.GetBoneTransform(bone));
                    float off = Vector3.Cross(handle.up, grip.position - handle.position).magnitude;
                    Assert.AreEqual(BrickJarMaul.GripRadius, off, 0.02f, bone + " 손바닥이 자루 겉면에서 떨어진 거리");
                    Assert.Greater(Mathf.Abs(Vector3.Dot(grip.up, handle.up)), 0.8f, bone + " 쥔 방향이 자루와 나란하다");
                }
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
