using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 던지는 자세: 애니메이터가 잡은 자세 위에 몸을 쏘는 쪽으로 돌리고 오른팔을 곧게 뻗는다.
    /// 뿌리·Model·척추는 다른 연출(보간기, 날림, 달리기 숙임)이 쓰므로 골반·가슴·오른팔만 만진다.
    /// </summary>
    public sealed class KnockbackThrowPose
    {
        /// <summary>오른 어깨가 앞으로 나가도록 가슴을 왼쪽으로 튼다.</summary>
        public const float ChestTwistDegrees = 30f;

        //  화면 밖이면 애니메이터가 뼈를 안 써서 지난번 돌린 자세가 남는다 — 그 전 자세를 기억했다가 거기서 다시 시작한다.
        private sealed class Bone
        {
            public readonly Transform Transform;
            private Quaternion written;
            private Quaternion pose;
            private bool touched;

            public Bone(Transform transform) => Transform = transform;

            public void Begin()
            {
                if (Transform == null) return;
                pose = touched ? KnockbackRunFxView.SpineBase(Transform.localRotation, written, pose) : Transform.localRotation;
                Transform.localRotation = pose;
            }

            public void End(bool active)
            {
                if (Transform == null) return;
                written = Transform.localRotation;
                touched = active;
            }
        }

        private readonly Bone hips;
        private readonly Bone chest;
        private readonly Bone upperArm;
        private readonly Bone lowerArm;
        private readonly Bone[] bones;
        private readonly Transform hand;
        private readonly Transform model;

        public KnockbackThrowPose(Animator animator)
        {
            Transform Find(HumanBodyBones b) => animator != null && animator.isHuman ? animator.GetBoneTransform(b) : null;
            hips = new Bone(Find(HumanBodyBones.Hips));
            chest = new Bone(Find(HumanBodyBones.Chest));
            upperArm = new Bone(Find(HumanBodyBones.RightUpperArm));
            lowerArm = new Bone(Find(HumanBodyBones.RightLowerArm));
            model = animator != null ? animator.transform : null;
            hand = Find(HumanBodyBones.RightHand);
            bones = new[] { hips, chest, upperArm, lowerArm };
        }

        /// <param name="bodyYaw">몸을 옆으로 돌릴 각도(몸이 보는 쪽 기준).</param>
        /// <param name="punch">팔을 뻗은 정도 0~1. 각도와 둘 다 0이면 애니메이터 자세로 되돌린다.</param>
        public void Apply(float bodyYaw, Vector3 aim, float punch)
        {
            foreach (var b in bones) b.Begin();
            //  맞아서 젖혀진 Model은 위쪽도 기울어 있다. 세상의 위쪽으로 돌리면 젖혀진 방향까지 함께 돌아 거꾸로 눕는다.
            var up = model != null ? model.up : Vector3.up;
            Yaw(hips.Transform, bodyYaw, up);
            Yaw(chest.Transform, -ChestTwistDegrees * punch, up);
            Point(upperArm.Transform, lowerArm.Transform, aim, punch);
            Point(lowerArm.Transform, hand, aim, punch);
            bool active = bodyYaw != 0f || punch > 0f;
            foreach (var b in bones) b.End(active);
        }

        private static void Yaw(Transform bone, float degrees, Vector3 up)
        {
            if (bone != null) bone.rotation = Quaternion.AngleAxis(degrees, up) * bone.rotation;
        }

        private static void Point(Transform bone, Transform tip, Vector3 aim, float weight)
        {
            if (bone == null || tip == null || weight <= 0f) return;
            var turn = Quaternion.FromToRotation(tip.position - bone.position, aim);
            bone.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * bone.rotation;
        }
    }
}
