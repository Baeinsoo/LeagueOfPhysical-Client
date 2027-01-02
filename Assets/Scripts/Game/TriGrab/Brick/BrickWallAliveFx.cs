using System;
using System.Collections.Generic;
using LOP.TriGrab.Brick;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 장독 와장창 생기 연출 — 그림·소리만, 위치·판정·기록은 건드리지 않는다.
    /// <list type="bullet">
    /// <item>막판 긴장: 내 남은 장독이 3개 이하면 긴장 값(<see cref="Tension"/>)이 1로 오르고 심장 박자(3·2·1 → 0.6·0.5·0.42초)에 맞춰 관중이 박수로 들썩인다.
    /// 카메라 다가감은 <see cref="BrickWallCameraRig"/>, 가장자리 어둠은 HUD가 이 값을 읽는다.</item>
    /// <item>판 중 누가 다 깨면 경기장 조명이 그 탑으로 모이고 그 자리 관중석에서 짧은 파도(2.2초).</item>
    /// <item>판 끝: 1등 자리에 은은한 스포트라이트와 경기장 조명, 관중 파도(5초)·환호. 카메라는 <see cref="FinaleSeat"/>를 보고 1등 탑 앞으로 간다. 판이 끝나는 걸 본 사람에게만(끝난 뒤 들어오면 없음).</item>
    /// <item>선수 입장이 시작될 때 관중 환호 한 번(입장 뒤 들어온 사람에겐 없음).</item>
    /// </list>
    /// </summary>
    public class BrickWallAliveFx : IStartable, IDisposable
    {
        private static readonly Color SpotColor = new Color(1f, 0.902f, 0.667f);
        private static readonly Color DiscColor = new Color(1f, 0.941f, 0.69f);
        private const float SpotHeight = 6f, SpotTop = 0.25f, SpotBottom = 1.2f, SpotDisc = 1.25f, SpotZ = 0.3f;

        private readonly BrickWallClientState state;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly BrickJarView towers;
        private readonly BrickWallArenaDecor decor;
        private readonly IBrickWallSound sound;
        private readonly BrickWallStageLighting lighting;
        private readonly BrickTension tension = new BrickTension();
        private readonly List<BrickPlayer> players = new List<BrickPlayer>();
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private GameObject worldRoot, cone, disc;
        private Renderer coneRenderer, discRenderer;
        private Mesh coneMesh, discMesh;
        private Material coneMat, discMat;
        private Texture2D coneTex;
        private KnockbackLateUpdateDriver driver;
        private BrickPhase? lastPhase;
        private float lastIntro = 1f;
        private bool crowdPlayed, finaleDone;
        private const float MyFinishSeconds = 3.2f, MyFinishDim = 0.3f, FinaleDim = 0.45f;
        private float finishedAt = -100f;
        private float now;

        public BrickWallAliveFx(BrickWallClientState state, GameFramework.Runner.IRunner runner = null, BrickJarView towers = null,
            BrickWallArenaDecor decor = null, IBrickWallSound sound = null, BrickWallStageLighting lighting = null)
        {
            this.state = state;
            this.runner = runner;
            this.towers = towers;
            this.decor = decor;
            this.sound = sound;
            this.lighting = lighting;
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

        public void Start()
        {
            worldRoot = new GameObject("BrickWallAlive");
            if (towers != null) towers.Happened += OnHappened;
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
            bool tense = BrickWallAlive.IsTense(match, me);
            if (tension.Step(tense, me != null ? match.Remaining(me) : 0, at, dt))
            {
                sound?.PlayHeart();
                decor?.CheerAtLeast(0.55f);
            }
            else if (!tense && phase == BrickPhase.Live && OtherTense(match)) decor?.CheerAtLeast(0.3f);
            if (decor != null) decor.Clap = BrickWallAlive.Clap(tension.SinceBeat(at), tension.Value);

            if (phase == BrickPhase.Over && lastPhase == BrickPhase.Live && !finaleDone) StartFinale(n, at);
            lastPhase = phase;
            StepSpotlight(at, n);
            StepDim(at);
        }

        //  내가 다 깬 순간엔 잠깐, 판 끝엔 계속 어둡게.
        private void StepDim(float at)
        {
            float mine = MyFinishDim * Mathf.Clamp01(Mathf.Min((at - finishedAt) / 0.3f, (finishedAt + MyFinishSeconds - at) / 0.7f));
            float last = FinaleDim * Mathf.Clamp01((at - FinaleStart) / 0.5f) * (FinaleSeat >= 0 ? 1f : 0f);
            lighting?.Dim(Mathf.Max(mine, last));
        }

        private bool OtherTense(BrickMatch match)
        {
            foreach (var p in match.Players)
                if (p.EntityId != state.MyEntityId && !p.Done && match.Remaining(p) <= BrickWallAlive.TenseRemaining) return true;
            return false;
        }

        private void OnHappened(BrickJarEvent e)
        {
            var match = state.Match;
            if (match == null || worldRoot == null || e.Kind != BrickJarHappening.Finish || match.Phase != BrickPhase.Live) return;
            var p = e.Mine && state.Me != null ? state.Me : match.Get(e.EntityId);
            if (p == null) return;
            decor?.StartWave(p.Seat, match.Players.Count, e.Mine ? 3f : BrickWallAlive.WaveFinishSeconds, now);
            decor?.LightUp(p.Seat, match.Players.Count, e.Mine ? MyFinishSeconds : BrickWallAlive.WaveFinishSeconds, now);
            if (e.Mine) finishedAt = now;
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
            decor?.ClearViewOf(seat, n);
            decor?.StartWave(seat, n, BrickWallAlive.WaveFinaleSeconds, at);
            decor?.LightUp(seat, n, 60f, at);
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
            BrickStagePlace.Additive(coneMat);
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

        public void Dispose()
        {
            if (towers != null) towers.Happened -= OnHappened;
            if (driver != null) BrickWallLook.Kill(driver.gameObject);
            if (worldRoot != null) BrickWallLook.Kill(worldRoot);
            foreach (UnityEngine.Object o in new UnityEngine.Object[]
                     { coneMat, discMat, coneTex, coneMesh, discMesh })
            {
                BrickWallLook.Kill(o);
            }
        }
    }
}
