using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 둥근 새 탈것의 자리와 엎드린 기수 자세(spec 2026-12-17 §4). 탈것 뷰와 덮음 시험이 같은 식을 쓴다.
    /// 값은 시안 렌더(round-41~43)에서 출발해 새 몸(소년·소녀)에 다시 맞췄다. 새+기수가 판정 원(몸통 중심, 반지름 0.45)을 빈틈없이 덮고, 반지름의 25%까지만 삐져나온다.
    /// </summary>
    public static class FlappyRoundMountPose
    {
        /// <summary>기수 자리·크기 배율(몸통 중심 기준).</summary>
        public const float Scale = 0.9475f;
        /// <summary>새 배율. 새 몸통이 판정 원보다 조금 커서 원을 덮는다 — fbx 원래 크기 그대로(승인 시안 round-43과 같다).</summary>
        public const float BirdScale = 1f;
        /// <summary>몸통 중심 기준 이동(m, 진행 방향 +x). 배율 뒤, 기울기 앞에 더한다.</summary>
        public static readonly Vector3 Shift = new Vector3(-0.0205f, 0.0395f, 0f);
        /// <summary>새를 세로축으로 돌려 두 눈·부리가 카메라에 보이게(도).</summary>
        public const float BirdYaw = -35f;
        public const float RiderYaw = -10f;
        public const float RiderScale = 0.7449f;
        /// <summary>엉덩이 자리 — 몸통 중심에서 뒤·위·카메라 쪽(배율 전).</summary>
        public static readonly Vector3 Seat = new Vector3(-0.3197f, 0.106f, -0.263f);
        /// <summary>엎드리기: 앞으로 깊이 숙이고 카메라 쪽으로 굴린 자세. 자리·배율과 함께 "빈틈 없음, 25% 안"이 두 캐릭터 모두 되도록 찾은 값이라 하나만 바꾸지 않는다.</summary>
        public static readonly Vector3 RiderEuler = new Vector3(103.152f, 47.8994f, -24.916f);

        private const float StandingHipHeight = 0.40f;
        private static readonly Quaternion RaceFrame = Quaternion.Euler(0f, 90f, 0f);   // 치비가 보는 +z → 진행 방향 +x

        // 다리는 근육 범위가 좁아 엎드린 몸 뒤로 뻗는다 — 뼈 방향을 직접 정한다(왼쪽 s=+1, 오른쪽 s=-1).
        private static readonly Vector3 ThighBase = new Vector3(0.7f, -1f, 0f), ThighSide = new Vector3(1.0f, 0f, 0.3f);
        private static readonly Vector3 ShinBase = new Vector3(-0.6f, -0.6f, 0f), ShinSide = new Vector3(0.5f, 0f, 0.1f);

        private static readonly (string Muscle, float Value)[] Muscles =
        {
            ("Left Upper Leg Front-Back", -1f), ("Right Upper Leg Front-Back", -1f),
            ("Left Upper Leg In-Out", 0.3f), ("Right Upper Leg In-Out", 0.3f),
            ("Left Lower Leg Stretch", -0.6f), ("Right Lower Leg Stretch", -0.6f),
            ("Left Shoulder Down-Up", 0.3f), ("Right Shoulder Down-Up", 0.3f),
            ("Left Arm Down-Up", 0.2f), ("Right Arm Down-Up", 0.2f),
            ("Left Arm Front-Back", -1f), ("Right Arm Front-Back", -1f),                 // 두 팔로 새 목을 안는다
            ("Left Forearm Stretch", 0.5f), ("Right Forearm Stretch", 0.5f),
            ("Neck Nod Down-Up", 1f), ("Head Nod Down-Up", 1f),                           // 엎드린 채 고개를 들어
            ("Head Turn Left-Right", -0.3f), ("Head Tilt Left-Right", -0.4f),             // 진행 방향을 본다
        };
        private static int[] muscleIndices;

        /// <summary>몸통 중심을 축으로 한 기울기(부리 위 +). 진행 방향 +x에서 월드 z축 회전이다.</summary>
        private static Quaternion Tilt(float degrees) => Quaternion.AngleAxis(degrees, Vector3.forward);

        // 시안 좌표(몸통 중심 원점, 기울기 0)의 점을 월드로: 배율 → 이동 → 기울기.
        private static Vector3 ToWorld(Vector3 local, Vector3 center, Quaternion tilt) => center + tilt * (local * Scale + Shift);

        public static void PlaceBird(Transform bird, Vector3 bodyCenterWorld, float tiltDegrees)
        {
            var tilt = Tilt(tiltDegrees);
            bird.SetPositionAndRotation(ToWorld(Vector3.zero, bodyCenterWorld, tilt), tilt * Quaternion.Euler(0f, BirdYaw, 0f));
            SetWorldScale(bird, BirdScale);
        }

        /// <summary>
        /// 기수 모델(<c>Model</c> 자식)을 엎드린 자세로 새 위에 놓는다. 매 프레임 애니메이터 뒤(LateUpdate)에 부른다.
        /// <paramref name="handler"/>가 null이면(사람형 뼈대 없음) 자리만 잡는다.
        /// </summary>
        public static void PoseRider(Transform riderModel, Quaternion restRotation, Vector3 restScale, HumanPoseHandler handler,
                                     ref HumanPose pose, Animator animator, Vector3 bodyCenterWorld, float tiltDegrees)
        {
            var hipsLocal = new Vector3(0f, StandingHipHeight, 0f);
            var parent = riderModel.parent;
            float parentScale = parent != null ? parent.lossyScale.x : 1f;
            var restLocalScale = restScale * RiderScale;
            if (handler != null)
            {
                // 사람형 자세의 몸통 값은 모델의 자리·기울기를 섞어 읽는다 — 원점·회전 없음에서 읽고 써야 어긋남이 쌓이지 않는다.
                riderModel.localPosition = Vector3.zero;
                riderModel.localRotation = Quaternion.identity;
                riderModel.localScale = restLocalScale;
                handler.GetHumanPose(ref pose);
                ApplyMuscles(pose.muscles);
                handler.SetHumanPose(ref pose);
                var hips = animator != null ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
                var measured = hips != null ? riderModel.InverseTransformPoint(hips.position) : hipsLocal;
                if (float.IsFinite(measured.x) && float.IsFinite(measured.y) && float.IsFinite(measured.z))
                {
                    hipsLocal = measured;
                }
            }

            // 시안 좌표: 엉덩이 = Seat, 모델 회전 = RaceFrame × RiderEuler × rest. 그 뒤 몸통 중심 둘레로 RiderYaw.
            var yaw = Quaternion.Euler(0f, RiderYaw, 0f);
            var localRot = RaceFrame * Quaternion.Euler(RiderEuler) * restRotation;
            var localPos = Seat - localRot * Vector3.Scale(restLocalScale, hipsLocal);
            var tilt = Tilt(tiltDegrees);
            riderModel.SetPositionAndRotation(ToWorld(yaw * localPos, bodyCenterWorld, tilt), tilt * yaw * localRot);
            riderModel.localScale = restLocalScale * (Scale / parentScale);

            if (animator != null && animator.isHuman)
            {
                var turn = tilt * yaw;
                AimLeg(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, 1f, turn);
                AimLeg(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, -1f, turn);
            }
        }

        private static void AimLeg(Animator animator, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones foot, float side, Quaternion turn)
        {
            var ul = animator.GetBoneTransform(upper);
            var ll = animator.GetBoneTransform(lower);
            var ft = animator.GetBoneTransform(foot);
            if (ul == null || ll == null || ft == null)
            {
                return;
            }
            Aim(ul, ll, turn * (ThighBase + Vector3.Scale(ThighSide, new Vector3(side, 1f, side))));
            Aim(ll, ft, turn * (ShinBase + Vector3.Scale(ShinSide, new Vector3(side, 1f, side))));
        }

        private static void Aim(Transform bone, Transform child, Vector3 direction)
        {
            var current = child.position - bone.position;
            if (current.sqrMagnitude < 1e-8f)
            {
                return;
            }
            bone.rotation = Quaternion.FromToRotation(current, direction.normalized) * bone.rotation;
        }

        private static void ApplyMuscles(float[] muscles)
        {
            if (muscleIndices == null)
            {
                var found = new int[Muscles.Length];
                for (int i = 0; i < Muscles.Length; i++)
                {
                    found[i] = System.Array.IndexOf(HumanTrait.MuscleName, Muscles[i].Muscle);
                }
                muscleIndices = found;
            }
            for (int i = 0; i < Muscles.Length; i++)
            {
                if (muscleIndices[i] >= 0 && muscleIndices[i] < muscles.Length)
                {
                    muscles[muscleIndices[i]] = Muscles[i].Value;
                }
            }
        }

        private static void SetWorldScale(Transform t, float scale)
        {
            float parentScale = t.parent != null ? t.parent.lossyScale.x : 1f;
            t.localScale = Vector3.one * (scale / parentScale);
        }
    }
}
