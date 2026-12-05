using System;
using System.Collections.Generic;
using LOP.TriGrab.Brick;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 벽 허물기 생기 연출(시안 v6) — 그림·소리만, 위치·판정·기록은 건드리지 않는다.
    /// <list type="bullet">
    /// <item>막판 긴장: 내 남은 벽돌이 3개 이하면 긴장 값(<see cref="Tension"/>)이 1로 오르고 심장 박자(3·2·1 → 0.6·0.5·0.42초)에 맞춰 관중이 박수로 들썩인다.
    /// 카메라 다가감은 <see cref="BrickWallCameraRig"/>, 가장자리 어둠은 HUD가 이 값을 읽는다.</item>
    /// <item>잔해 더미: 벽돌이 깨질 때마다 조각 둘이 받침대 옆에서 바닥으로 톡 떨어져 쌓인다. 자리당 <see cref="BrickWallAlive.RubbleMax"/>개 — 넘치면 가장 오래된 조각을 다시 쓴다.</item>
    /// <item>판 중 누가 다 허물면 그 자리 관중석에서 짧은 파도(2.2초).</item>
    /// <item>판 끝: 1등 자리에 은은한 스포트라이트, 관중 파도(5초)·환호. 카메라는 <see cref="FinaleSeat"/>를 보고 1등 탑 앞으로 간다. 판이 끝나는 걸 본 사람에게만(끝난 뒤 들어오면 없음).</item>
    /// <item>선수 입장이 시작될 때 관중 환호 한 번(입장 뒤 들어온 사람에겐 없음).</item>
    /// </list>
    /// </summary>
    public class BrickWallAliveFx : IStartable, IDisposable
    {
        private sealed class Rubble
        {
            public Transform T;
            public Renderer R;
            public float X, Z, Y, StartX, Delay, Progress;
        }

        private sealed class SeatRubble
        {
            public GameObject Root;
            public readonly List<Rubble> Items = new List<Rubble>();
        }

        private static readonly Color SpotColor = new Color(1f, 0.902f, 0.667f);
        private static readonly Color DiscColor = new Color(1f, 0.941f, 0.69f);
        private static readonly Color ShardColor = BrickWallLook.Hex("#1b1628");
        //  잔해가 출발하는 자리 — 받침대 옆 중턱 바깥. 시안은 받침대 위(벽돌 높이)에서 출발하지만, 이 카메라에선 그 자리가
        //  맨 아래 얼굴판 옆에 겹쳐 보인다(시험이 잡았다).
        private const float RubbleTop = BrickWallLayout.PedestalH - 0.25f, RubbleStartOut = 1.05f;
        private const float SpotHeight = 6f, SpotTop = 0.25f, SpotBottom = 1.2f, SpotDisc = 1.25f, SpotZ = 0.3f;

        private readonly BrickWallClientState state;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly BrickWallTowersView towers;
        private readonly BrickWallArenaDecor decor;
        private readonly IBrickWallSound sound;
        private readonly BrickTension tension = new BrickTension();
        private readonly Dictionary<string, SeatRubble> rubble = new Dictionary<string, SeatRubble>();
        private readonly List<BrickPlayer> players = new List<BrickPlayer>();
        private readonly HashSet<string> alive = new HashSet<string>();
        private readonly List<string> gone = new List<string>();
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private GameObject worldRoot, cone, disc;
        private Renderer coneRenderer, discRenderer;
        private Mesh coneMesh, discMesh;
        private readonly Mesh[] chunkMeshes = new Mesh[BrickWallLook.ChunkVariants];
        private Material stoneMat, crateMat, shardMat, coneMat, discMat;
        private Texture2D stoneTex, crateTex, coneTex;
        private KnockbackLateUpdateDriver driver;
        private BrickPhase? lastPhase;
        private float lastIntro = 1f;
        private bool crowdPlayed, finaleDone;
        private float now;
        private uint noise = 24680u;

        public BrickWallAliveFx(BrickWallClientState state, GameFramework.Runner.IRunner runner = null, BrickWallTowersView towers = null,
            BrickWallArenaDecor decor = null, IBrickWallSound sound = null)
        {
            this.state = state;
            this.runner = runner;
            this.towers = towers;
            this.decor = decor;
            this.sound = sound;
        }

        /// <summary>막판 긴장(0~1). 막판이 아니면 0으로 내려간다.</summary>
        public float Tension => tension.Value;

        /// <summary>마지막 심장 박자 뒤 몇 초.</summary>
        public float SinceBeat(float at) => tension.SinceBeat(at);

        /// <summary>끝 연출 대상(1등) 자리. 끝 연출이 없으면 -1.</summary>
        public int FinaleSeat { get; private set; } = -1;

        /// <summary>끝 연출이 시작된 시각(초).</summary>
        public float FinaleStart { get; private set; } = -100f;

        /// <summary>스포트라이트가 켜져 있나(시험용).</summary>
        public bool SpotlightOn => cone != null && cone.activeSelf;

        /// <summary>선수 자리의 잔해 수(시험용).</summary>
        public int RubbleCount(string entityId) => rubble.TryGetValue(entityId, out var r) ? r.Items.Count : 0;

        /// <summary>선수 자리의 잔해(시험용 — 보이는 것만).</summary>
        public IEnumerable<Transform> RubbleOf(string entityId)
        {
            if (!rubble.TryGetValue(entityId, out var r)) yield break;
            foreach (var item in r.Items)
                if (item.R.enabled) yield return item.T;
        }

        public void Start()
        {
            worldRoot = new GameObject("BrickWallAlive");
            stoneTex = BrickWallLook.StoneSpeckle();
            crateTex = BrickWallLook.CrateSpeckle();
            stoneMat = BrickWallLook.Toon("BrickWallAlive_Rubble", BrickWallLook.Stone, stoneTex);
            crateMat = BrickWallLook.Toon("BrickWallAlive_RubbleCrate", BrickWallLook.Crate, crateTex);
            shardMat = BrickWallLook.Toon("BrickWallAlive_Shard", ShardColor);
            for (int i = 0; i < chunkMeshes.Length; i++) chunkMeshes[i] = BrickWallLook.ChunkMesh(i);
            if (towers != null) towers.Fx += OnFx;
            driver = KnockbackLateUpdateDriver.Create("BrickWallAliveDriver", Refresh);
        }

        /// <summary>한 프레임(LateUpdate가 부른다).</summary>
        public void Refresh() => Refresh(Time.time, Time.deltaTime, TriGrabRenderTicks.Local(runner));

        /// <summary>시각·그리는 틱을 넣어 한 프레임(시험용).</summary>
        public void Refresh(float at, float dt, double tick)
        {
            now = at;
            var match = state.Match;
            if (match == null || worldRoot == null) return;
            int n = match.Players.Count;
            var phase = match.Phase;

            //  입장 시작 환호: 입장 전(0)을 본 뒤 입장이 돌기 시작할 때 한 번. 처음 본 값이 이미 입장 중·뒤면 없음.
            float intro = BrickWallIntro.Progress(state, tick);
            if (!crowdPlayed && lastIntro <= 0f && intro > 0f && intro < 1f)
            {
                crowdPlayed = true;
                sound?.PlayCrowd();
            }
            lastIntro = intro;

            var me = state.Me;
            bool tense = BrickWallAlive.IsTense(me, phase);
            if (tension.Step(tense, me != null ? me.Remaining : 0, at, dt))
            {
                sound?.PlayHeart();
                decor?.CheerAtLeast(0.55f);
            }
            else if (!tense && phase == BrickPhase.Live && OtherTense(match)) decor?.CheerAtLeast(0.3f);
            if (decor != null) decor.Clap = BrickWallAlive.Clap(tension.SinceBeat(at), tension.Value);

            if (phase == BrickPhase.Over && lastPhase == BrickPhase.Live && !finaleDone) StartFinale(n, at);
            lastPhase = phase;
            StepSpotlight(at, n);

            BrickWallViewPlayers.Collect(state, players);
            alive.Clear();
            foreach (var p in players)
            {
                alive.Add(p.EntityId);
                if (rubble.TryGetValue(p.EntityId, out var r))
                    r.Root.transform.SetPositionAndRotation(BrickWallSeats.TowerPos(p.Seat, n), BrickWallLayout.FrameRotation(p.Seat, n));
            }
            StepRubble(dt);
            gone.Clear();
            foreach (var key in rubble.Keys) if (!alive.Contains(key)) gone.Add(key);
            foreach (var id in gone)
            {
                BrickWallLook.Kill(rubble[id].Root);
                rubble.Remove(id);
            }
        }

        private bool OtherTense(BrickMatch match)
        {
            foreach (var p in match.Players)
                if (p.EntityId != state.MyEntityId && !p.Done && p.Remaining <= BrickWallAlive.TenseRemaining) return true;
            return false;
        }

        internal void OnFx(BrickWallFxEvent e)
        {
            var match = state.Match;
            if (match == null || worldRoot == null) return;
            var p = e.EntityId == state.MyEntityId && state.Me != null ? state.Me : match.Get(e.EntityId);
            if (p == null) return;
            int n = match.Players.Count;
            switch (e.Kind)
            {
                case BrickWallFxKind.Break:
                    AddRubble(p, n, e.Dir, e.Junk);
                    break;
                case BrickWallFxKind.Finish:
                    if (match.Phase == BrickPhase.Live) decor?.StartWave(p.Seat, n, BrickWallAlive.WaveFinishSeconds, now);
                    break;
            }
        }

        // ---------------------------------------------------------------- 잔해

        private void AddRubble(BrickPlayer p, int n, int dir, bool junk)
        {
            if (!rubble.TryGetValue(p.EntityId, out var seat))
            {
                seat = new SeatRubble { Root = CardRushDraw.Node("Rubble_" + p.Seat, worldRoot.transform) };
                seat.Root.transform.SetPositionAndRotation(BrickWallSeats.TowerPos(p.Seat, n), BrickWallLayout.FrameRotation(p.Seat, n));
                rubble[p.EntityId] = seat;
            }
            int sg = BrickWallHammerPose.Side(dir);
            for (int k = 0; k < BrickWallAlive.RubblePerBreak; k++)
            {
                Rubble r;
                if (seat.Items.Count >= BrickWallAlive.RubbleMax)
                {
                    r = seat.Items[0];
                    seat.Items.RemoveAt(0);
                }
                else
                {
                    var go = BrickWallLook.MeshObject("Rubble", seat.Root.transform, chunkMeshes[seat.Items.Count % chunkMeshes.Length], stoneMat, Vector3.zero, Quaternion.identity, Vector3.one);
                    BrickWallLook.ShadowsOn(go, true, true);
                    r = new Rubble { T = go.transform, R = go.GetComponent<Renderer>() };
                }
                r.R.sharedMaterial = junk ? crateMat : k > 0 && Rand() < 0.18f ? shardMat : stoneMat;
                //  대부분 망치가 친 반대쪽(조각이 튄 쪽)에 쌓인다.
                int side = Rand() < 0.75f ? sg : -sg;
                //  옆으로 퍼지는 폭은 시안(1.3의 반 0.65)보다 좁게 0.4 — 넓은 화면에서 바깥 끝이 아래쪽 판 뒤로 들어간다(시험이 잡았다).
                float x = BrickWallLayout.LateralX(side * (BrickWallLayout.BrickW * 0.5f + 0.375f + Rand() * 0.4f));
                float z = -0.3f + Rand() * 0.85f;
                int near = 0;
                foreach (var o in seat.Items)
                    if (Mathf.Abs(o.X - x) < 0.225f && Mathf.Abs(o.Z - z) < 0.225f) near++;
                float sc = 0.065f + Rand() * 0.05f;
                r.X = x;
                r.Z = z;
                r.Y = BrickWallArenaDecor.CourtY + 0.04f + sc * 0.5f + Mathf.Min(near, 6) * 0.035f;
                //  받침대 옆 바깥에서 출발 — 얼굴판 앞을 지나지 않게.
                r.StartX = Mathf.Sign(x) * Mathf.Max(Mathf.Abs(x) * 0.5f, RubbleStartOut);
                r.Progress = 0f;
                r.Delay = BrickWallHammerPose.HitSeconds + 0.08f + k * 0.05f;
                r.T.localScale = new Vector3(sc * (1f + Rand() * 0.5f), sc * (0.6f + Rand() * 0.4f), sc * (1f + Rand() * 0.4f));
                r.T.localRotation = Quaternion.Euler(Rand() * 360f, Rand() * 360f, Rand() * 360f);
                r.T.localPosition = new Vector3(r.StartX, RubbleTop, z);
                r.R.enabled = false;
                seat.Items.Add(r);
            }
        }

        private void StepRubble(float dt)
        {
            foreach (var seat in rubble.Values)
            {
                foreach (var r in seat.Items)
                {
                    if (r.Progress >= 1f) continue;
                    if (r.Delay > 0f)
                    {
                        r.Delay -= dt;
                        continue;
                    }
                    if (!r.R.enabled) r.R.enabled = true;
                    r.Progress = Mathf.Min(1f, r.Progress + dt / BrickWallAlive.RubbleFallSeconds);
                    float k = r.Progress;
                    //  옆 바닥으로 톡 떨어지며 한 번 튄다.
                    float fall = RubbleTop - (RubbleTop - r.Y) * k * k;
                    float bounce = k > 0.8f ? Mathf.Sin((k - 0.8f) / 0.2f * Mathf.PI) * 0.06f : 0f;
                    r.T.localPosition = new Vector3(Mathf.Lerp(r.StartX, r.X, k), fall + bounce, r.Z);
                }
            }
        }

        // ---------------------------------------------------------------- 끝 연출

        private void StartFinale(int n, float at)
        {
            finaleDone = true;
            BrickWallViewPlayers.Collect(state, players);
            int seat = BrickWallAlive.FinaleSeat(players);
            if (seat < 0 || seat >= n) return;
            FinaleSeat = seat;
            FinaleStart = at;
            EnsureSpotlight();
            CardRushDraw.SetActive(cone, true);
            CardRushDraw.SetActive(disc, true);
            if (decor != null) decor.FlagsHidden = true;
            decor?.StartWave(seat, n, BrickWallAlive.WaveFinaleSeconds, at);
            decor?.CheerAtLeast(1.5f);
            sound?.PlayCrowd();
        }

        private void StepSpotlight(float at, int n)
        {
            if (cone == null || !cone.activeSelf || FinaleSeat < 0) return;
            float k = at - FinaleStart;
            float a = Mathf.Clamp01(k / BrickWallAlive.SpotlightFadeSeconds);
            var tower = BrickWallSeats.TowerPos(FinaleSeat, n);
            var frame = BrickWallLayout.FrameRotation(FinaleSeat, n);
            cone.transform.SetPositionAndRotation(tower + frame * new Vector3(0f, SpotHeight * 0.5f, SpotZ), frame);
            cone.transform.localScale = new Vector3(1f, Mathf.Min(1f, 0.2f + k * 3f), 1f);
            disc.transform.SetPositionAndRotation(tower + frame * new Vector3(0f, BrickWallArenaDecor.CourtY + 0.015f, SpotZ), frame);
            CardRushDraw.Tint(coneRenderer, block, SpotColor, a * (BrickWallAlive.SpotlightConeAlpha + 0.05f * Mathf.Sin(at * 7f)));
            CardRushDraw.Tint(discRenderer, block, DiscColor, a * BrickWallAlive.SpotlightDiscAlpha);
        }

        /// <summary>스포트라이트 조각(시험용): 원뿔·바닥 원의 지금 불투명도.</summary>
        public Vector2 SpotlightAlpha(float at)
        {
            if (!SpotlightOn) return Vector2.zero;
            float a = Mathf.Clamp01((at - FinaleStart) / BrickWallAlive.SpotlightFadeSeconds);
            return new Vector2(a * BrickWallAlive.SpotlightConeAlpha, a * BrickWallAlive.SpotlightDiscAlpha);
        }

        private void EnsureSpotlight()
        {
            if (cone != null) return;
            coneTex = ConeTexture();
            coneMat = CardRushDraw.Transparent("BrickWallAlive_SpotCone", Color.white);
            if (coneMat.HasProperty("_BaseMap")) coneMat.SetTexture("_BaseMap", coneTex);
            coneMat.mainTexture = coneTex;
            if (coneMat.HasProperty("_Cull")) coneMat.SetFloat("_Cull", 0f);   //  원뿔 안쪽도 보이게
            discMat = CardRushDraw.Transparent("BrickWallAlive_SpotDisc", DiscColor);
            coneMesh = ConeMesh();
            discMesh = BrickWallLook.DiscMesh(SpotDisc, 32);
            cone = BrickWallLook.MeshObject("SpotCone", worldRoot.transform, coneMesh, coneMat, Vector3.zero, Quaternion.identity, Vector3.one);
            disc = BrickWallLook.MeshObject("SpotDisc", worldRoot.transform, discMesh, discMat, Vector3.zero, Quaternion.identity, Vector3.one);
            coneRenderer = cone.GetComponent<Renderer>();
            discRenderer = disc.GetComponent<Renderer>();
        }

        /// <summary>뚜껑 없는 원뿔대(가운데 원점, 높이 6, 위 반지름 0.25, 아래 1.2). uv 세로는 아래가 0.</summary>
        private static Mesh ConeMesh()
        {
            const int seg = 28;
            var b = new BrickWallLook.Builder();
            for (int i = 0; i < seg; i++)
            {
                float a0 = i * 2f * Mathf.PI / seg, a1 = (i + 1) * 2f * Mathf.PI / seg;
                var d0 = new Vector3(Mathf.Sin(a0), 0f, Mathf.Cos(a0));
                var d1 = new Vector3(Mathf.Sin(a1), 0f, Mathf.Cos(a1));
                var n = (d0 + d1).normalized;
                int v0 = b.Vertex(d0 * SpotBottom + Vector3.down * SpotHeight * 0.5f, d0, new Vector2(i / (float)seg, 0f));
                int v1 = b.Vertex(d1 * SpotBottom + Vector3.down * SpotHeight * 0.5f, d1, new Vector2((i + 1) / (float)seg, 0f));
                int v2 = b.Vertex(d1 * SpotTop + Vector3.up * SpotHeight * 0.5f, d1, new Vector2((i + 1) / (float)seg, 1f));
                int v3 = b.Vertex(d0 * SpotTop + Vector3.up * SpotHeight * 0.5f, d0, new Vector2(i / (float)seg, 1f));
                b.Quad(v0, v1, v2, v3, n);
            }
            return b.Build("BrickWall_SpotCone");
        }

        /// <summary>원뿔 세로 빛: 위(v=1)는 투명, 아래로 갈수록 밝다(시안 0 → 0.12 → 0.35).</summary>
        private static Texture2D ConeTexture()
        {
            const int h = 64;
            var tex = new Texture2D(2, h, TextureFormat.RGBA32, false) { name = "BrickWall_SpotCone", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++)
            {
                float fromTop = 1f - y / (h - 1f);
                float a = fromTop < 0.6f ? Mathf.Lerp(0f, 0.12f, fromTop / 0.6f) : Mathf.Lerp(0.12f, 0.35f, (fromTop - 0.6f) / 0.4f);
                for (int x = 0; x < 2; x++) tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            return tex;
        }

        private float Rand()
        {
            noise = noise * 1664525u + 1013904223u;
            return ((noise >> 8) & 0xFFFF) / 65536f;
        }

        public void Dispose()
        {
            if (towers != null) towers.Fx -= OnFx;
            if (driver != null) BrickWallLook.Kill(driver.gameObject);
            if (worldRoot != null) BrickWallLook.Kill(worldRoot);
            rubble.Clear();
            foreach (UnityEngine.Object o in new UnityEngine.Object[]
                     { stoneMat, crateMat, shardMat, coneMat, discMat, stoneTex, crateTex, coneTex, coneMesh, discMesh })
            {
                BrickWallLook.Kill(o);
            }
            for (int i = 0; i < chunkMeshes.Length; i++)
            {
                BrickWallLook.Kill(chunkMeshes[i]);
                chunkMeshes[i] = null;
            }
        }
    }
}
