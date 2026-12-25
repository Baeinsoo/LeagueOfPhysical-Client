using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 선수의 진짜 몸(외형 그대로)을 길 위로 빌려 와 자세를 잡는다. 모델 자식만 옮기고 원래 자리·뼈 값은 그대로 되돌린다 —
    /// 판정·보간이 쓰는 몸 뿌리는 건드리지 않는다. 팔은 뼈 자리를 목표까지 늘려 고무처럼 뻗는다.
    /// </summary>
    public sealed class PalmRacer
    {
        /// <summary>진짜 치비(키 1.3 m)를 시안 몸 크기에 맞추는 배율.</summary>
        public const float BodyScale = 1.2f;
        private const float HandScale = 0.75f;

        private sealed class Arm
        {
            public Transform Upper, Fore, Hand;
            public Vector3 ForePos, HandPos, HandScale;
            public Quaternion UpperRot, ForeRot;
        }

        private readonly PalmLook look;
        private readonly Transform lane;
        private readonly Transform[] cheeks = new Transform[2];
        private readonly MeshFilter[] cheekMeshes = new MeshFilter[2];
        //  0은 자기 오른손 — 등을 보이고 서므로 화면에서도 오른쪽이다.
        private readonly Arm[] arms = new Arm[2];

        private Transform model, headBone, headTop;
        private Vector3 modelPos, modelScale, headScale;
        private Quaternion modelRot;

        //  지금 벌어지는 일(그림 시각 기준).
        private float hitAt = -100f, missAt = -100f, doneAt = -100f;
        private int hitSide = 1, missSide = 1;
        private bool pinching, longMiss, done;

        public PalmRacer(PalmLook look, Transform lane)
        {
            this.look = look;
            this.lane = lane;
            for (int i = 0; i < 2; i++)
            {
                cheekMeshes[i] = BrickWallLook.MeshObject("Cheek", lane, look.SlappedCheek, look.Body, Vector3.zero, Quaternion.identity, Vector3.one).GetComponent<MeshFilter>();
                cheeks[i] = cheekMeshes[i].transform;
                cheeks[i].gameObject.SetActive(false);
            }
        }

        public Transform Model => model;

        public float MissAge(float now) => now - missAt < PalmMotion.MissSeconds(longMiss) ? now - missAt : -1f;
        public bool LongMiss => longMiss;
        public int MissSide => missSide;

        public void On(PalmFxEvent e, float now)
        {
            switch (e.Kind)
            {
                case PalmFxKind.Clap:
                case PalmFxKind.Pinch:
                    hitAt = now;
                    hitSide = e.Side;
                    pinching = e.Kind == PalmFxKind.Pinch;
                    missAt = -100f;
                    break;
                case PalmFxKind.Miss:
                case PalmFxKind.LongMiss:
                    missAt = now;
                    missSide = e.Side;
                    longMiss = e.Kind == PalmFxKind.LongMiss;
                    break;
                case PalmFxKind.Finish:
                    done = true;
                    doneAt = now;
                    break;
            }
        }

        /// <summary>몸 모델을 빌린다. 모델이 늦게 붙거나 바뀌면 다시 빌린다.</summary>
        public void Borrow(GameObject visual)
        {
            if (visual == null || (model != null && model.IsChildOf(visual.transform))) return;
            Return();
            var found = visual.transform.Find(ChibiRig.ModelChildName);
            if (found == null) return;
            model = found;
            modelPos = found.localPosition;
            modelRot = found.localRotation;
            modelScale = found.localScale;
            headBone = Find("Head");
            headTop = Find("HeadTop_End");
            headScale = headBone != null ? headBone.localScale : Vector3.one;
            arms[0] = MakeArm("RightArm", "RightForeArm", "RightHand");
            arms[1] = MakeArm("Left_Arm", "Left_ForeArm", "Left_Hand");
        }

        private Transform Find(string name)
        {
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        private Arm MakeArm(string upper, string fore, string hand)
        {
            var a = new Arm { Upper = Find(upper), Fore = Find(fore), Hand = Find(hand) };
            if (a.Upper == null || a.Fore == null || a.Hand == null) return null;
            a.ForePos = a.Fore.localPosition;
            a.HandPos = a.Hand.localPosition;
            a.HandScale = a.Hand.localScale;
            a.UpperRot = a.Upper.localRotation;
            a.ForeRot = a.Fore.localRotation;
            return a;
        }

        private void ResetBones()
        {
            foreach (var a in arms)
            {
                if (a == null || a.Hand == null) continue;
                a.Fore.localPosition = a.ForePos;
                a.Hand.localPosition = a.HandPos;
                a.Hand.localScale = a.HandScale;
            }
            if (headBone != null) headBone.localScale = headScale;
        }

        public void Return()
        {
            if (model != null)
            {
                ResetBones();
                foreach (var a in arms)
                {
                    if (a == null || a.Upper == null) continue;
                    a.Upper.localRotation = a.UpperRot;
                    a.Fore.localRotation = a.ForeRot;
                }
                model.localPosition = modelPos;
                model.localRotation = modelRot;
                model.localScale = modelScale;
            }
            model = null;
        }

        /// <summary>한 프레임 자세(애니메이터가 뼈를 쓴 뒤에 부른다). 좌표는 시안 좌표 — 길 가운데, 앞이 -z.</summary>
        public void Pose(float now)
        {
            foreach (var c in cheeks) c.gameObject.SetActive(false);
            if (model == null) return;
            ResetBones();

            float h = now - hitAt, m = MissAge(now), t = now;
            var at = Vector3.zero;
            float yaw = Mathf.PI, roll = 0f, headYaw = 0f, headRoll = 0f, headTall = 1f, reach = 0f, handScale = 1f;
            var hands = new Vector3(0.42f, 0.62f, 0.18f);
            int only = -1;
            Vector3 cheekAt = default, cheekSize = default;
            float cheekWave = 0f;
            int cheekSide = 0;
            bool cheeksOn = false, red = true;

            if (done && m < 0f && now - doneAt > PalmMotion.HitSeconds)
            {
                at.y = Mathf.Abs(Mathf.Sin(t * 7f)) * 0.55f;
                yaw = 0f;
                hands = new Vector3(0.5f, 1.75f, 0.1f);
                reach = 1f;
            }
            else if (m >= 0f)
            {
                int s = missSide;
                float d = PalmMotion.MissSeconds(longMiss);
                cheeksOn = true;
                if (!longMiss)
                {
                    float k = Mathf.Min(1f, m / 0.24f);
                    headYaw = m > d - 0.1f ? 0f : -s * Mathf.PI * (1f + 2f * PalmMotion.Out(k));
                    headRoll = s * 0.25f;
                    at.x = -s * 0.3f * PalmMotion.Out(k);
                    cheekSide = s;
                    cheekAt = new Vector3(0.27f, -0.12f, 0.27f);
                    cheekSize = Vector3.one * 0.75f;
                }
                else if (m < PalmMotion.PullStart)
                {
                    int f = PalmMotion.SlapSide(m);
                    headYaw = Mathf.PI + f * 1.05f;
                    headRoll = f * 0.3f;
                    at.x = f * 0.13f;
                    cheekAt = new Vector3(0.27f, -0.12f, 0.27f);
                    cheekSize = Vector3.one * (0.3f + m * 0.8f);
                }
                else
                {
                    float p = m - PalmMotion.PullStart;
                    headYaw = m > d - 0.08f ? 0f : Mathf.PI;
                    red = false;
                    if (p < PalmMotion.PullSeconds)
                    {
                        float u = PalmMotion.Pull(p);
                        cheekAt = new Vector3(0.27f + u * 0.55f, -0.17f, 0.1f);
                        cheekSize = new Vector3(1.25f + u * 2.5f, 1.5f - u * 0.35f, 1.1f);
                        cheekWave = Mathf.Sin(p * 19f) * 0.17f;
                        roll = Mathf.Sin(p * 19f) * 0.07f;
                    }
                    else
                    {
                        float w = PalmMotion.Boing(p - PalmMotion.PullSeconds);
                        cheekAt = new Vector3(0.3f + w * 0.2f, -0.17f, 0.1f);
                        cheekSize = new Vector3(1.15f + w * 1.1f, 1.15f - w * 0.6f, 1f);
                        roll = w * 0.15f;
                        headTall = 1f + w * 0.14f;
                    }
                }
            }
            else if (pinching && h >= 0f && h < PalmMotion.PinchSeconds)
            {
                float a = PalmMotion.Out(h / 0.06f) * (1f - Mathf.Clamp01((h - PalmMotion.PinchHold) / 0.1f));
                at = new Vector3(0f, 0.12f * a, -0.35f * a);
                hands = new Vector3(0.62f + 0.62f * PalmMotion.Out(h / 0.09f), 1.58f, 0.8f);
                reach = a;
                handScale = 1f + a * 0.7f;
            }
            else if (!pinching && h >= 0f && h < PalmMotion.HitSeconds)
            {
                float a = Mathf.Sin(Mathf.Min(1f, h / PalmMotion.HitSeconds * 1.25f) * Mathf.PI);
                yaw = Mathf.PI - hitSide * 0.5f * a;
                at = new Vector3(hitSide * 0.35f * a, 0f, -0.4f * a);
                hands = new Vector3(0.34f + 1.05f * a, 0.85f + 0.55f * a, 0.42f + 1.05f * a);
                reach = Mathf.Clamp01(a * 3f);
                handScale = 1f + a * 1.5f;
                only = hitSide > 0 ? 0 : 1;
            }

            var turn = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, roll * Mathf.Rad2Deg);
            model.SetPositionAndRotation(lane.TransformPoint(PalmMotion.Pos(at)),
                lane.rotation * PalmMotion.Rot(turn) * Quaternion.Euler(0f, 180f, 0f));
            model.localScale = modelScale * BodyScale;

            for (int i = 0; i < 2; i++)
            {
                if (reach <= 0.01f || arms[i] == null || (only >= 0 && only != i)) continue;
                int s = i == 1 ? 1 : -1;
                var target = lane.TransformPoint(PalmMotion.Pos(at + turn * new Vector3(s * hands.x, hands.y, hands.z)));
                Stretch(arms[i], Vector3.Lerp(arms[i].Hand.position, target, reach), handScale * Mathf.Lerp(1f, HandScale + 0.5f, reach));
            }
            PoseHead(turn, headYaw, headRoll, headTall);
            if (cheeksOn) PoseCheeks(turn, headYaw, headRoll, cheekAt, cheekSize, cheekWave, cheekSide, red);
        }

        private static void Stretch(Arm a, Vector3 target, float handScale)
        {
            var shoulder = a.Upper.position;
            a.Upper.rotation = Quaternion.FromToRotation(a.Fore.position - shoulder, target - shoulder) * a.Upper.rotation;
            a.Fore.position = Vector3.Lerp(shoulder, target, 0.5f);
            a.Fore.rotation = Quaternion.FromToRotation(a.Hand.position - a.Fore.position, target - a.Fore.position) * a.Fore.rotation;
            a.Hand.position = target;
            a.Hand.localScale = a.HandScale * handScale;
        }

        private void PoseHead(Quaternion turn, float yaw, float roll, float tall)
        {
            if (headBone == null || (yaw == 0f && roll == 0f && tall == 1f)) return;
            //  몸 좌표에서 도는 양을 길 좌표로 옮겨 뼈에 더한다.
            var spin = turn * PalmMotion.Turn(0f, yaw, roll) * Quaternion.Inverse(turn);
            headBone.rotation = lane.rotation * PalmMotion.Rot(spin) * Quaternion.Inverse(lane.rotation) * headBone.rotation;
            headBone.localScale = Vector3.Scale(headScale, new Vector3(1f, tall, 1f));
        }

        private void PoseCheeks(Quaternion turn, float yaw, float roll, Vector3 at, Vector3 size, float wave, int onlySide, bool red)
        {
            if (headBone == null || headTop == null) return;
            var face = turn * PalmMotion.Turn(0f, yaw, roll);
            var center = Vector3.Lerp(headBone.position, headTop.position, 0.42f);
            //  시안 머리(반지름 0.42)와 진짜 머리의 크기 비.
            float r = Vector3.Distance(headBone.position, headTop.position) * 0.5f / 0.42f;
            for (int i = 0; i < 2; i++)
            {
                int s = i == 1 ? 1 : -1;
                if (onlySide != 0 && s != onlySide) continue;
                float y = wave * (i == 1 ? -1f : 1f);
                cheekMeshes[i].sharedMesh = red ? look.SlappedCheek : look.PinchedCheek;
                cheeks[i].gameObject.SetActive(true);
                cheeks[i].position = center + lane.TransformVector(PalmMotion.Pos(face * new Vector3(s * at.x, at.y + y * 0.5f, at.z) * r));
                cheeks[i].rotation = lane.rotation * PalmMotion.Rot(face * PalmMotion.Turn(0f, 0f, s * y * 1.4f));
                cheeks[i].localScale = size * r;
            }
        }
    }
}
