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
        /// <summary>빠르기 판정(<see cref="BrickWallHitGrade"/>, 맞혀 깬 벽돌만 1~3, 아니면 0)과 그때 번개 연속 수.</summary>
        public int Grade, Zap;
        /// <summary>쓸기 뒤 연속 맞힘 수(타격음 높이).</summary>
        public int Combo;
        /// <summary>깨진 벽돌의 글씨 색(빨아들이는 조각 색).</summary>
        public Color Ink;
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
            public MeshFilter F;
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
        private readonly Mesh quadMesh;
        private readonly Mesh[] chunkMeshes = new Mesh[BrickWallLook.ChunkVariants], shardMeshes = new Mesh[BrickWallLook.ShardVariants];

        /// <summary>덩어리 크기 세 단계(반지름 m): 작음·중간·큼. 깨질 때 큰 것 하나, 중간 둘, 나머지는 작게.</summary>
        public static readonly float[] ChunkTiers = { 0.055f, 0.095f, 0.14f };

        /// <summary>깨진 덩어리 i번(모두 <paramref name="count"/>개)의 크기 단계.</summary>
        public static int ChunkTier(int i, int count) => i == 0 ? 2 : i <= (count >= 6 ? 2 : 1) ? 1 : 0;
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
            stoneMat.name = "BrickWallFx_Stone";
            //  얼굴판 조각은 돌과 다른 재질: 어두운 판에 보랏빛 테두리 빛(얼굴판 테 색)이 돈다.
            plateMat = CardRushDraw.Opaque("BrickWallFx_Plate", Color.white);
            BrickWallLook.Rim(plateMat, new Color(0.79f, 0.72f, 1f), 0.65f, 2f);
            bitMat = BrickWallLook.Unlit("BrickWallFx_Bit", Color.white);
            confettiMat = BrickWallLook.Unlit("BrickWallFx_Confetti", Color.white);
            if (confettiMat.HasProperty("_Cull")) confettiMat.SetFloat("_Cull", 0f);   //  종잇조각은 양면
            puffTex = PuffTexture();
            puffMat = CardRushDraw.Transparent("BrickWallFx_Puff", Color.white);
            if (puffMat.HasProperty("_BaseMap")) puffMat.SetTexture("_BaseMap", puffTex);
            puffMat.mainTexture = puffTex;
            for (int i = 0; i < chunkMeshes.Length; i++) chunkMeshes[i] = BrickWallLook.ChunkMesh(i);
            for (int i = 0; i < shardMeshes.Length; i++) shardMeshes[i] = BrickWallLook.ShardMesh(i);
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
        public void Break(Vector3 towerPos, Quaternion frame, int dir, bool junk, Color ink, bool mine, float strength = 1f)
        {
            int sg = BrickWallHammerPose.Side(dir);
            bool up = BrickWallHammerPose.IsUp(dir);
            float yC = BrickWallLayout.BrickCenterY(0), delay = BrickWallHammerPose.HitSeconds;
            float w = BrickWallLayout.BrickW, h = BrickWallLayout.BrickH, d = BrickWallLayout.BrickD;

            int chunks = mine ? 7 : 4;
            for (int i = 0; i < chunks; i++)
            {
                float r = ChunkTiers[ChunkTier(i, chunks)] * (0.88f + Rand() * 0.24f);
                var local = new Vector3((i / (float)(chunks - 1) - 0.5f) * w * 0.8f, yC + (Rand() - 0.5f) * h * 0.6f, (Rand() - 0.5f) * d * 0.6f);
                //  빠르게 맞힐수록 세게 흩어진다(<see cref="BrickWallHitGrade.BreakStrength"/>).
                float speed = (3f + Rand() * 2.5f) * strength;
                var v = new Vector3(BrickWallLayout.LateralX(sg * speed), (up ? 2.5f : 0.5f) + Rand() * 1.75f, (Rand() - 0.6f) * 0.9f);
                var p = Spawn(Kind.Chunk, towerPos + frame * local, frame * v, Spin(8f), 1.3f, delay);
                p.R.sharedMaterial = junk ? crateMat : stoneMat;
                p.F.sharedMesh = chunkMeshes[(int)(Rand() * chunkMeshes.Length) % chunkMeshes.Length];
                p.BaseScale = new Vector3(r * (1f + Rand() * 0.4f), r * (0.75f + Rand() * 0.4f), r * (1f + Rand() * 0.3f));
                p.T.localScale = p.BaseScale;
            }

            int plates = mine ? 3 : 2;
            for (int i = 0; i < plates; i++)
            {
                var local = new Vector3((i - (plates - 1) * 0.5f) * 0.3f, yC + (Rand() - 0.5f) * 0.1f, d * 0.5f - 0.2f);
                var v = new Vector3(BrickWallLayout.LateralX(sg * (3.5f + Rand() * 2f)), (up ? 2f : 0.75f) + Rand(), 0.1f + Rand() * 0.25f);
                var p = Spawn(Kind.Plate, towerPos + frame * local, frame * v, Spin(7f), 1.1f, delay);
                p.R.sharedMaterial = junk ? crateMat : plateMat;
                p.F.sharedMesh = shardMeshes[(int)(Rand() * shardMeshes.Length) % shardMeshes.Length];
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

        // ---------------------------------------------------------------- 빠르기 판정(시안 v7 fxGrade)

        /// <summary>휘두른 궤적 칸 수, 동시에 살아 있는 궤적·번개 상한(넘치면 가장 오래된 것을 다시 쓴다).</summary>
        public const int ArcSegments = 14, MaxArcs = 6, MaxBolts = 6;
        /// <summary>궤적은 닿기 반 전에 켜져 0.17초, 번개는 닿는 순간 켜져 0.24초.</summary>
        public const float ArcLife = 0.17f, BoltLife = 0.24f;
        public static readonly float ArcDelay = BrickWallHammerPose.HitSeconds * 0.5f;
        /// <summary>궤적 띠의 안·바깥 반지름(손에서) — 시안 HLEN−.15 ~ HLEN+.38의 반.</summary>
        public static readonly float ArcInner = BrickWallHammerPose.HandleLength - 0.15f * 0.5f, ArcOuter = BrickWallHammerPose.HandleLength + 0.38f * 0.5f;
        public const int BoltSteps = 4;
        public static readonly Color ArcBolt = new Color(0.624f, 0.902f, 1f), ArcQuick = new Color(1f, 0.776f, 0.431f);
        private static readonly Color BoltColor = new Color(0.784f, 0.949f, 1f);

        public static int BoltBranches(bool mine) => mine ? 7 : 4;

        /// <summary>
        /// 빠름·번개 맞힘(깨진 순간): 내 것은 휘두른 궤적(빠름 주황·번개 하늘색), 남의 것은 번개일 때만 작게.
        /// 번개면 친 자리에서 벽돌 바깥쪽으로 번개 줄기와 하늘색 먼지.
        /// </summary>
        public void Grade(Vector3 towerPos, Quaternion frame, int dir, Vector3 bodyInFrame, int grade, bool mine)
        {
            if (grade < BrickWallHitGrade.Quick) return;
            bool bolt = grade == BrickWallHitGrade.Bolt;
            if (!EnsureStreakMaterials()) return;
            if (mine || bolt)
                SpawnArc(towerPos, frame, dir, bodyInFrame, bolt ? ArcBolt : ArcQuick, mine ? (bolt ? 0.9f : 0.7f) : 0.35f);
            if (!bolt) return;
            var hit = BrickWallHammerPose.HitPoint(dir);
            SpawnBolt(towerPos, frame, hit, BoltBranches(mine));
            int sg = BrickWallHammerPose.Side(dir);
            int n = mine ? 3 : 1;
            for (int i = 0; i < n; i++)
            {
                var v = new Vector3(BrickWallLayout.LateralX(-sg * 0.4f * (0.5f + Rand())), 0.3f * (0.5f + Rand()), (Rand() - 0.3f) * 0.6f);
                var p = Spawn(Kind.Puff, towerPos + frame * hit, frame * v, Vector3.zero, 0.32f + Rand() * 0.15f, BrickWallHammerPose.HitSeconds);
                p.Size = 0.3f;
                p.Tint = ArcBolt;
                CardRushDraw.Tint(p.R, block, ArcBolt, 0.8f);
                p.T.localScale = Vector3.one * 0.15f;
            }
        }

        /// <summary>
        /// 궤적 띠의 점(탑 틀): 손(맞는 순간 자리)을 가운데로 당긴 방향 → 친 방향까지 돌며 안·바깥 두 줄.
        /// <paramref name="into"/>는 2 × (<see cref="ArcSegments"/> + 1)칸.
        /// </summary>
        public static void ArcPoints(int dir, Vector3 bodyInFrame, Vector3[] into)
        {
            var piv = BrickWallHammerPose.ReachPivot(dir, bodyInFrame);
            var back = BrickWallHammerPose.BackDirection(dir);
            var hit = (BrickWallHammerPose.HitPoint(dir) - piv).normalized;
            for (int i = 0; i <= ArcSegments; i++)
            {
                var d = Vector3.Lerp(back, hit, i / (float)ArcSegments).normalized;
                into[i * 2] = piv + d * ArcInner;
                into[i * 2 + 1] = piv + d * ArcOuter;
            }
        }

        /// <summary>
        /// 번개 줄기 선분 점(탑 틀, 선분마다 두 점): 친 자리에서 벽돌 바깥쪽(x 부호)으로만 — 얼굴판 쪽으로는 안 뻗는다.
        /// </summary>
        public static void BoltPoints(Vector3 center, int branches, Func<float> rand, Vector3[] into)
        {
            float sx = center.x < 0f ? -1f : 1f;
            int o = 0;
            for (int i = 0; i < branches; i++)
            {
                var dir = new Vector3(sx * (0.35f + rand() * 0.65f), (rand() - 0.5f) * 1.8f, rand() - 0.3f).normalized;
                var cur = center;
                for (int k = 0; k < BoltSteps; k++)
                {
                    var next = cur + dir * (0.07f + rand() * 0.06f);
                    next.x += (rand() - 0.5f) * 0.06f;
                    next.y += (rand() - 0.5f) * 0.06f;
                    into[o++] = cur;
                    into[o++] = next;
                    cur = next;
                }
            }
            for (; o < into.Length; o++) into[o] = center;
        }

        private sealed class Streak
        {
            public GameObject Go;
            public Mesh Mesh;
            public MeshRenderer R;
            public Vector3[] Local, World;
            public Vector3 TowerPos, Center;
            public Quaternion Frame;
            public Color Color;
            public float Delay, Age, Life, Opacity;
            public int Branches;
            public bool Active;
            public int Order;
        }

        private readonly List<Streak> arcs = new List<Streak>(MaxArcs), bolts = new List<Streak>(MaxBolts);
        private Material arcMat, boltMat;
        private Texture2D arcRamp;
        private Func<float> randFn;

        /// <summary>지금 보이는(또는 곧 켜질) 궤적·번개 수, 만든 수(시험용).</summary>
        public int LiveArcs => CountActive(arcs);
        public int LiveBolts => CountActive(bolts);
        public int MadeStreaks => arcs.Count + bolts.Count;

        private static int CountActive(List<Streak> list)
        {
            int n = 0;
            foreach (var s in list) if (s.Active) n++;
            return n;
        }

        private void SpawnArc(Vector3 towerPos, Quaternion frame, int dir, Vector3 body, Color color, float opacity)
        {
            var s = TakeStreak(arcs, MaxArcs, true);
            ArcPoints(dir, body, s.Local);
            for (int i = 0; i < s.Local.Length; i++) s.World[i] = towerPos + frame * s.Local[i];
            s.Mesh.vertices = s.World;
            s.Mesh.RecalculateBounds();
            s.Color = color;
            s.Opacity = opacity;
            s.Delay = ArcDelay;
            s.Life = ArcLife;
            StartStreak(s);
        }

        private void SpawnBolt(Vector3 towerPos, Quaternion frame, Vector3 center, int branches)
        {
            var s = TakeStreak(bolts, MaxBolts, false);
            s.TowerPos = towerPos;
            s.Frame = frame;
            s.Center = center;
            s.Branches = branches;
            s.Color = BoltColor;
            s.Opacity = 1f;
            s.Delay = BrickWallHammerPose.HitSeconds;
            s.Life = BoltLife;
            RegenBolt(s);
            StartStreak(s);
        }

        private void StartStreak(Streak s)
        {
            s.Active = true;
            s.Age = 0f;
            s.Order = order++;
            s.R.enabled = false;
            if (!s.Go.activeSelf) s.Go.SetActive(true);
        }

        private void RegenBolt(Streak s)
        {
            randFn ??= Rand;
            BoltPoints(s.Center, s.Branches, randFn, s.Local);
            for (int i = 0; i < s.Local.Length; i++) s.World[i] = s.TowerPos + s.Frame * s.Local[i];
            s.Mesh.vertices = s.World;
            s.Mesh.RecalculateBounds();
        }

        private Streak TakeStreak(List<Streak> list, int cap, bool arc)
        {
            Streak oldest = null;
            foreach (var s in list)
            {
                if (!s.Active) return s;
                if (oldest == null || s.Order < oldest.Order) oldest = s;
            }
            if (list.Count >= cap) return oldest;
            var made = arc ? MakeArc() : MakeBolt();
            list.Add(made);
            return made;
        }

        private bool streakMatsTried;

        /// <summary>궤적·번개 재질을 한 번만 짓는다. 셰이더가 없어 못 지으면 false(그 연출만 건너뜀).</summary>
        private bool EnsureStreakMaterials()
        {
            if (!streakMatsTried)
            {
                streakMatsTried = true;
                arcRamp = RampTexture();
                arcMat = AdditiveMaterial("BrickWallFx_Arc", arcRamp);
                boltMat = AdditiveMaterial("BrickWallFx_Bolt", null);
            }
            return arcMat != null && boltMat != null;
        }

        private Streak MakeArc()
        {
            int n = (ArcSegments + 1) * 2;
            var uv = new Vector2[n];
            var tris = new int[ArcSegments * 6];
            for (int i = 0; i <= ArcSegments; i++)
            {
                float k = i / (float)ArcSegments;
                uv[i * 2] = new Vector2(k, 0.5f);
                uv[i * 2 + 1] = new Vector2(k, 0.5f);
                if (i == ArcSegments) continue;
                int j = i * 2, t = i * 6;
                tris[t] = j; tris[t + 1] = j + 1; tris[t + 2] = j + 2;
                tris[t + 3] = j + 1; tris[t + 4] = j + 3; tris[t + 5] = j + 2;
            }
            var s = NewStreak("SwingArc", n, arcMat);
            s.Mesh.vertices = s.World;
            s.Mesh.uv = uv;
            s.Mesh.triangles = tris;
            return s;
        }

        private Streak MakeBolt()
        {
            int n = BoltBranches(true) * BoltSteps * 2;
            var idx = new int[n];
            for (int i = 0; i < n; i++) idx[i] = i;
            var s = NewStreak("Bolt", n, boltMat);
            s.Mesh.vertices = s.World;
            s.Mesh.SetIndices(idx, MeshTopology.Lines, 0);
            return s;
        }

        private Streak NewStreak(string name, int vertices, Material mat)
        {
            var mesh = new Mesh { name = "BrickWallFx_" + name, hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            var go = BrickWallLook.MeshObject(name, root.transform, mesh, mat, Vector3.zero, Quaternion.identity, Vector3.one);
            return new Streak { Go = go, Mesh = mesh, R = go.GetComponent<MeshRenderer>(), Local = new Vector3[vertices], World = new Vector3[vertices] };
        }

        private void StepStreaks(List<Streak> list, float dt, bool regen)
        {
            foreach (var s in list)
            {
                if (!s.Active) continue;
                if (s.Delay > 0f)
                {
                    s.Delay -= dt;
                    continue;
                }
                s.Age += dt;
                if (s.Age > s.Life)
                {
                    s.Active = false;
                    s.R.enabled = false;
                    continue;
                }
                if (regen) RegenBolt(s);
                if (!s.R.enabled) s.R.enabled = true;
                //  더하기 섞기라 투명도 대신 색을 어둡게 해 흐려지게 한다.
                float a = s.Opacity * Mathf.Max(0f, 1f - s.Age / s.Life);
                CardRushDraw.Tint(s.R, block, new Color(s.Color.r * a, s.Color.g * a, s.Color.b * a), 1f);
            }
        }

        /// <summary>더하기 섞기 무광(빛나는 궤적·번개). 양면, 깊이 쓰기 없음.</summary>
        private static Material AdditiveMaterial(string name, Texture2D map)
        {
            var urp = Shader.Find("Universal Render Pipeline/Unlit");
            Material m;
            if (urp == null)
            {
                var sprite = Shader.Find("Sprites/Default");
                if (sprite == null) return null;   //  빌드에서 셰이더가 빠졌으면 궤적·번개만 건너뛴다
                m = new Material(sprite) { hideFlags = HideFlags.DontSave };
            }
            else
            {
                m = new Material(urp) { hideFlags = HideFlags.DontSave };
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 2f);
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                m.SetFloat("_ZWrite", 0f);
                m.SetFloat("_Cull", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            m.name = name;
            if (map != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", map);
                m.mainTexture = map;
            }
            return m;
        }

        /// <summary>궤적 띠 밝기: 당긴 쪽 0 → 친 쪽 1로 제곱(시안 f = k²).</summary>
        private static Texture2D RampTexture()
        {
            const int w = 32;
            var px = new Color[w];
            for (int i = 0; i < w; i++)
            {
                float k = i / (float)(w - 1);
                px[i] = new Color(k * k, k * k, k * k, 1f);
            }
            var tex = new Texture2D(w, 1, TextureFormat.RGBA32, false) { name = "BrickWall_ArcRamp", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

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
            StepStreaks(arcs, dt, false);
            StepStreaks(bolts, dt, true);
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
            Mesh mesh = kind == Kind.Chunk ? chunkMeshes[0] : kind == Kind.Plate ? shardMeshes[0] : quadMesh;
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
            if (kind == Kind.Bit || kind == Kind.Spark)
            {
                go = CardRushDraw.Box(kind.ToString(), root.transform, Vector3.zero, Vector3.one, mat);
            }
            else
            {
                go = BrickWallLook.MeshObject(kind.ToString(), root.transform, mesh, mat, Vector3.zero, Quaternion.identity, Vector3.one);
            }
            //  돌·판 조각은 바닥에 그림자를 드리운다(받지는 않는다 — 작아서 티가 안 난다).
            if (kind == Kind.Chunk || kind == Kind.Plate) BrickWallLook.ShadowsOn(go, true, false);
            made[(int)kind]++;
            Made++;
            return new Piece { Kind = kind, T = go.transform, R = go.GetComponent<Renderer>(), F = go.GetComponent<MeshFilter>() };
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
                     { stoneMat, crateMat, plateMat, bitMat, puffMat, confettiMat, stoneTex, crateTex, puffTex, quadMesh, arcMat, boltMat, arcRamp })
            {
                if (o != null) BrickWallLook.Kill(o);
            }
            foreach (var m in chunkMeshes) BrickWallLook.Kill(m);
            foreach (var m in shardMeshes) BrickWallLook.Kill(m);
            foreach (var s in arcs) BrickWallLook.Kill(s.Mesh);
            foreach (var s in bolts) BrickWallLook.Kill(s.Mesh);
            arcs.Clear();
            bolts.Clear();
            for (int i = 0; i < live.Length; i++)
            {
                live[i].Clear();
                free[i].Clear();
            }
        }
    }
}
