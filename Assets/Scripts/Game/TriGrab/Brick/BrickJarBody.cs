using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 선수의 실제 몸(꾸밈 포함)을 탑 앞에 세우고 망치를 두 손으로 쥐게 한다. 그림(모델)만 옮기고 엔티티 위치는 건드리지 않는다.
    /// </summary>
    public sealed class BrickJarBody
    {
        /// <summary>한 프레임의 몸짓.</summary>
        public struct Pose
        {
            public float Time;
            public float Since;
            public int Side;
            public bool Swung, Mega, Stunned, LongStun, Done;
            public float SinceDone;
            /// <summary>네 층·큰 장독이 터진 뒤 흐른 시간(뒤로 젖혀지며 폴짝).</summary>
            public float SinceBlast;
            /// <summary>큰 장독 시범으로 몸을 내미는 정도(0~1).</summary>
            public float Demo;
            /// <summary>남을 쳐다보느라 돌린 각도(도).</summary>
            public float Look;
            public bool Mine;
        }

        private static readonly string[] UpperArms = { "Left_Arm", "RightArm" };
        private static readonly string[] ForeArms = { "Left_ForeArm", "RightForeArm" };
        private static readonly string[] Hands = { "Left_Hand", "RightHand" };
        private static readonly int Happy = Animator.StringToHash("Happy"), Sad = Animator.StringToHash("Sad"), Idle = Animator.StringToHash("Idle");

        private readonly Transform[] arm = new Transform[2], fore = new Transform[2], hand = new Transform[2], palm = new Transform[2];
        private Transform model;
        private Vector3 restPosition, restScale;
        private Quaternion restRotation;
        private Animator animator;
        private int playing;
        private float armLength;
        private bool hasArms;
        private float grab = 1f;

        /// <summary>발밑 자리와 방향(탑 뿌리 좌표).</summary>
        public Vector3 At { get; private set; } = new Vector3(0f, 0f, BrickJarPath.StandZ);
        public Quaternion Turn { get; private set; } = Quaternion.identity;
        /// <summary>눌려 납작해진 정도(0이면 그대로).</summary>
        public float Flat { get; private set; }
        public bool HasModel => model != null;

        /// <summary>몸 그림을 찾는다. 바뀌었으면 옛것은 제자리로 돌려놓는다. 아직 안 붙었으면 다음 프레임에 다시 찾는다.</summary>
        public void Attach(GameObject visual)
        {
            if (visual == null)
            {
                Release();
                return;
            }
            if (model != null && model.IsChildOf(visual.transform)) return;
            Release();
            var found = visual.transform.Find(ChibiRig.ModelChildName);
            if (found == null) return;
            model = found;
            restPosition = model.localPosition;
            restRotation = model.localRotation;
            restScale = model.localScale;
            animator = ChibiRig.AnimatorOf(visual);
            playing = 0;
            FindArms();
        }

        private void FindArms()
        {
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
                for (int k = 0; k < 2; k++)
                {
                    if (t.name == UpperArms[k]) arm[k] = t;
                    else if (t.name == ForeArms[k]) fore[k] = t;
                    else if (t.name == Hands[k]) hand[k] = t;
                }
            hasArms = true;
            for (int k = 0; k < 2; k++) hasArms &= arm[k] != null && fore[k] != null && hand[k] != null;
            for (int k = 0; k < 2; k++) palm[k] = ChibiHandSpots.Grip(hand[k]);
            armLength = hasArms
                ? Vector3.Distance(arm[0].position, fore[0].position) + Vector3.Distance(fore[0].position, hand[0].position) : 0f;
        }

        /// <summary>몸 그림을 원래 자리로 돌려놓는다.</summary>
        public void Release()
        {
            if (model != null)
            {
                model.localPosition = restPosition;
                model.localRotation = restRotation;
                model.localScale = restScale;
            }
            model = null;
            animator = null;
            hasArms = false;
            for (int k = 0; k < 2; k++) arm[k] = fore[k] = hand[k] = palm[k] = null;
        }

        public void Step(in Pose p, Transform stage)
        {
            float e = p.Since;
            bool bonked = p.Stunned && e > BrickJarTiming.Bonk;
            Play(p.Done ? Happy : bonked ? Sad : Idle);

            float hop = 0f, lean = 0f, back = 0f;
            if (p.Swung && e < 0.22f && !p.Stunned)
            {
                float k = 1f - e / 0.22f;
                hop = Mathf.Sin((1f - k) * Mathf.PI) * 0.09f;
                lean = -p.Side * 17f * k;
            }
            if (p.SinceBlast < 0.62f && e > 0.05f && e > p.SinceBlast - 0.08f)
            {
                float k = p.SinceBlast / 0.62f;
                back = Mathf.Sin(Mathf.Min(1f, k * 1.5f) * Mathf.PI * 0.5f) * (1f - Mathf.Clamp01((k - 0.6f) / 0.4f));
                hop += Mathf.Sin(Mathf.Clamp01(k * 1.7f) * Mathf.PI) * 0.42f;
            }
            float stunFor = p.LongStun ? BrickJarTiming.LongStun : BrickJarTiming.Stun;
            float lastBonk = p.LongStun ? BrickJarTiming.SecondBonk : BrickJarTiming.Bonk;
            if (p.Stunned && e > lastBonk + 0.06f)
                lean = Mathf.Sin(p.Time * 13f) * 13f * Mathf.Clamp01((e - lastBonk - 0.06f) / 0.1f) * Mathf.Clamp01((stunFor - e) / 0.16f);

            float lunge = Mathf.Max(Lunge(p), p.Demo);
            float cringe = p.Stunned && e < BrickJarTiming.Bonk
                ? 11f * Mathf.Sin(Mathf.Clamp01((e - BrickJarTiming.Fly) / (BrickJarTiming.Bonk - BrickJarTiming.Fly)) * Mathf.PI * 0.5f) : 0f;
            var at = new Vector3(p.Side * lunge * 0.34f, Mathf.Min(hop, e < 0.4f && back <= 0f ? 0.04f : 0.20f),
                BrickJarPath.StandZ - back * 0.22f - lunge * 0.06f);
            //  무쇠를 친 손이 저릿하다.
            if (p.Stunned && e > BrickJarTiming.Hit && e < BrickJarTiming.Fly) at.x += Mathf.Sin(e * 190f) * 0.025f;
            float yaw = p.Done && p.Mine ? 72f * Mathf.Clamp01((p.SinceDone - 0.5f) * 2f) : p.Look;
            var turn = Quaternion.Euler(-back * 24f + lunge * 12f - cringe, yaw, lean);
            //  깨어나기 직전 도리도리.
            float shake = stunFor - 0.14f;
            if (p.Stunned && e > shake) turn *= Quaternion.Euler(0f, Mathf.Sin((e - shake) * 45f) * 24f * Mathf.Clamp01((stunFor - e) / 0.06f), 0f);
            At = at;
            Turn = turn;
            Flat = p.Stunned ? Squash(e, p.LongStun) : 0f;
            grab = Grab(p, e);
            if (model == null) return;
            model.SetPositionAndRotation(stage.TransformPoint(at), stage.rotation * turn * restRotation);
            model.localScale = Vector3.Scale(restScale, new Vector3(1f + Flat * 0.55f, 1f - Flat, 1f + Flat * 0.55f));
        }

        private static float Lunge(in Pose p)
        {
            const float Hit = BrickJarTiming.Hit;
            float e = p.Since;
            if (!p.Swung || p.Done || e > 9f) return 0f;
            if (e < Hit) return e / Hit;
            if (p.Stunned) return 1f - Mathf.SmoothStep(0f, 1f, (e - BrickJarTiming.Fly + 0.02f) / 0.14f);
            float hold = p.Mega ? 0.16f : 0.07f;
            return 1f - Mathf.SmoothStep(0f, 1f, (e - Hit - hold * 0.5f) / 0.16f);
        }

        //  맞는 순간 납작해졌다 튀어 오른다. 두 번 맞으면 두 번.
        private static float Squash(float e, bool twice)
        {
            float since = e - BrickJarTiming.Bonk;
            if (twice && e >= BrickJarTiming.SecondBonk) since = e - BrickJarTiming.SecondBonk;
            if (since <= 0f) return 0f;
            return since < 0.05f ? 0.42f * since / 0.05f : 0.42f * Mathf.Exp(-(since - 0.05f) * 9f) * Mathf.Cos((since - 0.05f) * 26f);
        }

        private static float Grab(in Pose p, float e)
        {
            if (!p.Stunned || p.Done || e < BrickJarTiming.Bonk) return 1f;
            return Mathf.Clamp01((e - BrickJarMaul.GrabAt(p.LongStun)) / 0.1f);
        }

        //  실제 몸의 애니메이터는 다른 모드와 같은 것이라 동작 이름이 없을 수도 있다 — 없으면 그대로 둔다.
        private void Play(int motion)
        {
            if (playing == motion || animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) return;
            bool first = playing == 0;
            playing = motion;
            if (first && motion == Idle || !animator.HasState(0, motion)) return;
            animator.CrossFadeInFixedTime(motion, 0.12f, 0);
        }

        /// <summary>몸이 다 움직인 뒤: 팔을 뻗어 자루를 쥐고, 망치 자루를 손에 맞춘다.</summary>
        public void HoldHammer(BrickJarMaul maul, Transform stage)
        {
            var head = maul.HeadAt;
            Vector3 shoulders, forward;
            float reach;
            if (hasArms && model != null)
            {
                shoulders = (arm[0].position + arm[1].position) * 0.5f;
                forward = stage.rotation * Turn * Vector3.forward;
                reach = armLength;
            }
            else
            {
                shoulders = stage.TransformPoint(At + Vector3.up * 0.85f);
                forward = stage.rotation * Turn * Vector3.forward;
                reach = 0.42f;
            }
            var toHead = (head - shoulders).normalized;
            var grip = shoulders + toHead * (reach * 0.72f) + forward * (reach * 0.42f) + Vector3.down * (reach * 0.15f);
            if (hasArms && model != null && grab > 0.5f)
            {
                var axis = (head - grip).normalized;
                int near = Vector3.Dot(arm[0].position - arm[1].position, axis) > 0f ? 0 : 1;
                Reach(near, grip + axis * (reach * 0.16f), axis, forward);
                Reach(1 - near, grip - axis * (reach * 0.16f), axis, forward);
            }
            maul.PlaceHandle(grip, grab);
        }

        //  엄지는 망치 머리 쪽, 손가락은 앞으로 — 그러면 한 손은 위에서, 한 손은 아래에서 자루를 감싼다. 손바닥이 자루 겉면에 닿는 손목 자리까지 팔을 뻗는다.
        private void Reach(int k, Vector3 onHandle, Vector3 along, Vector3 forward)
        {
            var turn = hand[k].rotation;
            var wrist = onHandle;
            if (palm[k] != hand[k])
            {
                float handed = Mathf.Sign(palm[k].InverseTransformPoint(hand[k].position).x);
                var facing = Vector3.Cross(along, forward).normalized * handed;
                turn = Quaternion.LookRotation(facing, along) * Quaternion.Inverse(palm[k].localRotation);
                var toPalm = turn * Quaternion.Inverse(hand[k].rotation) * (palm[k].position - hand[k].position);
                wrist = onHandle - facing * BrickJarMaul.GripRadius - toPalm;
            }
            Bend(k, wrist);
            hand[k].rotation = turn;
        }

        //  어깨에서 손목 자리까지 팔을 뻗는다. 팔꿈치는 아래·바깥으로 굽힌다.
        private void Bend(int k, Vector3 wrist)
        {
            var shoulder = arm[k].position;
            float upper = Vector3.Distance(shoulder, fore[k].position), lower = Vector3.Distance(fore[k].position, hand[k].position);
            var to = Vector3.ClampMagnitude(wrist - shoulder, (upper + lower) * 0.97f);
            float length = Mathf.Max(to.magnitude, Mathf.Abs(upper - lower) + 1e-3f);
            var toward = to.normalized;
            var outward = (shoulder - arm[1 - k].position).normalized;
            var side = Vector3.ProjectOnPlane(Vector3.down + outward * 0.7f, toward).normalized;
            float ahead = (upper * upper + length * length - lower * lower) / (2f * length);
            var elbow = shoulder + toward * ahead + side * Mathf.Sqrt(Mathf.Max(0f, upper * upper - ahead * ahead));
            Aim(arm[k], fore[k], elbow);
            Aim(fore[k], hand[k], shoulder + toward * length);
        }

        private static void Aim(Transform joint, Transform tip, Vector3 at) =>
            joint.rotation = Quaternion.FromToRotation(tip.position - joint.position, at - joint.position) * joint.rotation;
    }
}
