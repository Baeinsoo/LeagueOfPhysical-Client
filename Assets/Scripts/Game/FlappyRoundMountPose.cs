using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 둥근 새 탈것의 자리와 등에 엎드린 기수 자세. 탈것 뷰와 시험이 같은 식을 쓴다.
    /// 기수는 새 등에 기대 손바닥으로 목을 짚고, 무릎으로 옆구리를 조이고, 얼굴은 진행 방향과 카메라 사이를 본다(2027-01-01 사용자 확정).
    /// 손·발·팔꿈치·무릎 자리는 새 몸 표면에 맞춰 잰 값이라 새 크기(<see cref="BirdScale"/>)나 엉덩이 자리를 바꾸면 다시 재야 한다.
    /// <para>부딪히면 <see cref="FlappyCrashPose"/>만큼 몸을 늘이고 돌린다. 판정과 무관한 그림이다.</para>
    /// </summary>
    public static class FlappyRoundMountPose
    {
        /// <summary>새 배율 — 기수 머리가 판정 원 위로 너무 솟지 않게 조금 줄여 아래로 내린다.</summary>
        public const float BirdScale = 0.93f;
        private static readonly Vector2 BirdSeat = new Vector2(0.015f, -0.03f);
        /// <summary>새를 세로축으로 돌려 두 눈·부리가 카메라에 보이게(도).</summary>
        public const float BirdYaw = -30f;

        public const float RiderScale = 0.82f;
        /// <summary>엉덩이 자리 — 몸통 중심에서 뒤·위·카메라 쪽.</summary>
        private static readonly Vector3 Seat = new Vector3(-0.26f, 0.04f, -0.28f);
        /// <summary>등이 진행 방향에서 선 각, 몸을 카메라 쪽으로 튼 각·굴린 각.</summary>
        private const float SpineDegrees = 16f, BodyYaw = 5f, BodyRoll = -28f;
        /// <summary>얼굴이 진행 방향에서 카메라 쪽으로 돈 각, 치켜든 각, 갸웃한 각.</summary>
        private const float FaceYaw = 52f, FacePitch = 10f, FaceRoll = -6f;
        private const float FingerStretch = 0.8f;
        //  서 있는 자세의 몸통 값 — 매 프레임 이 값으로 덮어, 애니메이터가 달리기를 틀어도 자세가 흔들리지 않는다.
        private static readonly Vector3 StandingBodyPosition = new Vector3(0.001f, 0.986f, -0.029f);
        private const float StandingHipHeight = 0.40f;

        /// <summary>부딪힘 동작에서 기수가 도는 중심 — 짚은 손 / 깔고 앉은 엉덩이.</summary>
        public static readonly Vector2 HandPivot = new Vector2(0.18f, 0.03f);
        public static readonly Vector2 HipPivot = new Vector2(-0.25f, 0f);

        private readonly struct Limb
        {
            public readonly Vector3 End, Bend, Surface;   // 손목·발목, 팔꿈치·무릎, 닿은 새 표면의 바깥 방향
            public Limb(Vector3 end, Vector3 bend, Vector3 surface) { End = end; Bend = bend; Surface = surface; }
        }

        private static readonly Limb NearArm = new Limb(new Vector3(0.0602f, 0.0461f, -0.3195f), new Vector3(-0.0117f, 0.0482f, -0.3555f), new Vector3(0.2228f, 0.2989f, -0.9279f));
        private static readonly Limb FarArm = new Limb(new Vector3(-0.0467f, 0.1555f, -0.0689f), new Vector3(-0.0797f, 0.1432f, -0.1411f), new Vector3(-0.1312f, 0.5257f, 0.8405f));
        private static readonly Limb NearLeg = new Limb(new Vector3(-0.2933f, -0.1367f, -0.3854f), new Vector3(-0.1681f, -0.0544f, -0.4001f), new Vector3(-0.3322f, -0.1659f, -0.9285f));
        private static readonly Limb FarLeg = new Limb(new Vector3(-0.2888f, -0.0312f, 0.0339f), new Vector3(-0.2618f, 0.0174f, -0.1061f), new Vector3(-0.7376f, 0.0219f, 0.6749f));
        private static readonly Vector3 FingersToward = Quaternion.Euler(0f, 0f, 20f) * Vector3.right;
        private static readonly Vector3 ToesRest = new Vector3(1f, -0.3f, 0f), ToesTrailing = new Vector3(-1f, -0.55f, 0f);

        private static bool[] fingerMuscles;

        public static void PlaceBird(Transform bird, Vector3 bodyCenterWorld, float tiltDegrees) => PlaceBird(bird, bodyCenterWorld, tiltDegrees, FlappyCrashPose.Rest);

        /// <param name="tiltDegrees">몸통 중심을 축으로 한 기울기(부리 위 +).</param>
        public static void PlaceBird(Transform bird, Vector3 bodyCenterWorld, float tiltDegrees, in FlappyCrashPose crash)
        {
            var tilt = Quaternion.AngleAxis(tiltDegrees, Vector3.forward);
            var spin = Quaternion.AngleAxis(crash.BirdSpin, Vector3.forward);
            var facing = Quaternion.Euler(0f, BirdYaw, 0f);
            Vector3 seat = spin * Vector3.Scale(BirdSeat, Flat(crash.BirdStretch)) + (Vector3)crash.BirdShift;
            bird.SetPositionAndRotation(bodyCenterWorld + tilt * seat, tilt * spin * facing);
            bird.localScale = StretchAlong(facing, crash.BirdStretch) * (BirdScale / ParentScale(bird));
        }

        public static void PoseRider(Transform riderModel, Vector3 restScale, HumanPoseHandler handler, ref HumanPose pose, Animator animator,
                                     Vector3 bodyCenterWorld, float tiltDegrees)
            => PoseRider(riderModel, restScale, handler, ref pose, animator, bodyCenterWorld, tiltDegrees, FlappyCrashPose.Rest);

        /// <summary>
        /// 기수 모델(<c>Model</c> 자식)을 새 위에 놓는다. 매 프레임 애니메이터 뒤(LateUpdate)에 부른다.
        /// <paramref name="handler"/>가 null이면(사람형 뼈대 없음) 자리만 잡는다.
        /// </summary>
        public static void PoseRider(Transform riderModel, Vector3 restScale, HumanPoseHandler handler, ref HumanPose pose, Animator animator,
                                     Vector3 bodyCenterWorld, float tiltDegrees, in FlappyCrashPose crash)
        {
            float parentScale = ParentScale(riderModel);
            var worldScale = restScale * RiderScale;
            // 사람형 자세의 몸통 값은 모델의 자리·기울기를 섞어 읽는다 — 원점·회전 없음에서 읽고 써야 어긋남이 쌓이지 않는다.
            riderModel.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            riderModel.localScale = worldScale / parentScale;
            var hips = new Vector3(0f, StandingHipHeight * worldScale.y, 0f);
            bool posed = handler != null && animator != null && animator.isHuman;
            Transform head = null;
            Quaternion headRest = Quaternion.identity;
            if (posed)
            {
                handler.GetHumanPose(ref pose);
                StandStraight(ref pose);
                handler.SetHumanPose(ref pose);
                var hipsBone = animator.GetBoneTransform(HumanBodyBones.Hips);
                if (hipsBone != null && IsFinite(hipsBone.position)) hips = hipsBone.position;
                head = animator.GetBoneTransform(HumanBodyBones.Head);
                if (head != null) headRest = head.rotation;
            }

            // 먼저 월드 원점을 몸통 중심으로 보고 자세를 만든 뒤, 마지막에 부딪힘 변형·기울기·실제 자리를 한꺼번에 얹는다.
            float spine = (SpineDegrees + crash.Spine) * Mathf.Deg2Rad;
            var up = new Vector3(Mathf.Cos(spine), Mathf.Sin(spine), 0f);
            var chest = new Vector3(Mathf.Sin(spine), -Mathf.Cos(spine), 0f);
            var body = Quaternion.Euler(0f, BodyYaw, 0f) * Quaternion.AngleAxis(BodyRoll, up) * Quaternion.LookRotation(chest, up);
            var place = Seat + (Vector3)crash.SeatShift - body * hips;
            riderModel.SetPositionAndRotation(place, body);

            if (posed)
            {
                if (head != null)
                {
                    var look = Quaternion.Euler(0f, 90f + FaceYaw + crash.HeadYaw, 0f) * Quaternion.Euler(-(FacePitch + crash.HeadPitch), 0f, 0f);
                    head.rotation = Quaternion.AngleAxis(FaceRoll + crash.HeadRoll, look * Vector3.forward) * look * headRest;
                }
                // 기수의 오른쪽이 카메라 쪽이다.
                PoseArm(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, NearArm, crash.NearHand, -1f);
                PoseArm(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, FarArm, crash.FarHand, 1f);
                var toes = crash.LegsTrailing ? ToesTrailing : ToesRest;
                PoseLeg(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, NearLeg, crash.NearFoot, toes);
                PoseLeg(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, FarLeg, crash.FarFoot, toes);
            }

            var tilt = Quaternion.AngleAxis(tiltDegrees, Vector3.forward);
            var spin = Quaternion.AngleAxis(crash.RiderSpin, Vector3.forward);
            Vector3 pivot = crash.RiderPivot;
            Vector3 moved = pivot + (Vector3)crash.RiderShift + spin * Vector3.Scale(place - pivot, Flat(crash.RiderStretch));
            riderModel.SetPositionAndRotation(bodyCenterWorld + tilt * moved, tilt * spin * body);
            riderModel.localScale = Vector3.Scale(worldScale, StretchAlong(body, crash.RiderStretch)) / parentScale;
        }

        private static void StandStraight(ref HumanPose pose)
        {
            if (fingerMuscles == null)
            {
                var names = HumanTrait.MuscleName;
                fingerMuscles = new bool[names.Length];
                for (int i = 0; i < names.Length; i++) fingerMuscles[i] = names[i].Contains("Stretched");
            }
            pose.bodyPosition = StandingBodyPosition;
            pose.bodyRotation = Quaternion.identity;
            for (int i = 0; i < pose.muscles.Length; i++)
            {
                pose.muscles[i] = i < fingerMuscles.Length && fingerMuscles[i] ? FingerStretch : 0f;
            }
        }

        private static void PoseArm(Animator animator, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones hand, in Limb limb, Vector3 shift, float fingerSign)
        {
            var end = animator.GetBoneTransform(hand);
            if (Reach(animator.GetBoneTransform(upper), animator.GetBoneTransform(lower), end, limb, shift) == false)
            {
                return;
            }
            // 손등(뼈의 +y)이 새 표면 바깥을 보게 = 손바닥이 새에 붙게. 손가락은 오른손 −x, 왼손 +x 쪽이다.
            var fingers = Vector3.ProjectOnPlane(FingersToward, limb.Surface).normalized * fingerSign;
            end.rotation = Quaternion.LookRotation(Vector3.Cross(fingers, limb.Surface), limb.Surface);
        }

        private static void PoseLeg(Animator animator, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones foot, in Limb limb, Vector2 shift, Vector3 toes)
        {
            var end = animator.GetBoneTransform(foot);
            if (Reach(animator.GetBoneTransform(upper), animator.GetBoneTransform(lower), end, limb, shift) == false)
            {
                return;
            }
            var toe = Vector3.ProjectOnPlane(toes, limb.Surface).normalized;
            var sole = -Vector3.ProjectOnPlane(Vector3.up, toe).normalized;
            end.rotation = Quaternion.LookRotation(Vector3.Cross(sole, toe), toe);   // 발 뼈는 x = 발바닥, y = 발끝
        }

        // 두 마디(팔·다리)를 접어 끝을 목표에 댄다. 안 닿으면 그쪽으로 쭉 뻗는다.
        private static bool Reach(Transform root, Transform mid, Transform end, in Limb limb, Vector3 shift)
        {
            if (root == null || mid == null || end == null)
            {
                return false;
            }
            float first = (mid.position - root.position).magnitude, second = (end.position - mid.position).magnitude;
            var toTarget = limb.End + shift - root.position;
            if (first < 1e-4f || second < 1e-4f || toTarget.sqrMagnitude < 1e-8f)
            {
                return false;
            }
            float length = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(first - second) + 1e-3f, (first + second) * 0.995f);
            var direction = toTarget.normalized;
            var bend = Vector3.ProjectOnPlane(limb.Bend - root.position, direction);
            bend = bend.sqrMagnitude > 1e-8f ? bend.normalized : Vector3.Cross(direction, Vector3.forward).normalized;
            float cos = Mathf.Clamp((first * first + length * length - second * second) / (2f * first * length), -1f, 1f);
            var joint = root.position + direction * (cos * first) + bend * (Mathf.Sqrt(1f - cos * cos) * first);
            var goal = root.position + direction * length;
            Aim(root, mid, joint - root.position);
            Aim(mid, end, goal - mid.position);
            return true;
        }

        private static void Aim(Transform bone, Transform child, Vector3 direction)
        {
            bone.rotation = Quaternion.FromToRotation(child.position - bone.position, direction) * bone.rotation;
        }

        // 화면 가로·세로로 늘이는 정도를, 그만큼 돌아간 몸의 세 축 길이로 옮긴다. 깊이 방향은 화면에 안 보이므로
        // 각 축이 화면에서 향한 쪽만 본다 — 섞으면 비스듬한 몸이 덜 눌려 보인다.
        private static Vector3 StretchAlong(Quaternion rotation, Vector2 stretch)
            => new Vector3(StretchAlong(rotation * Vector3.right, stretch), StretchAlong(rotation * Vector3.up, stretch), StretchAlong(rotation * Vector3.forward, stretch));

        private static float StretchAlong(Vector3 axis, Vector2 stretch)
        {
            var seen = new Vector2(axis.x, axis.y);
            return seen.sqrMagnitude < 1e-4f ? 1f : Vector2.Scale(seen.normalized, stretch).magnitude;
        }

        private static Vector3 Flat(Vector2 stretch) => new Vector3(stretch.x, stretch.y, 1f);
        private static float ParentScale(Transform t) => t.parent != null ? t.parent.lossyScale.x : 1f;
        private static bool IsFinite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
    }
}
