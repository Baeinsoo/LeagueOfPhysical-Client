using LOP.TriGrab.Brick;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 별 뿅망치 하나. 바닥에 짚고 있다가 바깥으로 돌려 작은 장독을 후려친다. 등의 별이 충전, 내 망치만 빛·잔상을 단다.
    /// 자리는 탑 뿌리 좌표. 손잡이는 몸이 다 움직인 뒤 <see cref="PlaceHandle"/>로 두 손에 맞춘다.
    /// </summary>
    public sealed class BrickJarMaul
    {
        private const float EndBase = 0.30f, EndSquash = 2.3f;
        private const int TrailSteps = 18;
        private const float StickWidth = 1.45f, WrapWidth = 1.28f;

        /// <summary>감은 자루 한가운데에서 쥔 손의 자리(<see cref="ChibiHandSpots"/>)까지. 자루가 굵어 손안에 다 안 들어오므로 손바닥이 겉면에 닿게 둔다.</summary>
        public const float GripRadius = 0.047f * StickWidth * WrapWidth - 0.012f;
        private static readonly int GlowId = Shader.PropertyToID("_Glow"), TintId = Shader.PropertyToID("_FxTint"), BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Color StarHot = new Color(1f, 0.74f, 0.20f);
        private static readonly Color StarCold = BrickWallLook.Hex("#ff6a14"), StarWarm = BrickWallLook.Hex("#ffc531");
        private static readonly Vector3 StarSize = new Vector3(0.066f, 0.066f, 0.085f);

        /// <summary>한 프레임에 망치를 어떻게 놓을지.</summary>
        public struct Pose
        {
            public float Time, Dt;
            /// <summary>쾅 직전에 숨을 더 멈추는 시간. 그동안 망치도 눌러 붙어 있는다.</summary>
            public float Hold;
            /// <summary>마지막으로 휘두른 뒤 흐른 시간과 그 결과.</summary>
            public float Since;
            public int Side;
            public bool Ok, Mega, Big, LongStun;
            public bool Stunned, Done;
            /// <summary>지금 맨 아래가 큰 장독인가.</summary>
            public bool BigFront;
            public int Charge;
            /// <summary>다 모아야 하는 별 수와, 쇠테를 두른 정도(<see cref="BrickJarRead.HammerWeight"/>).</summary>
            public int Need, Weight;
            public bool Full;
            public float FuseLeft;
            /// <summary>큰 장독 시범: 다가간 정도와 톡 치는 정도(0~1).</summary>
            public float DemoNear, DemoTap;
            /// <summary>다 허문 뒤 흔드는 망치가 따라갈 몸의 자리·방향.</summary>
            public Vector3 BodyAt;
            public Quaternion BodyTurn;
        }

        private readonly Transform head, stick, knob, halo, rays, trail, flash;
        private readonly Transform[] ends = new Transform[2];
        private readonly Transform[] stars = new Transform[BrickConfig.MaxCharge];
        private readonly Renderer[] starRenderers = new Renderer[BrickConfig.MaxCharge];
        private readonly float[] starLit = new float[BrickConfig.MaxCharge], starPop = new float[BrickConfig.MaxCharge];
        private readonly Transform[] bands = new Transform[BrickJarTiming.TopWeight * 2];
        private readonly Renderer[] body;
        private readonly Renderer trailRenderer, flashRenderer;
        private readonly bool mine;
        private readonly Mesh trailMesh;
        private readonly Vector3[] trailPoints;
        private readonly Color[] trailColors;
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private Vector3 at, swingFrom, flashAt;
        private float scale = 1f, scaleSpeed, heavy, headOut, haloAmount, flashFrom = -9f, flashSize, bodyGlow;

        private int weight, laidStars;

        public BrickJarMaul(BrickJarLook look, Transform stage, bool mine, bool shadows)
        {
            this.mine = mine;
            Material pink = look.Plain("#ff7198", "#c04a8c", 0.15f), butter = look.Plain("#ffdc65", "#e8a04e", 0.12f), milk = look.Plain("#fff3dc", "#dcb6c4", 0.1f);
            head = Node("Hammer", stage);
            Transform Part(string name, Transform parent, Mesh mesh, Material material)
            {
                var go = BrickWallLook.MeshObject(name, parent, mesh, material, Vector3.zero, Quaternion.identity, Vector3.one);
                if (shadows) BrickWallLook.ShadowsOn(go, true, true);
                return go.transform;
            }
            body = new Renderer[5];
            var barrel = Part("Body", head, look.HammerBody, pink);
            barrel.localRotation = Quaternion.Euler(0f, 0f, 90f);
            body[0] = barrel.GetComponent<Renderer>();
            for (int k = 0; k < 2; k++)
            {
                ends[k] = Node("End", head);
                ends[k].localRotation = Quaternion.Euler(0f, 0f, k == 0 ? 90f : -90f);
                body[1 + k * 2] = Part("Bellows", ends[k], look.HammerBellows, butter).GetComponent<Renderer>();
                var cap = Part("Cap", ends[k], look.HammerCap, pink);
                cap.localPosition = Vector3.up * 0.25f;
                body[2 + k * 2] = cap.GetComponent<Renderer>();
                var face = Part("CapStar", ends[k], look.Star, milk);
                face.localPosition = Vector3.up * 0.43f;
                face.localRotation = Quaternion.Euler(90f, 0f, 0f);
                face.localScale = new Vector3(0.30f, 0.30f, 0.12f);
            }
            for (int i = 0; i < stars.Length; i++)
            {
                stars[i] = Part("ChargeStar", head, look.Star, milk);
                stars[i].localScale = StarSize;
                starRenderers[i] = stars[i].GetComponent<Renderer>();
            }
            LayStars(BrickConfig.FullCharge);
            var iron = look.Plain("#5d6884", "#2c2f4c", 0.55f);
            for (int i = 0; i < bands.Length; i++)
            {
                //  앞 두 줄은 몸통에, 뒤 두 줄은 양 끝에.
                bool onBody = i < 2;
                bands[i] = Part("Band", onBody ? head : ends[i - 2], look.HammerBand, iron);
                if (onBody) bands[i].localRotation = Quaternion.Euler(0f, 0f, 90f);
                bands[i].localPosition = onBody ? Vector3.right * ((i * 2 - 1) * 0.30f) : Vector3.up * 0.27f;
                bands[i].localScale = Vector3.zero;
            }
            stick = Part("Handle", stage, look.Stick, look.Toon(BrickWallLook.Hex("#fff3dc")));
            for (int i = 0; i < 2; i++)
            {
                var wrap = Part("Wrap", stick, look.Stick, i == 0 ? pink : butter);
                wrap.localPosition = Vector3.up * (i == 0 ? 0.06f : 0.30f);
                wrap.localScale = new Vector3(WrapWidth, i == 0 ? 0.24f : 0.03f, WrapWidth);
            }
            knob = Part("Knob", stage, look.Knob, look.Plain("#ff7198", "#8a5a9a", 0.3f));
            at = BrickJarPath.Rest(1);
            if (!mine) return;

            halo = BrickWallLook.MeshObject("Halo", stage, look.Quad, look.Halo, Vector3.zero, Quaternion.identity, Vector3.zero).transform;
            rays = BrickWallLook.MeshObject("Rays", stage, look.Quad, look.RayGlow, Vector3.zero, Quaternion.identity, Vector3.zero).transform;
            flash = BrickWallLook.MeshObject("Flash", stage, look.Rays, look.RayGlow, Vector3.zero, Quaternion.identity, Vector3.one).transform;
            flashRenderer = flash.GetComponent<Renderer>();
            flash.gameObject.SetActive(false);
            trailPoints = new Vector3[TrailSteps * 3];
            trailColors = new Color[TrailSteps * 3];
            trailMesh = TrailMesh();
            //  색 칸도 처음부터 둔다 — 첫 스윙에서 구성이 바뀌면 그래픽 장치가 그때 다시 준비한다.
            trailMesh.SetColors(trailColors);
            trail = BrickWallLook.MeshObject("Trail", stage, trailMesh, look.Trail, Vector3.zero, Quaternion.identity, Vector3.one).transform;
            trailRenderer = trail.GetComponent<Renderer>();
            trail.gameObject.SetActive(false);
        }

        /// <summary>망치 머리의 월드 자리.</summary>
        public Vector3 HeadAt => head.position;
        /// <summary>두른 쇠테의 수.</summary>
        public int Bands => weight * 2;
        /// <summary><paramref name="i"/>번째 쇠테의 월드 자리.</summary>
        public Vector3 BandAt(int i) => bands[i].position;
        /// <summary>보이는 별의 수(시험용).</summary>
        public int StarsShown => laidStars;
        /// <summary>켜진 별의 수(시험용).</summary>
        public int StarsLit
        {
            get
            {
                int n = 0;
                foreach (float s in starLit) if (s > 0.5f) n++;
                return n;
            }
        }

        private static Transform Node(string name, Transform parent)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        /// <summary>휘두르기 시작 — 잔상이 지금 자리에서 출발한다.</summary>
        public void BeginSwing() => swingFrom = at;

        /// <summary>닿은 자리의 짧은 번쩍임(내 것만).</summary>
        public void Flash(Vector3 local, float size, float now)
        {
            flashAt = local;
            flashSize = size;
            flashFrom = now;
        }

        /// <summary>다 찬 순간 망치가 부풀고 별이 한꺼번에 튄다.</summary>
        public void FullPop()
        {
            scaleSpeed += 9f;
            for (int i = 0; i < starPop.Length; i++) starPop[i] = 1f;
        }

        public void Step(in Pose p, Quaternion eye, Vector3 eyeForward)
        {
            if (!Spending(p)) LayStars(p.Need);
            StepBands(p);
            StepScale(p);
            bool big = p.Big || p.BigFront && p.Since > 0.35f;
            float hold = p.Mega ? BrickJarTiming.OthersBoom + p.Hold - BrickJarTiming.Hit + 0.05f : 0.04f;
            var hit = BrickJarPath.HitPoint(p.Side, big, scale);
            at = Where(p, hit, hold, out float roll);

            float yaw = 0f;
            if (p.Done)
            {
                yaw = p.BodyTurn.eulerAngles.y;
                at = p.BodyAt + p.BodyTurn * new Vector3(-0.52f, BrickJarPath.Tall + 0.22f + 0.08f * Mathf.Sin(p.Time * 9f), 0.1f);
                roll = 24f;
            }
            float up = Mathf.InverseLerp(0.4f, BrickJarShape.Pedestal, at.y);
            head.localPosition = at;
            head.localRotation = Quaternion.Euler(0f, yaw, Mathf.Lerp(p.Side * 14f, 0f, up) + roll) * (p.Done ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity);
            float stretch = Stretch(p, hold);
            float size = scale * (p.Done ? 0.75f : 0.92f);
            head.localScale = new Vector3(size * (1f + stretch), size * (1f - stretch * 0.55f), size * (1f - stretch * 0.55f));
            PoseEnds(p, stretch);
            Shine(p);
            LightStars(p);
            if (!mine) return;
            StepHalo(p, eye, eyeForward);
            StepTrail(p, hit);
            StepFlash(p.Time, eye);
        }

        //  터뜨리는 한 방이 아직 안 터진 동안 — 다음에 모을 별은 터진 뒤에 놓는다.
        private static bool Spending(in Pose p) => p.Mega && p.Since < BrickJarTiming.OthersBoom + p.Hold;

        private static float Filled(in Pose p) => p.Charge / (float)Mathf.Max(1, p.Need);

        //  넷은 한 줄, 다섯·여섯은 쇠테에 안 가리게 두 줄(위 셋, 아래 둘·셋). 카메라가 위에서 내려다보므로 등에서 조금 앞으로 기울여 붙인다.
        private void LayStars(int need)
        {
            need = Mathf.Clamp(need, 1, stars.Length);
            if (need == laidStars) return;
            laidStars = need;
            const float Reach = 0.455f, Gap = 0.16f, Lean = 53f, RowLean = 12.5f;
            bool two = need > BrickConfig.FullCharge;
            int perRow = two ? 3 : need;
            for (int i = 0; i < stars.Length; i++)
            {
                stars[i].gameObject.SetActive(i < need);
                if (i >= need) continue;
                int row = i / perRow, inRow = Mathf.Min(perRow, need - row * perRow);
                float angle = (Lean + (!two ? 0f : row == 0 ? RowLean : -RowLean)) * Mathf.Deg2Rad;
                var outward = new Vector3(0f, Mathf.Sin(angle), -Mathf.Cos(angle));
                stars[i].localPosition = new Vector3((i - row * perRow - (inRow - 1) * 0.5f) * Gap, 0f, 0f) + outward * Reach;
                stars[i].localRotation = Quaternion.LookRotation(-outward, Vector3.forward);
            }
        }

        //  이어 터뜨릴수록 쇠테가 두 줄씩 조여지고, 둘째부터는 머리도 커진다.
        private void StepBands(in Pose p)
        {
            weight = Mathf.Clamp(p.Weight, 0, BrickJarTiming.TopWeight);
            heavy += (Mathf.Max(0, weight - 1) - heavy) * Mathf.Min(1f, p.Dt * 14f);
            for (int i = 0; i < bands.Length; i++)
            {
                if (i >= Bands)
                {
                    bands[i].localScale = Vector3.zero;
                    continue;
                }
                var tight = i < 2 ? new Vector3(0.475f, 0.62f, 0.475f) : new Vector3(0.50f, 0.75f, 0.50f);
                bands[i].localScale = bands[i].localScale == Vector3.zero ? tight * 1.7f
                    : Vector3.Lerp(bands[i].localScale, tight, Mathf.Min(1f, p.Dt * 16f));
            }
        }

        /// <summary>쇠테를 새로 두른 순간 망치가 움찔 부푼다.</summary>
        public void Tighten() => scaleSpeed += 6f;

        //  충전할수록 조금씩 커지고, 다 차면 부르르 떤다. 용수철처럼 넘쳤다가 자리 잡는다.
        private void StepScale(in Pose p)
        {
            float want = p.Mega && p.Since < 0.3f + p.Hold ? 1.62f : p.Full ? 1.36f + 0.05f * Mathf.Sin(p.Time * 15f) : 1f + 0.28f * Filled(p);
            want *= 1f + 0.2f * heavy;
            scaleSpeed = (scaleSpeed + (want - scale) * p.Dt * 620f) * Mathf.Exp(-p.Dt * 21f);
            scale = Mathf.Clamp(scale + scaleSpeed * p.Dt, 0.7f, 2.8f);
        }

        private Vector3 Where(in Pose p, Vector3 hit, float hold, out float roll)
        {
            const float Hit = BrickJarTiming.Hit;
            roll = 0f;
            int side = p.Side;
            float e = p.Since;
            var rest = BrickJarPath.Rest(side) + new Vector3(side * 0.5f, 0.5f, 0f) * (scale - 1f);
            if (p.Full) rest += new Vector3(Mathf.Sin(p.Time * 67f), Mathf.Sin(p.Time * 81f), 0f) * 0.012f;

            Vector3 q;
            if (e < Hit)
            {
                float k = e / Hit;
                q = Vector3.Lerp(at, hit, k * k + 0.15f) + new Vector3(side * 0.25f * Mathf.Sin(k * Mathf.PI), 0f, 0f);
            }
            else if (p.Ok && e < Hit + hold) q = hit;
            else if (p.Ok || !p.Stunned || e > 9f)
            {
                float k = Mathf.Clamp01((e - Hit - hold) / 0.2f);
                q = Vector3.Lerp(hit, rest, k * k * (3f - 2f * k)) + new Vector3(side * 0.3f, 0f, -0.2f) * Mathf.Sin(k * Mathf.PI);
            }
            else
            {
                q = BrickJarPath.Miss(e, side, hit, scale, p.LongStun, out roll);
                float grab = GrabAt(p.LongStun);
                if (e > grab) q = Vector3.Lerp(q, rest, (e - grab) / (BrickJarTiming.Stun - BrickJarTiming.Grab));
            }
            if (p.DemoNear <= 0f && p.DemoTap <= 0f) return q;
            var ready = hit + new Vector3(side * 0.42f, 0.30f, -0.1f);
            return Vector3.Lerp(Vector3.Lerp(rest, ready, p.DemoNear * p.DemoNear * (3f - 2f * p.DemoNear)), hit, p.DemoTap);
        }

        /// <summary>틀린 뒤 망치를 다시 쥐는 때.</summary>
        public static float GrabAt(bool longStun) =>
            BrickJarTiming.Grab + (longStun ? BrickJarTiming.LongStun - BrickJarTiming.Stun : 0f);

        //  날아갈 땐 길쭉해지고, 닿으면 납작 눌렸다가 되튄다.
        private static float Stretch(in Pose p, float hold)
        {
            if (!p.Ok || p.Done) return 0f;
            if (p.Since < BrickJarTiming.Hit) return 0.13f * p.Since / BrickJarTiming.Hit;
            if (p.Since >= 0.4f + p.Hold) return 0f;
            float after = p.Since - BrickJarTiming.Hit - (p.Mega ? hold * 0.6f : 0f);
            return after < 0f ? -0.27f : -0.25f * Mathf.Exp(-after * 11f) * Mathf.Cos(after * 38f);
        }

        //  찰수록 양 끝이 벌어진다.
        private void PoseEnds(in Pose p, float stretch)
        {
            float want = p.Mega && p.Since < 0.3f + p.Hold ? 0.11f : Filled(p) * 0.068f + (p.Full ? 0.035f + 0.012f * Mathf.Sin(p.Time * 21f) : 0f);
            headOut = Mathf.Lerp(headOut, want, Mathf.Min(1f, p.Dt * 18f));
            float wide = 1f + headOut * 0.7f;
            for (int k = 0; k < 2; k++)
            {
                ends[k].localPosition = Vector3.right * ((k == 0 ? -1f : 1f) * (EndBase + headOut));
                ends[k].localScale = new Vector3(wide, 1f + stretch * EndSquash, wide);
            }
        }

        private void Shine(in Pose p)
        {
            Color glow;
            if (p.Mega && p.Since < 0.3f + p.Hold) glow = new Color(1.25f, 0.62f, 0.10f) * 0.2f;
            else if (p.Full) glow = new Color(1.0f, 0.42f, 0.05f) * (0.10f + 0.05f * Mathf.Sin(p.Time * 15f));
            else glow = new Color(1.1f, 0.16f, 0.02f) * (Filled(p) * 0.12f);
            if (glow.r <= 0f && bodyGlow <= 0f) return;
            bodyGlow = glow.r;
            block.Clear();
            block.SetColor(GlowId, glow);
            foreach (var r in body) r.SetPropertyBlock(block);
        }

        //  맞힐 때마다 별 하나씩 켜지고, 남은 시간만큼 식는다.
        private void LightStars(in Pose p)
        {
            bool spending = Spending(p), blazing = p.Full || spending;
            for (int i = 0; i < stars.Length; i++)
            {
                bool on = spending || i < p.Charge;
                if (on && starLit[i] < 0.02f) starPop[i] = 1f;
                if (!on && starLit[i] <= 0f && starPop[i] <= 0f) continue;
                starPop[i] = Mathf.Max(0f, starPop[i] - p.Dt * 4.5f);
                starLit[i] = Mathf.MoveTowards(starLit[i], on ? 1f : 0f, p.Dt * (on ? 14f : 6f));
                float left = p.FuseLeft, blink = left < 0.3f ? 0.75f + 0.25f * Mathf.Sin(p.Time * 30f) : 1f;
                float weight = starLit[i] * (blazing ? 1f : (0.4f + 0.6f * left) * blink);
                var color = Color.Lerp(blazing ? StarHot : Color.Lerp(StarCold, StarWarm, left), Color.white, starPop[i]);
                color.a = weight;
                block.Clear();
                block.SetColor(TintId, color);
                block.SetColor(GlowId, color * (weight * (blazing ? 1f + 0.3f * Mathf.Sin(p.Time * 17f + i) : 0.8f) + starPop[i] * 2.5f));
                starRenderers[i].SetPropertyBlock(block);
                stars[i].localScale = StarSize * (1f + 0.12f * weight + 0.8f * starPop[i]);
            }
        }

        private void StepHalo(in Pose p, Quaternion eye, Vector3 eyeForward)
        {
            bool on = p.Full || Spending(p);
            haloAmount += ((on ? 1f : 0f) - haloAmount) * Mathf.Min(1f, p.Dt * (p.Full ? 16f : 26f));
            var behind = head.position + eyeForward * 0.75f;
            halo.SetPositionAndRotation(behind, eye);
            rays.SetPositionAndRotation(behind, eye * Quaternion.Euler(0f, 0f, p.Time * 55f));
            float beat = Mathf.Sin(p.Time * 15f);
            halo.localScale = Vector3.one * (haloAmount * (2.9f + 0.25f * beat));
            rays.localScale = Vector3.one * (haloAmount * (3.3f + 0.3f * beat));
        }

        //  망치가 지나온 길에 남는 초승달.
        private void StepTrail(in Pose p, Vector3 hit)
        {
            const float Hit = BrickJarTiming.Hit;
            float alpha = Mathf.Clamp01(1f - (p.Since - Hit) / (p.Mega ? 0.22f : 0.13f));
            bool on = p.Since < 0.3f && alpha > 0f;
            if (trail.gameObject.activeSelf != on) trail.gameObject.SetActive(on);
            if (!on) return;
            float front = Mathf.Clamp01(p.Since / Hit), back = Mathf.Clamp01((p.Since - Hit * 0.6f) / 0.16f);
            var end = hit + Vector3.right * (-p.Side * 0.2f);
            for (int i = 0; i < TrailSteps; i++)
            {
                float f = i / (TrailSteps - 1f), k = Mathf.Lerp(back, front, f);
                var q = BrickJarPath.SwingPath(swingFrom, end, p.Side, k);
                var along = (BrickJarPath.SwingPath(swingFrom, end, p.Side, k + 0.02f) - BrickJarPath.SwingPath(swingFrom, end, p.Side, k - 0.02f)).normalized;
                var across = new Vector3(-along.y, along.x, 0f) * (0.46f * scale * Mathf.Pow(f, 0.8f));
                q.z -= 0.25f;
                trailPoints[i * 3] = q + across;
                trailPoints[i * 3 + 1] = q;
                trailPoints[i * 3 + 2] = q - across;
                trailColors[i * 3] = trailColors[i * 3 + 2] = new Color(1f, 1f, 1f, 0f);
                trailColors[i * 3 + 1] = new Color(1f, 1f, 1f, f * f * Mathf.Min(1f, (1f - f) * 4f) * alpha);
            }
            trailMesh.SetVertices(trailPoints);
            trailMesh.SetColors(trailColors);
            block.Clear();
            block.SetColor(BaseColorId, p.Mega ? new Color(2.0f, 1.0f, 0.5f, 0.7f)
                : Color.Lerp(new Color(1.2f, 0.85f, 0.8f, 0.4f), new Color(1.7f, 0.75f, 0.5f, 0.55f), Filled(p)));
            trailRenderer.SetPropertyBlock(block);
        }

        private static Mesh TrailMesh()
        {
            var triangles = new int[(TrailSteps - 1) * 12];
            for (int i = 0, t = 0; i < TrailSteps - 1; i++)
                for (int half = 0; half < 2; half++)
                {
                    int p = i * 3 + half;
                    triangles[t++] = p;
                    triangles[t++] = p + 3;
                    triangles[t++] = p + 1;
                    triangles[t++] = p + 1;
                    triangles[t++] = p + 3;
                    triangles[t++] = p + 4;
                }
            var mesh = new Mesh { name = "HammerTrail", hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            mesh.vertices = new Vector3[TrailSteps * 3];
            mesh.uv = new Vector2[TrailSteps * 3];
            mesh.triangles = triangles;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 12f);
            return mesh;
        }

        private void StepFlash(float now, Quaternion eye)
        {
            float k = (now - flashFrom) / 0.13f;
            bool on = k >= 0f && k < 1f;
            if (flash.gameObject.activeSelf != on) flash.gameObject.SetActive(on);
            if (!on) return;
            flash.localPosition = flashAt;
            flash.rotation = eye * Quaternion.Euler(0f, 0f, flashSize * 170f);
            flash.localScale = Vector3.one * (flashSize * (0.55f + 0.75f * (1f - (1f - k) * (1f - k))));
            block.Clear();
            block.SetColor(BaseColorId, new Color(2.4f, 1.9f, 1f, 1f - k * k));
            flashRenderer.SetPropertyBlock(block);
        }

        /// <summary>
        /// 자루를 손과 머리 사이에 놓는다(월드). <paramref name="grab"/>이 0이면 손을 놓아 자루가 머리에 매달린다.
        /// </summary>
        public void PlaceHandle(Vector3 hands, float grab)
        {
            var top = head.position;
            var axis = (top - hands).normalized;
            var end = Vector3.Lerp(head.TransformPoint(new Vector3(0f, -1.05f, 0f)), hands - axis * 0.24f, grab);
            end.y = Mathf.Max(end.y, 0.08f);
            stick.SetPositionAndRotation(end, Quaternion.FromToRotation(Vector3.up, top - end));
            stick.localScale = new Vector3(StickWidth, Vector3.Distance(end, top), StickWidth);
            knob.position = end;
        }

        public void Destroy()
        {
            BrickWallLook.Kill(trailMesh);
        }
    }
}
