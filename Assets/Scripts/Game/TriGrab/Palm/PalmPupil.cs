using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 줄에 선 제자 한 명 — 도복 몸, 민머리, 커다란 두 손바닥, 머리 위 문제판. 자세 식은 시안의 <c>poseObs</c>를 옮긴 것이고,
    /// 좌표는 시안 좌표(제자가 앞 +z를 보고 선다)로 계산해 놓을 때 뒤집는다.
    /// </summary>
    public sealed class PalmPupil
    {
        private const float S = PalmMotion.PupilScale;
        private static readonly Vector3 BoardAt = new Vector3(0f, 3.2f, 0.2f);
        /// <summary>시안의 얼굴 높이와 진짜 치비 얼굴 높이의 차이 — 뻗은 손이 턱이 아니라 볼에 닿게 올린다.</summary>
        private const float FaceLift = 0.12f;

        private readonly PalmLook look;
        private readonly Transform chibi, body, head;
        private readonly MeshFilter bodyMesh, headMesh;
        private readonly Transform[] arms = new Transform[2], cheeks = new Transform[2];
        private readonly MeshFilter[] armMeshes = new MeshFilter[2];
        private readonly GameObject board, question;
        private bool boss;

        public Transform Root { get; }
        public Transform[] Palms { get; } = new Transform[2];
        public Transform Board => board.transform;
        public int Index { get; private set; }

        /// <summary>문제가 켜진 뒤 몇 초. 아직이면 음수.</summary>
        public float WokenAt { get; private set; } = float.PositiveInfinity;

        public int AsideSide;
        public bool AsidePinched;
        public float AsideSince;

        public PalmPupil(PalmLook look, Transform parent)
        {
            this.look = look;
            Root = CardRushDraw.Node("Pupil", parent).transform;
            chibi = CardRushDraw.Node("Chibi", Root).transform;
            chibi.localScale = Vector3.one * S;
            body = CardRushDraw.Node("Body", chibi).transform;
            bodyMesh = Part("Robe", body, null);
            headMesh = Part("Head", body, null);
            head = headMesh.transform;
            for (int i = 0; i < 2; i++)
            {
                armMeshes[i] = Part("Arm", body, null);
                arms[i] = armMeshes[i].transform;
                cheeks[i] = Part("Cheek", head, look.PinchedCheek).transform;
                Palms[i] = Part("Palm" + i, Root, look.Palms[i]).transform;
            }
            board = Part("Board", Root, look.BoardMesh).gameObject;
            board.transform.localPosition = PalmMotion.Pos(BoardAt);
            question = Part("Question", board.transform, look.Question).gameObject;
            question.transform.localPosition = PalmMotion.Pos(new Vector3(0f, 0f, 0.07f));
            BrickWallLook.ShadowsOn(Root.gameObject, true, false);
        }

        private MeshFilter Part(string name, Transform parent, Mesh mesh) =>
            BrickWallLook.MeshObject(name, parent, mesh, look.Body, Vector3.zero, Quaternion.identity, Vector3.one).GetComponent<MeshFilter>();

        public void Assign(int index, int height)
        {
            Index = index;
            int robe = PalmLook.RobeOf(index, height);
            boss = index == height - 1;
            bodyMesh.sharedMesh = look.RobeMeshes[robe];
            foreach (var a in armMeshes) a.sharedMesh = look.SleeveMeshes[robe];
            headMesh.sharedMesh = boss ? look.BossHead : look.Head;
            WokenAt = float.PositiveInfinity;
            Root.localScale = Vector3.one;
            Root.localRotation = Quaternion.identity;
            body.localRotation = Quaternion.identity;
            head.localPosition = new Vector3(0f, 1.08f, 0f);
            head.localRotation = Quaternion.identity;
            head.localScale = Vector3.one;
            foreach (var c in cheeks) c.gameObject.SetActive(false);
            board.SetActive(true);
            question.SetActive(true);
            Root.gameObject.SetActive(true);
        }

        public void Wake(float now, bool showsQuestion)
        {
            if (WokenAt <= now) return;
            WokenAt = now;
            question.SetActive(!showsQuestion);
        }

        public void Hide() => Root.gameObject.SetActive(false);

        /// <summary>줄에 서 있는 자세. missAge가 0 이상이면 앞 선수를 벌하는 중이다.</summary>
        public void PoseQueue(float now, float ahead, float missAge, bool longMiss, int missSide)
        {
            Root.localPosition = PalmMotion.Pos(new Vector3(0f, 0f, -(PalmMotion.FirstPupilAt + ahead * PalmMotion.Step)));
            float up = WokenAt <= now ? PalmMotion.Out((now - WokenAt) / 0.1f) : 0f;
            body.localPosition = new Vector3(0f, Mathf.Sin(now * 3f + Index) * 0.02f, 0f);
            for (int j = 0; j < 2; j++)
            {
                int s = j == 1 ? 1 : -1;
                var at = new Vector3(s * Mathf.Lerp(0.75f, 1.62f, up),
                    Mathf.Lerp(0.75f, 1.55f, up) + (up > 0f ? Mathf.Sin(now * 5f + j * 2f) * 0.03f : 0f), Mathf.Lerp(0.3f, 0.72f, up));
                float scale = Mathf.Lerp(0.45f, 1f, up), yaw = 0f, roll = 0f;
                if (missAge >= 0f) Punish(s, missAge, longMiss, missSide, ref at, ref scale, ref yaw, ref roll);
                SetPalm(j, at, scale, yaw, roll);
                SetArm(j, new Vector3(at.x / S, at.y / S - 0.12f, at.z / S - 0.08f));
            }
        }

        //  짧게 틀리면 그쪽 손으로 한 번. 연달아 틀리면 두 손을 번갈아 0.95초, 그다음 두 볼을 잡아당긴다.
        private static void Punish(int s, float m, bool longMiss, int missSide, ref Vector3 at, ref float scale, ref float yaw, ref float roll)
        {
            if (longMiss && m >= PalmMotion.PullStart)
            {
                float t = m - PalmMotion.PullStart;
                if (t >= PalmMotion.PullSeconds) return;
                float a = Mathf.Clamp01(t / 0.09f);
                var grip = new Vector3(s * (0.42f + PalmMotion.Pull(t)), 1.08f + FaceLift + Mathf.Sin(t * 19f + (s > 0 ? Mathf.PI : 0f)) * 0.17f, 2.35f);
                at = Vector3.Lerp(at, grip, a);
                scale = Mathf.Lerp(scale, 0.42f, a);
                yaw = -s * 1.35f * a;
                roll = s * -1.2f * a;
                return;
            }
            float slap = longMiss ? (PalmMotion.SlapSide(m) == s ? 1f : 0.35f)
                : s == missSide ? Mathf.Sin(Mathf.Clamp01(m / 0.24f) * Mathf.PI) : 0f;
            at = Vector3.Lerp(at, new Vector3(s * 0.35f, 1.1f + FaceLift, 1.75f), slap);
            yaw = -s * 1.2f * slap;
        }

        public void StartAside(int side, bool pinched, float now)
        {
            AsideSide = side;
            AsidePinched = pinched;
            AsideSince = now;
            board.SetActive(false);
        }

        /// <summary>돌며 비켜나 인사하고 사라진다. 끝나면 false.</summary>
        public bool PoseAside(float now)
        {
            float all = now - AsideSince, t = AsidePinched ? Mathf.Max(0f, all - PalmMotion.PinchHold) : all;
            float k = PalmMotion.Out(t / 0.26f);
            float bow = Mathf.Clamp01((t - 0.26f) / 0.16f) - Mathf.Clamp01((t - 0.5f) / 0.12f);
            float fade = Mathf.Clamp01((t - 0.6f) / 0.14f);
            Root.localPosition = PalmMotion.Pos(new Vector3(AsideSide * 3f * k, Mathf.Sin(k * Mathf.PI) * 0.35f,
                AsidePinched ? Mathf.Lerp(-1.6f, -2.4f, k) : -PalmMotion.FirstPupilAt - 0.7f + k * 0.5f));
            Root.localRotation = PalmMotion.Rot(PalmMotion.Turn(0f, AsideSide * (k * Mathf.PI * 4f - 0.6f * k), 0f));
            Root.localScale = Vector3.one * Mathf.Max(0.01f, 1f - fade);
            body.localRotation = PalmMotion.Rot(PalmMotion.Turn(bow * 0.75f, 0f, 0f));

            float down = AsidePinched ? PalmMotion.Out((all - 0.05f) / 0.08f) : 0f;
            for (int j = 0; j < 2; j++)
            {
                int s = j == 1 ? 1 : -1;
                var at = new Vector3(s * Mathf.Lerp(1.5f, 0.75f, k), Mathf.Lerp(1.5f, 0.8f, k), 0.35f);
                at = Vector3.Lerp(at, new Vector3(s * 1.15f, 0.75f, 0.3f), down * (1f - k));
                SetPalm(j, at, Mathf.Lerp(1f, 0.42f, Mathf.Max(down, k)), 0f, 0f);
                SetArm(j, new Vector3(at.x / S, at.y / S, 0.1f));
            }
            if (AsidePinched) PosePinched(all);
            return fade < 1f;
        }

        private void PosePinched(float t)
        {
            bool off = t > PalmMotion.PinchHold;
            float grip = PalmMotion.Out(t / 0.09f), w = off ? PalmMotion.Boing(t - PalmMotion.PinchHold) : 0f;
            float u = off ? w * 0.18f : 0.42f * grip;
            for (int j = 0; j < 2; j++)
            {
                int s = j == 1 ? 1 : -1;
                cheeks[j].gameObject.SetActive(true);
                cheeks[j].localPosition = PalmMotion.Pos(new Vector3(s * (0.27f + u * 0.6f), -0.16f, 0.12f));
                cheeks[j].localScale = new Vector3(1.2f + u * 2.6f, 1.4f - u * 0.4f, 1.1f);
            }
            head.localScale = new Vector3(1f, 1f + w * 0.14f, 1f);
            headMesh.sharedMesh = off ? (boss ? look.BossHead : look.Head) : boss ? look.BossHeadSquint : look.HeadSquint;
        }

        private void SetPalm(int j, Vector3 at, float scale, float yaw, float roll)
        {
            Palms[j].localPosition = PalmMotion.Pos(at);
            Palms[j].localRotation = PalmMotion.Rot(PalmMotion.Turn(0f, yaw, roll));
            Palms[j].localScale = Vector3.one * scale;
        }

        //  어깨에서 손까지 소매를 늘인다.
        private void SetArm(int j, Vector3 hand)
        {
            var from = PalmMotion.Pos(new Vector3(j == 1 ? 0.2f : -0.2f, 0.72f, 0f));
            var to = PalmMotion.Pos(hand);
            var d = to - from;
            arms[j].localPosition = (from + to) * 0.5f;
            arms[j].localScale = new Vector3(1f, Mathf.Max(0.01f, d.magnitude), 1f);
            arms[j].localRotation = Quaternion.FromToRotation(Vector3.up, d);
        }
    }
}
