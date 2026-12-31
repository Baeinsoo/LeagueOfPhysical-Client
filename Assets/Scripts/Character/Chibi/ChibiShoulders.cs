using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 어깨 보조 뼈(ArmHalf)를 팔이 돈 만큼의 절반만 돌린다. 어깨 살과 소매 뿌리가 이 뼈를 따라가서, 팔을 들어도 꺾이거나 찌그러지지 않고 둥글게 접힌다.
    /// 뼈 등록(휴머노이드)에 없는 뼈라 동작 파일은 이 뼈를 모른다. 팔을 돌리는 코드가 모두 끝난 뒤에 돈다.
    /// </summary>
    [DefaultExecutionOrder(3300)]
    public sealed class ChibiShoulders : MonoBehaviour
    {
        private readonly List<(Transform arm, Transform half, Quaternion rest)> sides = new List<(Transform, Transform, Quaternion)>();

        /// <summary>보조 뼈가 있는 몸이면 붙인다(이미 있으면 그대로).</summary>
        public static void AttachTo(GameObject visual)
        {
            if (visual.GetComponent<ChibiShoulders>() != null) return;
            var animator = ChibiRig.AnimatorOf(visual);
            if (animator == null || !animator.isHuman) return;

            ChibiShoulders shoulders = null;
            foreach (var bone in new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm })
            {
                var arm = animator.GetBoneTransform(bone);
                var half = arm != null ? arm.parent.Find(arm.name + "Half") : null;
                if (half == null) continue;
                if (shoulders == null) shoulders = visual.AddComponent<ChibiShoulders>();
                //  보조 뼈는 동작이 건드리지 않으니, 붙일 때의 방향이 곧 팔의 쉬는 방향이다.
                shoulders.sides.Add((arm, half, half.localRotation));
            }
        }

        private void LateUpdate() => Tick();

        public void Tick()
        {
            foreach (var (arm, half, rest) in sides)
            {
                half.localPosition = arm.localPosition;
                half.localScale = arm.localScale;
                half.localRotation = Quaternion.Slerp(rest, arm.localRotation, 0.5f);
            }
        }
    }
}
