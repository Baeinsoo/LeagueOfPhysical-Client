using System;
using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>벽 허물기 그림 사건 — 뒤에 소리가 이 자리에 붙는다(<see cref="BrickWallTowersView.Fx"/>).</summary>
    public enum BrickWallFxKind
    {
        /// <summary>망치가 맞혔다(벽돌이든 방해 상자든). 금·깨짐보다 먼저 온다.</summary>
        Hit,
        /// <summary>방해 상자 첫 방 — 금이 갔다.</summary>
        Crack,
        /// <summary>벽돌(또는 방해 상자 둘째 방)이 깨졌다.</summary>
        Break,
        /// <summary>틀렸다.</summary>
        Miss,
        /// <summary>마지막 벽돌까지 다 허물었다.</summary>
        Finish,
        /// <summary>틀린 뒤 기절이 시작됐다 — "띠용~"이 뜨는 때(틀림보다 0.17초 늦게).</summary>
        Stun,
        /// <summary>선수 입장 때 하늘에서 떨어진 탑이 받침대에 닿았다. Mine이면 내 탑.</summary>
        TowerLand,
    }

    public struct BrickWallFxEvent
    {
        public BrickWallFxKind Kind;
        public string EntityId;
        /// <summary>내 선수의 일인가(남의 것은 작게·조용히).</summary>
        public bool Mine;
        public int Dir;
        /// <summary>망치가 닿은 자리(월드).</summary>
        public Vector3 Position;
        /// <summary>방해 상자였나(배포 사이 낡은 서버가 아직 보낼 수 있다).</summary>
        public bool Junk;
    }

    /// <summary>
    /// 깨짐 조각(시안 v5 fxBreak/fxCrack/fxFinish): 돌 덩어리 · 글자 없는 검은 판 조각 · 잉크색 부스러기 · 먼지 · 색종이.
    /// 조각은 망치가 친 반대쪽으로 튀고 바닥에서 튕긴다. 시작은 벽돌 부피 안쪽이라 얼굴판 앞으로 나오지 않는다.
    /// 종류마다 상한이 있어 빠르게 연달아 깨도 늘지 않는다 — 넘치면 가장 오래된 조각을 다시 쓴다.
    /// 시안은 유니티의 두 배 크기라 거리·속도·중력은 반으로 옮겼다(시간은 그대로).
    /// </summary>
    public sealed class BrickWallFx : IDisposable
    {
        public enum Kind { Chunk, Plate, Bit, Puff, Confetti, Spark }

        /// <summary>종류별 상한(동시에 살아 있는 조각 수).</summary>
        public static readonly int[] Caps = { 48, 18, 36, 24, 120, 24 };
        public static int MaxLive
        {
            get
            {
                int n = 0;
                foreach (int c in Caps) n += c;
                return n;
            }
        }

        private const float Gravity = 9f, ConfettiGravity = 3.5f;
        private static readonly float Floor = BrickWallArenaDecor.CourtY + 0.06f;
        private static readonly Color[] ConfettiColors =
        {
            new Color(1f, 0.30f, 0.43f), new Color(1f, 0.82f, 0.25f), new Color(0.30f, 0.79f, 0.94f),
            new Color(0.24f, 0.86f, 0.52f), new Color(0.78f, 0.49f, 1f), Color.white,
        };
        private static readonly Color PlateDark = new Color(0.106f, 0.086f, 0.157f);
        private static readonly Color JunkBits = new Color(0.851f, 0.651f, 0.416f);
        private static readonly Color StoneDust = new Color(0.937f, 0.886f, 0.8f);
        private static readonly Color JunkDust = new Color(0.851f, 0.706f, 0.541f);
        private static readonly Color SparkColor = new Color(1f, 0.965f, 0.753f);

        public sealed class Piece
        {
            public Kind Kind;
            public Transform T;
            public Renderer R;
            public Vector3 V, W, BaseScale;
            public float Delay, Age, Life, Size, Alpha = 1f;
            public Color Tint = Color.white;
            public bool Active;
            public int Order;
        }

        private readonly GameObject root;
        private readonly List<Piece>[] live = new List<Piece>[Caps.Length];
        private readonly Stack<Piece>[] free = new Stack<Piece>[Caps.Length];
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private readonly Material stoneMat, crateMat, plateMat, bitMat, puffMat, confettiMat;
        private readonly Texture2D stoneTex, crateTex, puffTex;
        private readonly Mesh chunkMesh, quadMesh;
        private uint noise;
        private int order;

        public BrickWallFx(Transform parent, uint seed = 98765u)
        {
            noise = seed;
            root = CardRushDraw.Node("BrickWallFx", parent);
            for (int i = 0; i < live.Length; i++)
            {
                live[i] = new List<Piece>();
                free[i] = new Stack<Piece>();
            }
            stoneTex = BrickWallLook.StoneSpeckle();
            crateTex = BrickWallLook.CrateSpeckle();
            stoneMat = BrickWallLook.Toon("BrickWallFx_Stone", BrickWallLook.Stone, stoneTex);
            crateMat = BrickWallLook.Toon("BrickWallFx_Crate", BrickWallLook.Crate, crateTex);
            plateMat = CardRushDraw.Opaque("BrickWallFx_Plate", Color.white);
            bitMat = BrickWallLook.Unlit("BrickWallFx_Bit", Color.white);
            confettiMat = BrickWallLook.Unlit("BrickWallFx_Confetti", Color.white);
            if (confettiMat.HasProperty("_Cull")) confettiMat.SetFloat("_Cull", 0f);   //  종잇조각은 양면
            puffTex = PuffTexture();
            puffMat = CardRushDraw.Transparent("BrickWallFx_Puff", Color.white);
            if (puffMat.HasProperty("_BaseMap")) puffMat.SetTexture("_BaseMap", puffTex);
            puffMat.mainTexture = puffTex;
            chunkMesh = IcosahedronMesh();
            quadMesh = QuadMesh();
        }

        public GameObject Root => root;
        public int Made { get; private set; }

        public int Live
        {
            get
            {
                int n = 0;
                foreach (var l in live) n += l.Count;
                return n;
            }
        }

        public int LiveOf(Kind kind) => live[(int)kind].Count;
        public IReadOnlyList<Piece> Pieces(Kind kind) => live[(int)kind];

        // ---------------------------------------------------------------- 터뜨리기

        /// <summary>
        /// 맨 아래 벽돌이 깨졌다. <paramref name="frame"/>은 탑 틀(원점 = 탑 바닥 가운데, +z = 바깥).
        /// 남의 탑(<paramref name="mine"/> false)은 조각을 덜 낸다.
        /// </summary>
        public void Break(Vector3 towerPos, Quaternion frame, int dir, bool junk, Color ink, bool mine)
        {
            int sg = BrickWallHammerPose.Side(dir);
            bool up = BrickWallHammerPose.IsUp(dir);
            float yC = BrickWallLayout.BrickCenterY(0), delay = BrickWallHammerPose.HitSeconds;
            float w = BrickWallLayout.BrickW, h = BrickWallLayout.BrickH, d = BrickWallLayout.BrickD;

            int chunks = mine ? 7 : 4;
            for (int i = 0; i < chunks; i++)
            {
                float r = 0.08f + Rand() * 0.085f;
                var local = new Vector3((i / (float)(chunks - 1) - 0.5f) * w * 0.8f, yC + (Rand() - 0.5f) * h * 0.6f, (Rand() - 0.5f) * d * 0.6f);
                float speed = 3f + Rand() * 2.5f;
                var v = new Vector3(BrickWallLayout.LateralX(sg * speed), (up ? 2.5f : 0.5f) + Rand() * 1.75f, (Rand() - 0.6f) * 0.9f);
                var p = Spawn(Kind.Chunk, towerPos + frame * local, frame * v, Spin(8f), 1.3f, delay);
                p.R.sharedMaterial = junk ? crateMat : stoneMat;
                p.BaseScale = new Vector3(r * (1f + Rand() * 0.6f), r * (0.7f + Rand() * 0.5f), r * (1f + Rand() * 0.4f));
                p.T.localScale = p.BaseScale;
            }

            int plates = mine ? 3 : 2;
            for (int i = 0; i < plates; i++)
            {
                var local = new Vector3((i - (plates - 1) * 0.5f) * 0.3f, yC + (Rand() - 0.5f) * 0.1f, d * 0.5f - 0.2f);
                var v = new Vector3(BrickWallLayout.LateralX(sg * (3.5f + Rand() * 2f)), (up ? 2f : 0.75f) + Rand(), 0.1f + Rand() * 0.25f);
                var p = Spawn(Kind.Plate, towerPos + frame * local, frame * v, Spin(7f), 1.1f, delay);
                p.R.sharedMaterial = junk ? crateMat : plateMat;
                //  풀에서 다시 쓴 조각엔 앞서 칠한 검은색이 남아 있다 — 상자 조각이면 지운다.
                if (!junk) CardRushDraw.Tint(p.R, block, PlateDark, 1f);
                else p.R.SetPropertyBlock(null);
                p.BaseScale = new Vector3(0.25f + Rand() * 0.175f, 0.125f + Rand() * 0.1f, 0.025f);
                p.T.localScale = p.BaseScale;
                p.T.rotation = frame;
            }

            int bits = mine ? 6 : 3;
            var bitColor = junk ? JunkBits : ink;
            for (int i = 0; i < bits; i++)
            {
                var local = new Vector3(BrickWallLayout.LateralX(sg * 0.2f), yC, 0f);
                var v = new Vector3(BrickWallLayout.LateralX(sg * (2f + Rand() * 3f)), (up ? 1.5f : 0f) + Rand() * 2f, (Rand() - 0.5f) * 1f);
                var p = Spawn(Kind.Bit, towerPos + frame * local, frame * v, new Vector3(9f, 7f, 5f), 0.7f, delay);
                CardRushDraw.Tint(p.R, block, bitColor, 1f);
                p.BaseScale = Vector3.one * 0.07f;
                p.T.localScale = p.BaseScale;
            }

            //  먼지는 망치가 친 옆면 바깥에서 망치 쪽으로 퍼진다 — 얼굴판에 안 걸치게 옆면보다 바깥에서 시작.
            var hit = BrickWallHammerPose.HitPoint(dir);
            Dust(towerPos, frame, new Vector3(BrickWallLayout.LateralX(-sg * (w * 0.5f + BrickWallHammerPose.SideGap + 0.2f)), hit.y, 0.15f),
                -sg, junk ? JunkDust : StoneDust, mine ? 5 : 3, mine ? 0.5f : 0.38f);
        }

        /// <summary>방해 상자 첫 방: 옆면에서 작은 나뭇조각 넷과 먼지(망치 쪽으로).</summary>
        public void Crack(Vector3 towerPos, Quaternion frame, int dir, bool mine)
        {
            int sg = BrickWallHammerPose.Side(dir);
            var hit = BrickWallHammerPose.HitPoint(dir);
            for (int i = 0; i < 4; i++)
            {
                var local = new Vector3(hit.x * 0.85f, hit.y, 0.15f);
                var v = new Vector3(BrickWallLayout.LateralX(-sg * (0.5f + Rand())), 1f + Rand(), Rand() * 0.5f);
                var p = Spawn(Kind.Chunk, towerPos + frame * local, frame * v, Vector3.one * 8f, 0.6f, BrickWallHammerPose.HitSeconds);
                p.R.sharedMaterial = crateMat;
                p.BaseScale = Vector3.one * (0.04f + Rand() * 0.035f);
                p.T.localScale = p.BaseScale;
            }
            Dust(towerPos, frame, new Vector3(BrickWallLayout.LateralX(-sg * (BrickWallLayout.BrickW * 0.5f + BrickWallHammerPose.SideGap + 0.15f)), hit.y, 0.15f),
                -sg, JunkDust, mine ? 3 : 2, 0.4f);
        }

        /// <summary>
        /// 틀렸을 때 망치가 벽돌 옆면에 튕기는 불꽃: 옆면에서 바깥(망치 쪽)으로만 튄다 — 얼굴판 앞으로 오지 않는다.
        /// </summary>
        public void Sparks(Vector3 towerPos, Quaternion frame, int dir, bool mine)
        {
            int sg = BrickWallHammerPose.Side(dir);
            var hit = BrickWallHammerPose.HitPoint(dir);
            float side = BrickWallLayout.BrickW * 0.5f + 0.08f;
            int n = mine ? 8 : 4;
            for (int i = 0; i < n; i++)
            {
                var local = new Vector3(BrickWallLayout.LateralX(-sg * side), hit.y + (Rand() - 0.5f) * 0.1f, 0.15f);
                float a = (i / (float)n - 0.5f) * Mathf.PI * 0.9f + (Rand() - 0.5f) * 0.3f;
                float speed = 2f + Rand() * 1.5f;
                var v = new Vector3(BrickWallLayout.LateralX(-sg * Mathf.Cos(a) * speed), Mathf.Sin(a) * speed + 0.5f, Rand() * 0.6f);
                var p = Spawn(Kind.Spark, towerPos + frame * local, frame * v, Vector3.zero, 0.2f + Rand() * 0.08f, BrickWallHammerPose.HitSeconds);
                CardRushDraw.Tint(p.R, block, SparkColor, 1f);
                //  날아가는 쪽으로 길쭉한 줄.
                p.T.rotation = Quaternion.LookRotation(frame * v);
                p.BaseScale = new Vector3(0.025f, 0.025f, 0.13f);
                p.T.localScale = p.BaseScale;
            }
        }

        /// <summary>
        /// 선수 입장 때 탑이 받침대에 닿은 흙먼지(시안 puff 0.4 위로, 크기 1.5의 반). 시안은 벽돌 앞에서 터지지만
        /// 맨 아래 얼굴판을 가리지 않게 받침대 윗면 양옆 가장자리에서 바깥·위로 퍼뜨린다.
        /// </summary>
        public void TowerLand(Vector3 towerPos, Quaternion frame, bool mine)
        {
            int n = mine ? 5 : 3;
            for (int i = 0; i < n; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                var local = new Vector3(side * (BrickWallLayout.BrickW * 0.5f + TowerDustOut + Rand() * 0.1f), BrickWallLayout.PedestalH + 0.05f, (Rand() - 0.5f) * 0.3f);
                var v = new Vector3(side * (0.3f + Rand() * 0.4f), 0.2f + Rand() * 0.6f, (Rand() - 0.3f) * 0.6f);
                var p = Spawn(Kind.Puff, towerPos + frame * local, frame * v, Vector3.zero, 0.32f + Rand() * 0.15f, 0f);
                p.Size = TowerDustSize;
                p.Tint = TowerDust;
                CardRushDraw.Tint(p.R, block, TowerDust, 0.8f);
                p.T.localScale = Vector3.one * TowerDustSize * 0.5f;
            }
        }

        /// <summary>입장 착지 먼지 크기, 벽돌 옆면에서 바깥으로 띄운 거리(m).</summary>
        public const float TowerDustSize = 0.75f, TowerDustOut = 0.25f;
        private static readonly Color TowerDust = new Color(0.851f, 0.784f, 0.706f);

        /// <summary>
        /// 콤보 10 이상 깨짐: 망치 머리 자리에서 작은 불씨가 바깥·위로 오른다(시안 puff — 크기·속도는 반, 번쩍임 없이 작게).
        /// 옆면 바깥(망치 자리)에서 시작해 바깥으로만 가므로 얼굴판에 걸치지 않는다.
        /// </summary>
        public void Ember(Vector3 towerPos, Quaternion frame, int dir, bool purple, bool mine)
        {
            int sg = BrickWallHammerPose.Side(dir);
            var hit = BrickWallHammerPose.HitPoint(dir) + Vector3.up * 0.05f;
            var tint = purple ? EmberPurple : EmberOrange;
            int n = mine ? 3 : 1;
            float size = mine ? 0.35f : 0.25f;
            for (int i = 0; i < n; i++)
            {
                var at = hit + new Vector3(BrickWallLayout.LateralX(-sg * Rand() * 0.075f), (Rand() - 0.5f) * 0.15f, (Rand() - 0.5f) * 0.15f);
                var v = new Vector3(BrickWallLayout.LateralX(-sg * 0.3f * (0.5f + Rand())), 0.7f + Rand() * 0.6f, (Rand() - 0.3f) * 0.6f);
                var p = Spawn(Kind.Puff, towerPos + frame * at, frame * v, Vector3.zero, 0.32f + Rand() * 0.15f, BrickWallHammerPose.HitSeconds);
                p.Size = size;
                p.Tint = tint;
                CardRushDraw.Tint(p.R, block, tint, 0.8f);
                p.T.localScale = Vector3.one * size * 0.5f;
            }
        }

        private static readonly Color EmberOrange = new Color(1f, 0.541f, 0.239f);
        private static readonly Color EmberPurple = new Color(0.78f, 0.49f, 1f);

        /// <summary>완주 색종이: 내 자리 위로 터져 천천히 내려온다(남의 것은 적게).</summary>
        public void Confetti(Vector3 towerPos, Quaternion frame, bool mine)
        {
            int n = mine ? 70 : 28;
            for (int i = 0; i < n; i++)
            {
                var local = new Vector3((Rand() - 0.5f) * 1.25f, BrickWallLayout.PedestalH + 0.75f + Rand() * 0.5f, 0.3f + Rand() * 0.5f);
                var v = new Vector3((Rand() - 0.5f) * 3f, 2.5f + Rand() * 2.5f, (Rand() - 0.2f) * 2.5f);
                var p = Spawn(Kind.Confetti, towerPos + frame * local, frame * v, new Vector3(Rand() * 9f, Rand() * 9f, Rand() * 9f), 2.4f + Rand(), 0f);
                CardRushDraw.Tint(p.R, block, ConfettiColors[i % ConfettiColors.Length], 1f);
                p.BaseScale = new Vector3(0.08f, 0.045f, 1f);
                p.T.localScale = p.BaseScale;
            }
        }

        private void Dust(Vector3 towerPos, Quaternion frame, Vector3 local, int screenSide, Color tint, int count, float size)
        {
            for (int i = 0; i < count; i++)
            {
                var at = local + new Vector3(BrickWallLayout.LateralX(screenSide * Rand() * 0.15f), (Rand() - 0.5f) * 0.15f, (Rand() - 0.5f) * 0.15f);
                var v = new Vector3(BrickWallLayout.LateralX(screenSide * 0.8f * (0.5f + Rand())), 0.2f + Rand() * 0.6f, (Rand() - 0.3f) * 0.6f);
                var p = Spawn(Kind.Puff, towerPos + frame * at, frame * v, Vector3.zero, 0.32f + Rand() * 0.15f, BrickWallHammerPose.HitSeconds);
                p.Size = size;
                p.Tint = tint;
                CardRushDraw.Tint(p.R, block, tint, 0.8f);
                p.T.localScale = Vector3.one * size * 0.5f;
            }
        }

        // ---------------------------------------------------------------- 한 프레임

        /// <summary>조각을 한 프레임 움직인다. <paramref name="facing"/>은 먼지가 볼 카메라 방향(없으면 그대로).</summary>
        public void Step(float dt, Quaternion? facing = null)
        {
            for (int k = 0; k < live.Length; k++)
            {
                var list = live[k];
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var p = list[i];
                    if (p.Delay > 0f)
                    {
                        p.Delay -= dt;
                        if (p.R.enabled) p.R.enabled = false;
                        continue;
                    }
                    if (!p.R.enabled) p.R.enabled = true;
                    p.Age += dt;
                    switch (p.Kind)
                    {
                        case Kind.Puff: StepPuff(p, dt, facing); break;
                        case Kind.Confetti: StepConfetti(p, dt); break;
                        default: StepFlying(p, dt); break;
                    }
                    if (p.Age > p.Life) Release(p, i);
                }
            }
        }

        private static void StepFlying(Piece p, float dt)
        {
            p.V.y -= Gravity * dt;
            var pos = p.T.position + p.V * dt;
            if (pos.y < Floor && p.V.y < 0f)
            {
                pos.y = Floor;
                p.V = new Vector3(p.V.x * 0.7f, -p.V.y * 0.35f, p.V.z * 0.7f);
                p.W *= 0.6f;
            }
            p.T.position = pos;
            p.T.rotation = Quaternion.Euler(p.W * (dt * Mathf.Rad2Deg)) * p.T.rotation;
            float fade = p.Age > p.Life - 0.25f ? Mathf.Max(0f, (p.Life - p.Age) / 0.25f) : 1f;
            p.T.localScale = p.BaseScale * fade;
        }

        private void StepPuff(Piece p, float dt, Quaternion? facing)
        {
            p.V *= Mathf.Max(0f, 1f - dt * 3f);
            p.T.position += p.V * dt;
            float k = Mathf.Clamp01(p.Age / p.Life);
            p.T.localScale = Vector3.one * (p.Size * (0.5f + k * 0.9f));
            if (facing.HasValue) p.T.rotation = facing.Value;
            p.Alpha = 0.8f * (1f - k);
            CardRushDraw.Tint(p.R, block, p.Tint, p.Alpha);
        }

        private static void StepConfetti(Piece p, float dt)
        {
            p.V.y -= ConfettiGravity * dt;
            p.V *= Mathf.Max(0f, 1f - dt * 1.6f);
            var pos = p.T.position + p.V * dt;
            if (pos.y < BrickWallArenaDecor.CourtY + 0.025f) pos.y = BrickWallArenaDecor.CourtY + 0.025f;
            p.T.position = pos;
            p.T.rotation = Quaternion.Euler(p.W * (dt * Mathf.Rad2Deg)) * p.T.rotation;
        }

        /// <summary>조각 반지름(먼지는 지금 크기의 반). 시험이 얼굴판과의 거리를 잰다.</summary>
        public static float Radius(Piece p)
        {
            if (p.Kind == Kind.Puff) return p.T.localScale.x * 0.5f;
            var s = p.T.localScale;
            float longest = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
            return p.Kind == Kind.Chunk ? longest : p.Kind == Kind.Spark ? longest * 0.5f : Mathf.Max(s.x, s.y) * 0.5f;
        }

        // ---------------------------------------------------------------- 풀

        private Piece Spawn(Kind kind, Vector3 at, Vector3 v, Vector3 w, float life, float delay)
        {
            int k = (int)kind;
            Piece p;
            if (free[k].Count > 0) p = free[k].Pop();
            else if (made[k] < Caps[k]) p = Create(kind);
            else
            {
                //  상한에 닿았다 — 가장 오래된 조각을 다시 쓴다.
                p = live[k][0];
                live[k].RemoveAt(0);
            }
            p.Active = true;
            p.Order = order++;
            p.V = v;
            p.W = w;
            p.Age = 0f;
            p.Life = life;
            p.Delay = delay;
            p.Alpha = 1f;
            p.T.position = at;
            p.T.rotation = Quaternion.Euler(Rand() * 360f, Rand() * 360f, Rand() * 360f);
            p.R.enabled = delay <= 0f;
            if (!p.T.gameObject.activeSelf) p.T.gameObject.SetActive(true);
            live[k].Add(p);
            return p;
        }

        private readonly int[] made = new int[Caps.Length];

        private Piece Create(Kind kind)
        {
            Mesh mesh = kind == Kind.Chunk ? chunkMesh : quadMesh;
            Material mat = kind switch
            {
                Kind.Chunk => stoneMat,
                Kind.Plate => plateMat,
                Kind.Bit => bitMat,
                Kind.Spark => bitMat,
                Kind.Puff => puffMat,
                _ => confettiMat,
            };
            GameObject go;
            if (kind == Kind.Plate || kind == Kind.Bit || kind == Kind.Spark)
            {
                go = CardRushDraw.Box(kind.ToString(), root.transform, Vector3.zero, Vector3.one, mat);
            }
            else
            {
                go = BrickWallLook.MeshObject(kind.ToString(), root.transform, mesh, mat, Vector3.zero, Quaternion.identity, Vector3.one);
            }
            made[(int)kind]++;
            Made++;
            return new Piece { Kind = kind, T = go.transform, R = go.GetComponent<Renderer>() };
        }

        private void Release(Piece p, int index)
        {
            live[(int)p.Kind].RemoveAt(index);
            p.Active = false;
            p.R.enabled = false;
            free[(int)p.Kind].Push(p);
        }

        // ---------------------------------------------------------------- 도우미

        private Vector3 Spin(float max) => new Vector3((Rand() - 0.5f) * 2f * max, (Rand() - 0.5f) * 2f * max, (Rand() - 0.5f) * 2f * max);

        /// <summary>0~1 결정적 난수(같은 씨앗이면 같은 조각).</summary>
        private float Rand()
        {
            noise = noise * 1664525u + 1013904223u;
            return ((noise >> 8) & 0xFFFF) / 65536f;
        }

        private static Texture2D PuffTexture()
        {
            const int size = 64;
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float r = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(32f, 32f)) / 30f;
                    float a = r < 0.6f ? Mathf.Lerp(0.95f, 0.5f, r / 0.6f) : Mathf.Lerp(0.5f, 0f, Mathf.Clamp01((r - 0.6f) / 0.4f));
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "BrickWall_Puff", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        /// <summary>면마다 꺾인 정이십면체(지름 2) — 시안의 IcosahedronGeometry(1, 0).</summary>
        internal static Mesh IcosahedronMesh()
        {
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var v = new[]
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            for (int i = 0; i < v.Length; i++) v[i] = v[i].normalized;
            int[] f =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            var b = new BrickWallLook.Builder();
            for (int i = 0; i < f.Length; i += 3)
            {
                var a = v[f[i]];
                var c = v[f[i + 1]];
                var e = v[f[i + 2]];
                var n = (a + c + e).normalized;
                b.Tri(b.Vertex(a, n, Vector2.zero), b.Vertex(c, n, Vector2.right), b.Vertex(e, n, Vector2.up), n);
            }
            return b.Build("BrickWall_Chunk");
        }

        /// <summary>한 변 1의 사각 판(+z에서 보이는 앞면) — 먼지·색종이.</summary>
        private static Mesh QuadMesh()
        {
            var b = new BrickWallLook.Builder();
            var n = Vector3.back;
            int a = b.Vertex(new Vector3(-0.5f, -0.5f, 0f), n, new Vector2(0, 0));
            int c = b.Vertex(new Vector3(0.5f, -0.5f, 0f), n, new Vector2(1, 0));
            int d = b.Vertex(new Vector3(0.5f, 0.5f, 0f), n, new Vector2(1, 1));
            int e = b.Vertex(new Vector3(-0.5f, 0.5f, 0f), n, new Vector2(0, 1));
            b.Quad(a, c, d, e, n);
            return b.Build("BrickWall_Quad");
        }

        public void Dispose()
        {
            if (root != null) BrickWallLook.Kill(root);
            foreach (UnityEngine.Object o in new UnityEngine.Object[]
                     { stoneMat, crateMat, plateMat, bitMat, puffMat, confettiMat, stoneTex, crateTex, puffTex, chunkMesh, quadMesh })
            {
                if (o != null) BrickWallLook.Kill(o);
            }
            for (int i = 0; i < live.Length; i++)
            {
                live[i].Clear();
                free[i].Clear();
            }
        }
    }
}
