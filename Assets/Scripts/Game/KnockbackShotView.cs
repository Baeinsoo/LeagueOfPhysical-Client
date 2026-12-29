using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 넉백 탄의 그림. 월드의 탄 목록과 화면 시각(소수 틱)만으로 자리를 계산해 흰 구를 놓는다.
    /// 탄이 화면 속 그려진 몸(쏜 사람 빼고)에 닿으면 바로 숨긴다 — 서버 확정(KnockbackHitEvent)이 오기 전의 연출이라
    /// 서버가 빗나갔다고 하더라도 되돌리지 않고 그냥 사라진 채 둔다. 남이 쏜 탄도 같다: 탄은 앞선 예측 시계로,
    /// 남의 몸은 뒤처진 보간 시계로 그려져서, 숨기지 않으면 탄이 맞을 몸을 몇 m 뚫고 지나간 뒤에야 사라진다.
    /// </summary>
    public class KnockbackShotView : IStartable, System.IDisposable
    {
        private const float BombScale = 1.8f;
        private static readonly Color BombColor = new Color(1f, 0.35f, 0.1f);
        //  꼬리 빛 띠의 머리 색. 장갑 탄은 옅은 분홍, 폭탄은 주황.
        private static readonly Color GloveTrailColor = new Color(1f, 0.6f, 0.55f);
        private static readonly Color BombTrailColor = new Color(1f, 0.55f, 0.15f);
        private const float BodyHitRadius = 0.88f;
        private const float TrailSeconds = 0.32f;
        //  장갑 주먹(손목 뺀 둥근 부분)이 판정 원보다 이만큼 크다(4%, 탄 반지름 0.28 m면 약 1.1 cm).
        //  그림이 판정보다 작으면 '분명 피했는데 맞았다'가 되고, 크면 쏜 사람이 '맞혔는데 빗나갔다'를 겪는다.
        //  한 대에 장외까지 가는 게임이라 피하는 쪽을 지키되, 차이는 눈에 안 띌 만큼만 둔다.
        public const float GloveOverHit = 1.04f;
        //  아트 프리팹(KB_Glove)의 주먹 반지름 — 뿌리 크기 1일 때.
        private const float GloveFistRadiusAtUnit = 0.5f;
        private const float SparksPerSecond = 20f;
        public const float FadeSeconds = 0.12f;
        //  내 몸에 직접 맞았다고 예측해 장부에서 뺀 폭탄을 맞은 자리에 붙들어 두는 최대 시간(틱). 보통은 서버 터짐·맞음 사건이
        //  왕복 시간 뒤에 와서 먼저 풀린다. 서버가 다르게 정했으면(안 맞음) 이만큼 뒤에 걷는다.
        public const long PredictedBombHoldTicks = 30;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        /// <summary>탄 그림 지름 = 판정 지름(설정 탄 반지름 × 2). 폭탄은 1.8배.</summary>
        public static float DiameterOf(bool isBomb, float shotRadius) => shotRadius * 2f * (isBomb ? BombScale : 1f);

        /// <summary>장갑 주먹 반지름(손목 뺀 둥근 부분). 판정 원보다 조금 크게 그린다.</summary>
        public static float GloveFistRadius(float shotRadius) => GloveFistRadiusAtUnit * DiameterOf(false, shotRadius) * GloveOverHit;

        /// <summary>탄 그림 색. 폭탄은 주황빨강.</summary>
        public static Color ColorOf(bool isBomb) => isBomb ? BombColor : Color.white;

        /// <summary>
        /// 이미 그려 둔 그림의 종류·크기와 지금 탄이 다르면 다시 입혀야 한다. 되감기로 같은 (쏜 사람, 쏜 틱)의 탄이
        /// 보통 탄에서 폭탄으로(또는 반대로), 다른 왕주먹 단계로 바뀌어 다시 들어올 수 있다.
        /// </summary>
        public static bool NeedsRestyle(bool drawnAsBomb, bool shotIsBomb, float drawnDiameter, float shotDiameter)
            => drawnAsBomb != shotIsBomb || !Mathf.Approximately(drawnDiameter, shotDiameter);

        /// <summary>사라지는 동안 꼬리 끝 — 멈춘 머리 쪽으로 남은 비율만큼 줄어든다.</summary>
        public static Vector2 FadingTail(Vector2 head, Vector2 tail, float remaining) => head + (tail - head) * Mathf.Clamp01(remaining);

        /// <summary>불티 두 색 중 흰색 아닌 쪽.</summary>
        public static Color SparkTintOf(bool isBomb) => TrailColorOf(isBomb);

        /// <summary>꼬리 빛 띠의 머리 색 — 흰 꼬리로 바뀌기 전 장갑 바로 뒤의 색.</summary>
        public static Color TrailColorOf(bool isBomb) => isBomb ? BombTrailColor : GloveTrailColor;

        private static readonly Gradient GloveGlow = KnockbackShotTrail.Fade(TrailColorOf(false), Color.white, 0.45f, 0.3f, 0.15f);

        /// <summary>보통 탄 꼬리 빛 띠 색. 산탄 아이콘을 구울 때도 같은 색을 쓴다.</summary>
        public static Gradient GloveGlowGradient => GloveGlow;

        /// <summary>
        /// 꼬리 선 재질 — 띠의 폭 방향으로 가운데가 진하고 가장자리가 투명해지는 결. 선의 점 색(알파)을 그대로 쓰는 셰이더라야
        /// 꼬리가 흐려진다(Lit은 알파를 무시한다). 재질과 결 텍스처는 부른 쪽이 치운다.
        /// </summary>
        public static Material NewTrailMaterial()
        {
            var texture = SoftTexture(8, 32, (u, v) => Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(v)), 1.4f));
            return new Material(Shader.Find("Sprites/Default")) { mainTexture = texture };
        }

        /// <summary>
        /// 산탄 아이콘의 세 발 — 위를 향한 가운데 한 발과 좌우로 spreadDegrees만큼 벌어진 두 발. 머리는 원점에서 headDistance,
        /// 꼬리는 머리 뒤로 trailLength(원점 근처에서 셋이 모여 한 곳에서 터져 나온 것처럼 보인다). 평면 좌표(x, z).
        /// </summary>
        public static (Vector2 head, Vector2 tail)[] SpreadIconShots(float spreadDegrees, float headDistance, float trailLength)
        {
            var shots = new (Vector2, Vector2)[3];
            float[] angles = { spreadDegrees, 0f, -spreadDegrees };
            for (int i = 0; i < 3; i++)
            {
                float a = angles[i] * Mathf.Deg2Rad;
                var dir = new Vector2(-Mathf.Sin(a), Mathf.Cos(a));
                shots[i] = (dir * headDistance, dir * (headDistance - trailLength));
            }
            return shots;
        }
        private static readonly Gradient BombGlow = KnockbackShotTrail.Fade(TrailColorOf(true), Color.white, 0.6f, 0.35f, 0.15f);

        private readonly GameFramework.Runner.IRunner runner;
        private readonly KnockbackWorld world;
        private readonly KnockbackConfig config;
        private readonly ActorRegistry actors;
        private readonly KnockbackClientState state;
        private readonly KnockbackPillars pillars;
        private readonly IPlayerContext playerContext;
        private readonly KnockbackTheme theme;
        private readonly KnockbackShapes shapes = new KnockbackShapes();
        private readonly MaterialPropertyBlock shellBlock = new MaterialPropertyBlock();
        private Material outlineMaterial, shadowMaterial;
        private Material coreMaterial;
        private Material bombCoreMaterial;
        private Material bombRingMaterial;
        private int shotCount;

        private readonly Dictionary<(string shooterId, long fireTick, int lane), GameObject> spheres =
            new Dictionary<(string, long, int), GameObject>();
        private readonly HashSet<(string, long, int)> hidden = new HashSet<(string, long, int)>();
        //  같은 산탄(쏜 사람·쏜 틱)의 갈래가 이미 닿아 숨은 몸 — 다른 갈래는 서버처럼 그 몸을 지나가며 계속 보인다.
        private readonly Dictionary<(string, long), HashSet<string>> volleyTouched = new Dictionary<(string, long), HashSet<string>>();
        private readonly List<(string, long)> volleyScratch = new List<(string, long)>();
        private readonly HashSet<(string, long, int)> alive = new HashSet<(string, long, int)>();
        private readonly List<(string, long, int)> scratch = new List<(string, long, int)>();
        private readonly List<Vector2> standingPillars = new List<Vector2>();
        private readonly List<(string id, Vector2 position)> drawnBodies = new List<(string, Vector2)>();
        private readonly Stack<GameObject> pool = new Stack<GameObject>();
        private readonly Dictionary<(string, long, int), KnockbackShotTrail> trails = new Dictionary<(string, long, int), KnockbackShotTrail>();
        //  지금 폭탄 모양으로 입혀 둔 구의 키. 없으면 보통 모양이다.
        private readonly HashSet<(string, long, int)> bombSpheres = new HashSet<(string, long, int)>();
        private readonly Stack<KnockbackShotTrail> trailPool = new Stack<KnockbackShotTrail>();
        private readonly Dictionary<(string, long, int), float> firstSeenSeconds = new Dictionary<(string, long, int), float>();
        private readonly List<(KnockbackShot shot, long hitTick)> pendingBombs = new List<(KnockbackShot, long)>();
        private Material trailMaterial;
        private Texture2D trailTexture, sparkTexture;
        private Material sparkMaterial;
        private ParticleSystem sparks;
        private readonly KnockbackGloveModel glove;
        private Material fadeMaterial;
        private readonly MaterialPropertyBlock fadeBlock = new MaterialPropertyBlock();

        //  내 탄이 목록에서 빠지면 바로 지우지 않고 0.12초 동안 작아지며 흐려진다.
        private class Fading
        {
            public GameObject go;
            public Renderer renderer;
            public float startedAt;
            public bool isBomb;
            /// <summary>사라지는 동안의 색. 오락실 탄은 한 발마다 색이 달라 꺼낼 때의 색을 기억한다.</summary>
            public Color color;
            /// <summary>사라지는 동안 머리 쪽으로 줄어드는 꼬리. 없으면 null.</summary>
            public KnockbackShotTrail trail;
            public Vector2 head, tail;
            public float diameter;
            /// <summary>줄어들기 전 크기 — 왕주먹 탄은 보통보다 크다.</summary>
            public float fullSize;
            public Gradient glow;
        }

        //  탄마다 마지막으로 그린 꼬리 — 사라질 때 그 자리에서 줄어들게 한다.
        private readonly Dictionary<(string, long, int), (Vector2 head, Vector2 tail, float diameter, bool isBomb)> lastTrail =
            new Dictionary<(string, long, int), (Vector2, Vector2, float, bool)>();
        private readonly Dictionary<(string, long, int), Fading> fading = new Dictionary<(string, long, int), Fading>();
        private readonly List<(string, long, int)> fadeDone = new List<(string, long, int)>();

        private Material material;
        private Material bombMaterial;
        private Transform root;
        private KnockbackLateUpdateDriver driver;

        public KnockbackShotView(GameFramework.Runner.IRunner runner, KnockbackWorld world, KnockbackConfig config,
                                 ActorRegistry actors, KnockbackClientState state, KnockbackPillars pillars,
                                 IPlayerContext playerContext, KnockbackTheme theme, KnockbackGloveModel glove)
        {
            this.glove = glove;
            this.theme = theme;
            this.runner = runner;
            this.world = world;
            this.config = config;
            this.actors = actors;
            this.state = state;
            this.pillars = pillars;
            this.playerContext = playerContext;
        }

        // 남의 그려진 몸 자리를 읽으므로 보간기 뒤(3100)에서 돈다.
        public void Start()
        {
            driver = KnockbackLateUpdateDriver.Create("KnockbackShotViewDriver", Place);
        }

        private void Place()
        {
            if (runner?.tickUpdater == null)
            {
                return;
            }
            double interval = runner.tickUpdater.interval;
            if (interval <= 0d)
            {
                return;
            }
            double renderTick = (runner.tickUpdater.elapsedTime - interval) / interval;

            EnsureObjects();
            CollectDrawnBodies();
            // 기둥은 틱 단위 사실이라 정수 틱으로 묻는다(바닥 그림과 같은 값).
            pillars.CollectStanding((long)System.Math.Floor(renderTick), standingPillars);
            var shots = world.Shots.Shots;
            alive.Clear();
            for (int i = 0; i < shots.Count; i++)
            {
                var shot = shots[i];
                var key = shot.Key;
                alive.Add(key);
                if (hidden.Contains(key))
                {
                    continue;
                }

                float shotRadius = config.ShotRadiusOf(shot);
                float pillarReach = pillars.Radius + shotRadius;
                float bodyReach = BodyHitRadius + shotRadius - config.ShotRadius;
                var p = PositionAt(shot, renderTick);
                bool jumpedIn = TakeOverMoved(key, p);
                var volley = (shot.ShooterId, shot.FireTick);
                volleyTouched.TryGetValue(volley, out var passThrough);
                string touched = null;
                bool blocked = false;
                float step = shotRadius;
                float back = jumpedIn ? Vector2.Distance(shot.Origin, p) : 0f;
                for (; touched == null && !blocked && back > 0f; back -= step)
                {
                    var passed = p - shot.Direction * back;
                    touched = TouchedDrawnBody(passed, shot.ShooterId, drawnBodies, bodyReach, state.TeamOf, passThrough);
                    blocked = InsideStandingPillar(passed, standingPillars, pillarReach);
                }
                touched ??= TouchedDrawnBody(p, shot.ShooterId, drawnBodies, bodyReach, state.TeamOf, passThrough);
                if (touched != null)
                {
                    if (passThrough == null) volleyTouched[volley] = passThrough = new HashSet<string>();
                    passThrough.Add(touched);
                }
                if (touched != null || blocked || InsideStandingPillar(p, standingPillars, pillarReach))
                {
                    hidden.Add(key);
                    Release(key);
                    continue;
                }

                if (!spheres.TryGetValue(key, out var go))
                {
                    go = Rent(shot.IsBomb, shotRadius);
                    spheres[key] = go;
                    SetBombMark(bombSpheres, key, shot.IsBomb);
                }
                else if (NeedsRestyle(bombSpheres.Contains(key), shot.IsBomb, go.transform.localScale.x, DiameterOf(shot.IsBomb, shotRadius)))
                {
                    StyleSphere(go, shot.IsBomb, shotRadius);
                    SetBombMark(bombSpheres, key, shot.IsBomb);
                }
                var slide = SlideOffset(key);
                var drawn = p + slide;
                go.transform.position = new Vector3(drawn.x, 1f, drawn.y);
                UpdateGlove(go, shot.IsBomb, shot.Direction);
                UpdateTrail(key, shot, renderTick, slide);
            }

            // 내 몸에 맞았다고 예측한 폭탄은 서버 터짐(그림은 KnockbackBlastView)이 올 때까지 맞은 자리에 남긴다 —
            // 터짐 연출 없이 그냥 사라지지 않게.
            world.CollectPendingPredictedBombs(world.LatestSavedTick ?? (long)System.Math.Floor(renderTick), PredictedBombHoldTicks, pendingBombs);
            for (int i = 0; i < pendingBombs.Count; i++)
            {
                var (bomb, hitTick) = pendingBombs[i];
                var key = bomb.Key;
                if (alive.Add(key) == false)
                {
                    continue;
                }
                var p = PositionAt(bomb, System.Math.Min(renderTick, hitTick));
                if (!spheres.TryGetValue(key, out var go))
                {
                    go = Rent(true, config.ShotRadius);
                    spheres[key] = go;
                    SetBombMark(bombSpheres, key, true);
                }
                go.transform.position = new Vector3(p.x, 1f, p.y);
                ReleaseTrail(key);
            }

            // 목록에서 빠진 탄(맞음·사거리 끝)은 그림도 걷는다.
            scratch.Clear();
            foreach (var key in spheres.Keys)
            {
                if (!alive.Contains(key)) scratch.Add(key);
            }
            for (int i = 0; i < scratch.Count; i++)
            {
                if (hidden.Contains(scratch[i]) == false && scratch[i].Item1 == playerContext.entityId) StartFade(scratch[i]);
                else Release(scratch[i]);
            }
            UpdateFades();
            hidden.RemoveWhere(k => !alive.Contains(k));
            volleyScratch.Clear();
            foreach (var volley in volleyTouched.Keys)
            {
                bool any = false;
                foreach (var k in alive)
                {
                    if (k.Item1 == volley.Item1 && k.Item2 == volley.Item2) { any = true; break; }
                }
                if (!any) volleyScratch.Add(volley);
            }
            foreach (var volley in volleyScratch) volleyTouched.Remove(volley);

            scratch.Clear();
            foreach (var key in firstSeenSeconds.Keys)
            {
                if (!alive.Contains(key)) scratch.Add(key);
            }
            for (int i = 0; i < scratch.Count; i++)
            {
                firstSeenSeconds.Remove(scratch[i]);
            }
            scratch.Clear();
            foreach (var key in slides.Keys)
            {
                if (!alive.Contains(key)) scratch.Add(key);
            }
            for (int i = 0; i < scratch.Count; i++) slides.Remove(scratch[i]);
        }

        //  서버가 늦게 받아 준 내 탄은 뒤로 옮겨진다(spec 2026-12-27 §3). 순간이동처럼 안 보이게 있던 자리에서 짧게 미끄러뜨린다.
        internal const float SlideSeconds = 0.12f;
        private readonly Dictionary<(string, long, int), (Vector2 offset, float startedAt)> slides =
            new Dictionary<(string, long, int), (Vector2, float)>();

        //  이어받을 장갑이 이미 화면에 없으면(가까운 적에게 닿아 사라졌다) true — 옮겨진 탄은 비행 중간에 처음 나타나므로,
        //  총구부터 지나온 길에서 닿았는지를 따로 봐야 적 등 뒤에서 다시 튀어나오지 않는다.
        private bool TakeOverMoved((string shooterId, long fireTick, int lane) key, Vector2 position)
        {
            if (spheres.ContainsKey(key) || world.TryGetMovedFrom(key, out var predicted) == false)
            {
                return false;
            }
            if (spheres.TryGetValue(predicted, out var old) == false)
            {
                return true;
            }
            var from = old.transform.position;
            slides[key] = (new Vector2(from.x, from.z) - position, Time.time);
            if (firstSeenSeconds.TryGetValue(predicted, out float firstSeen)) firstSeenSeconds[key] = firstSeen;
            Release(predicted);
            return false;
        }

        private Vector2 SlideOffset((string, long, int) key)
            => slides.TryGetValue(key, out var slide) ? SlideAt(slide.offset, Time.time - slide.startedAt) : Vector2.zero;

        internal static Vector2 SlideAt(Vector2 offset, float seconds)
            => offset * Mathf.Clamp01(1f - seconds / SlideSeconds);

        // 남의 탄은 비행 중간에 처음 보인다. 그때 이미 흘러 있던 시간을 적어 두고 꼬리를 총구부터 그어 순간이동처럼 안 보이게 한다.
        private void UpdateTrail((string, long, int) key, in KnockbackShot shot, double renderTick, Vector2 slide)
        {
            float seconds = Mathf.Max(0f, (float)(renderTick - shot.FireTick)) * KnockbackConfig.TickInterval;
            if (!firstSeenSeconds.TryGetValue(key, out float firstSeen))
            {
                firstSeen = seconds;
                firstSeenSeconds[key] = seconds;
            }

            var (head, tail) = TrailEnds(shot.Origin + slide, shot.Direction, config.ShotSpeed, shot.RangeOr(config),
                                         seconds, firstSeen, TrailSeconds);
            if ((head - tail).sqrMagnitude < 1e-6f)
            {
                ReleaseTrail(key);
                return;
            }

            if (!trails.TryGetValue(key, out var trail))
            {
                trail = RentTrail();
                trails[key] = trail;
            }
            float diameter = DiameterOf(shot.IsBomb, config.ShotRadiusOf(shot));
            trail.Draw(KnockbackShotTrail.Shape(head, tail, diameter), diameter, shot.IsBomb ? BombGlow : GloveGlow);
            lastTrail[key] = (head, tail, diameter, shot.IsBomb);
            EmitSparks(head, shot.Direction, diameter, shot.IsBomb);
        }

        // 장갑 머리에서 흰 불티가 드문드문 튀어 뒤로 흩어진다.
        private void EmitSparks(Vector2 head, Vector2 direction, float diameter, bool isBomb)
        {
            float want = Time.deltaTime * SparksPerSecond;
            int count = (int)want + (Random.value < want - (int)want ? 1 : 0);
            for (int i = 0; i < count; i++)
            {
                var side = new Vector2(-direction.y, direction.x) * Random.Range(-1f, 1f);
                sparks.Emit(new ParticleSystem.EmitParams
                {
                    position = new Vector3(head.x + side.x * diameter * 0.4f, 1f, head.y + side.y * diameter * 0.4f),
                    velocity = new Vector3(-direction.x * 2.5f + side.x * 1.8f, Random.Range(0.3f, 1.5f), -direction.y * 2.5f + side.y * 1.8f),
                    startSize = diameter * Random.Range(0.3f, 0.5f),
                    startLifetime = Random.Range(0.25f, 0.4f),
                    startColor = Random.value < 0.5f ? (Color32)Color.white : (Color32)SparkTintOf(isBomb),
                }, 1);
            }
        }

        // 보통 탄은 장갑을 날아가는 방향으로 돌려 보이고 공 모양(겉·속·테두리)은 숨긴다. 폭탄이거나 장갑이 아직 안 불러졌으면 공 그대로.
        private void UpdateGlove(GameObject go, bool isBomb, Vector2 direction)
        {
            var model = go.transform.Find(GloveChild);
            if (!isBomb && model == null && glove.TryInstantiate(go.transform, out var made))
            {
                made.name = GloveChild;
                made.transform.localScale = Vector3.one * GloveOverHit;
                model = made.transform;
            }
            if (isBomb || model == null) return;
            model.gameObject.SetActive(true);
            go.transform.rotation = Quaternion.LookRotation(new Vector3(direction.x, 0f, direction.y));
            go.GetComponent<MeshRenderer>().enabled = false;
            SetBallParts(go, false);
        }

        private const string GloveChild = "Glove";

        private static void SetBallParts(GameObject go, bool on)
        {
            foreach (var name in BallParts)
            {
                var t = go.transform.Find(name);
                if (t != null && t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
            }
        }
        private static readonly string[] BallParts = { "Core", "Outline" };

        /// <summary>
        /// 꼬리선의 머리(지금 탄 자리)와 끝. 끝은 <see cref="ArcheryArrowDisplay.TrailTailSeconds"/>가 정한 시각의 탄 자리다.
        /// 둘 다 사거리에서 멈추므로 머리가 멈추면 끝이 따라와 길이가 0이 된다.
        /// </summary>
        public static (Vector2 head, Vector2 tail) TrailEnds(Vector2 origin, Vector2 direction, float speed, float range,
                                                             float seconds, float firstSeen, float trailSeconds)
        {
            float tailSeconds = ArcheryArrowDisplay.TrailTailSeconds(seconds, firstSeen, trailSeconds);
            float headDistance = Mathf.Min(speed * Mathf.Max(0f, seconds), range);
            float tailDistance = Mathf.Min(speed * Mathf.Max(0f, tailSeconds), range);
            return (origin + direction * headDistance, origin + direction * tailDistance);
        }

        /// <summary>
        /// 정수 틱 식을 소수 틱으로 넓힌 것. 화면 시각이 발사 틱보다 앞서지 않았으면 총구에 둔다.
        /// 사거리 끝에서 멈춘다 — 탄은 사거리를 넘는 틱까지 살아 있지만(그 틱 선분도 판정) 판정은 사거리까지만 본다.
        /// </summary>
        internal Vector2 PositionAt(in KnockbackShot shot, double renderTick)
        {
            float ticks = Mathf.Max(0f, (float)(renderTick - shot.FireTick));
            float distance = Mathf.Min(config.ShotSpeed * ticks * KnockbackConfig.TickInterval, shot.RangeOr(config));
            return shot.Origin + shot.Direction * distance;
        }

        private void CollectDrawnBodies()
        {
            drawnBodies.Clear();
            foreach (var actor in actors.All)
            {
                if (state.IsEliminated(actor.entityId) || actor.visualGameObject == null)
                {
                    continue;
                }
                var v = actor.visualGameObject.transform.position;
                drawnBodies.Add((actor.entityId, new Vector2(v.x, v.z)));
            }
        }

        /// <summary>탄 자리가 쏜 사람이 아닌 그려진 몸에 닿았나. 그려진 몸 목록은 탈락·그림 없는 몸을 뺀 것이다. 같은 팀 몸은 지나간다(서버 판정과 같게).</summary>
        public static string TouchedDrawnBody(Vector2 p, string shooterId,
                                              IReadOnlyList<(string id, Vector2 position)> bodies, float radius,
                                              System.Func<string, int> teamOf, ICollection<string> passThrough)
        {
            float sq = radius * radius;
            int shooterTeam = teamOf(shooterId);
            for (int i = 0; i < bodies.Count; i++)
            {
                if (bodies[i].id == shooterId) continue;
                if (KnockbackTeams.SameTeam(shooterTeam, teamOf(bodies[i].id))) continue;
                if (passThrough != null && passThrough.Contains(bodies[i].id)) continue;
                if ((bodies[i].position - p).sqrMagnitude <= sq) return bodies[i].id;
            }
            return null;
        }

        public static bool TouchesDrawnBody(Vector2 p, string shooterId,
                                            IReadOnlyList<(string id, Vector2 position)> bodies, float radius,
                                            System.Func<string, int> teamOf)
            => TouchedDrawnBody(p, shooterId, bodies, radius, teamOf, null) != null;

        /// <summary>탄 자리가 서 있는 기둥 안인가(기둥 반지름 + 탄 반지름). 서버가 기둥에 막힌 탄을 지우기 전의 연출이다.</summary>
        public static bool InsideStandingPillar(Vector2 p, IReadOnlyList<Vector2> standing, float reach)
        {
            float sq = reach * reach;
            for (int i = 0; i < standing.Count; i++)
            {
                if ((standing[i] - p).sqrMagnitude <= sq) return true;
            }
            return false;
        }

        private void EnsureObjects()
        {
            if (root != null) return;
            root = new GameObject("KnockbackShots").transform;
            material = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = Color.white };
            // 선의 점 색(알파)을 그대로 쓰는 셰이더라야 꼬리가 흐려진다 — Lit은 알파를 무시한다.
            // 띠의 폭 방향으로 가운데가 진하고 가장자리가 투명해지는 결을 입혀 부드럽게 번지게 한다.
            trailMaterial = NewTrailMaterial();
            trailTexture = (Texture2D)trailMaterial.mainTexture;
            sparkTexture = SoftTexture(32, 32, (u, v) => Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v)), 1.5f));
            sparkMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = sparkTexture };
            sparks = CreateSparks(root, sparkMaterial);
            // 사라지는 연출용 — 알파 혼합이 되는 재질(스프라이트 셰이더는 처음부터 알파 혼합이다).
            fadeMaterial = new Material(Shader.Find("Sprites/Default")) { color = Color.white };
            bombMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = ColorOf(true) };
            if (theme.Kind == KnockbackThemeKind.Plain) return;
            // 테마 탄: 밝은 속 + 반투명 겉(불덩이 / 무지개). 겉 색이 곧 꼬리 색.
            Object.Destroy(material);
            Object.Destroy(bombMaterial);
            material = KnockbackAimIndicatorView.CreateTransparentMaterial();
            material.color = new Color(theme.ShotShell.r, theme.ShotShell.g, theme.ShotShell.b, 0.85f);
            bombMaterial = KnockbackAimIndicatorView.CreateTransparentMaterial();
            bombMaterial.color = new Color(theme.BombShell.r, theme.BombShell.g, theme.BombShell.b, 0.85f);
            coreMaterial = shapes.Unlit(theme.ShotCore);
            bombCoreMaterial = shapes.Unlit(theme.BombCore);
            bombRingMaterial = shapes.Unlit(KnockbackTheme.Hex(0xFFC94A));
            if (theme.ShotOutline.a > 0f)
            {
                outlineMaterial = shapes.Unlit(theme.ShotOutline);
                shadowMaterial = shapes.Clear(new Color(theme.ShotOutline.r, theme.ShotOutline.g, theme.ShotOutline.b, 0.45f));
            }
        }

        // 풀에서 꺼낸 구는 보통 탄/폭탄 어느 쪽이었는지 모르니 꺼낼 때마다 크기·재질을 다시 정한다.
        private GameObject Rent(bool isBomb, float shotRadius)
        {
            GameObject go;
            if (pool.Count > 0)
            {
                go = pool.Pop();
                go.SetActive(true);
            }
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.Destroy(go.GetComponent<Collider>());
                go.name = "KnockbackShot";
                go.transform.SetParent(root, false);
                var r = go.GetComponent<MeshRenderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                if (coreMaterial != null)
                {
                    KnockbackShapes.Prim(PrimitiveType.Sphere, go.transform, Vector3.zero, Vector3.one * 0.72f, coreMaterial).name = "Core";
                    KnockbackShapes.Piece(shapes.Torus(0.06f, 24, 6), go.transform, Vector3.zero, Vector3.one * 0.68f, bombRingMaterial,
                                          name: "BombRing");
                    if (outlineMaterial != null)
                    {
                        KnockbackShapes.Piece(shapes.Torus(0.24f, 24, 6), go.transform, Vector3.zero, Vector3.one * 0.56f, outlineMaterial,
                                              name: "Outline");
                        KnockbackShapes.Piece(shapes.FlatRing(0f, 24), go.transform, Vector3.zero, Vector3.one * 0.55f, shadowMaterial,
                                              name: "Shadow");
                    }
                }
            }
            StyleSphere(go, isBomb, shotRadius);
            return go;
        }

        private static void SetBombMark(HashSet<(string, long, int)> marks, (string, long, int) key, bool isBomb)
        {
            if (isBomb) marks.Add(key);
            else marks.Remove(key);
        }

        private static Texture2D SoftTexture(int width, int height, System.Func<float, float, float> alpha)
        {
            var t = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, alpha((x + 0.5f) / width * 2f - 1f, (y + 0.5f) / height * 2f - 1f)));
                }
            }
            t.Apply();
            return t;
        }

        private static ParticleSystem CreateSparks(Transform parent, Material material)
        {
            var go = new GameObject("KnockbackShotSparks");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = false;
            main.maxParticles = 300;
            var emission = ps.emission;
            emission.enabled = false;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f)));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            color.color = fade;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingOrder = 3;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        private void StyleSphere(GameObject go, bool isBomb, float shotRadius)
        {
            go.transform.localScale = Vector3.one * DiameterOf(isBomb, shotRadius);
            // 장갑은 매 프레임 UpdateGlove가 다시 켠다 — 꺼낼 때는 공 모양에서 시작한다(폭탄·장갑 못 부름).
            var gloveModel = go.transform.Find(GloveChild);
            if (gloveModel != null) gloveModel.gameObject.SetActive(false);
            SetBallParts(go, true);
            var shell = go.GetComponent<MeshRenderer>();
            shell.enabled = true;
            shell.sharedMaterial = isBomb ? bombMaterial : material;
            if (coreMaterial == null) return;
            var core = go.transform.Find("Core");
            if (core != null) core.GetComponent<MeshRenderer>().sharedMaterial = isBomb ? bombCoreMaterial : coreMaterial;
            var ring = go.transform.Find("BombRing");
            if (ring != null) ring.gameObject.SetActive(isBomb && theme.BombRing);
            SetDecor(go, true);
            var shadow = go.transform.Find("Shadow");
            // 그림자는 바닥(높이 0) 바로 위에 — 탄은 높이 1을 날고 부모 크기가 탄 지름이라 그만큼 나눠 내린다.
            if (shadow != null) shadow.localPosition = new Vector3(0f, (0.03f - 1f) / DiameterOf(isBomb, shotRadius), 0f);
            if (theme.RainbowShots && !isBomb)
            {
                // 오락실 탄은 한 발마다 무지개 색이 바뀐다(겉만 — 속은 흰색).
                var c = KnockbackTheme.Rainbow[shotCount++ % KnockbackTheme.Rainbow.Length];
                c.a = theme.ShotOutline.a > 0f ? 1f : 0.85f;
                shellBlock.SetColor("_BaseColor", c);
                shell.SetPropertyBlock(shellBlock);
            }
            else shell.SetPropertyBlock(null);
        }

        private Color FadeColor(Renderer shell, bool isBomb)
        {
            if (theme.Kind == KnockbackThemeKind.Plain) return ColorOf(isBomb);
            if (theme.RainbowShots && !isBomb)
            {
                shell.GetPropertyBlock(shellBlock);
                if (!shellBlock.isEmpty) return shellBlock.GetColor("_BaseColor");
            }
            return isBomb ? theme.BombShell : theme.ShotShell;
        }

        private static void SetDecor(GameObject go, bool on)
        {
            var outline = go.transform.Find("Outline");
            if (outline != null) outline.gameObject.SetActive(on);
            var shadow = go.transform.Find("Shadow");
            if (shadow != null) shadow.gameObject.SetActive(on);
        }

        private KnockbackShotTrail RentTrail()
        {
            if (trailPool.Count > 0)
            {
                var pooled = trailPool.Pop();
                pooled.SetActive(true);
                return pooled;
            }
            return new KnockbackShotTrail(root, trailMaterial);
        }

        private void ReleaseTrail((string, long, int) key)
        {
            lastTrail.Remove(key);
            if (trails.TryGetValue(key, out var trail))
            {
                trail.SetActive(false);
                trailPool.Push(trail);
                trails.Remove(key);
            }
        }

        /// <summary>사라지는 연출의 진행. 0.12초 동안 크기와 불투명도가 1에서 0으로 줄어든다.</summary>
        public static float FadeRemaining(float elapsedSeconds) => 1f - Mathf.Clamp01(elapsedSeconds / FadeSeconds);

        private void StartFade((string, long, int) key)
        {
            if (!spheres.TryGetValue(key, out var go))
            {
                ReleaseTrail(key);
                return;
            }
            if (fading.TryGetValue(key, out var previous))
            {
                fading.Remove(key);
                EndFade(previous);
            }
            spheres.Remove(key);
            var renderer = go.GetComponent<Renderer>();
            // 목록에서 이미 빠진 탄이라 폭탄이었는지는 마지막으로 입혀 둔 모양으로 안다.
            var f = new Fading { go = go, renderer = renderer, startedAt = Time.unscaledTime, isBomb = bombSpheres.Remove(key), fullSize = go.transform.localScale.x };
            f.color = FadeColor(renderer, f.isBomb);
            f.renderer.sharedMaterial = fadeMaterial;
            // 테두리·그림자는 작아지는 탄을 따라 떠오르고 흐려지지도 않으니 사라지는 동안엔 끈다(꺼낼 때 StyleSphere가 다시 켠다).
            SetDecor(go, false);
            // 꼬리는 한 프레임에 꺼지지 않고 멈춘 머리 쪽으로 줄어들며 같이 사라진다.
            if (trails.TryGetValue(key, out var trail) && lastTrail.TryGetValue(key, out var last))
            {
                trails.Remove(key);
                f.trail = trail; f.head = last.head; f.tail = last.tail; f.diameter = last.diameter;
                f.glow = last.isBomb ? BombGlow : GloveGlow;
            }
            ReleaseTrail(key);
            fading[key] = f;
        }

        private void UpdateFades()
        {
            if (fading.Count == 0) return;
            fadeDone.Clear();
            foreach (var pair in fading)
            {
                float remaining = FadeRemaining(Time.unscaledTime - pair.Value.startedAt);
                if (remaining <= 0f) { fadeDone.Add(pair.Key); continue; }
                pair.Value.go.transform.localScale = Vector3.one * (pair.Value.fullSize * remaining);
                if (pair.Value.trail != null)
                {
                    var t = FadingTail(pair.Value.head, pair.Value.tail, remaining);
                    pair.Value.trail.Draw(KnockbackShotTrail.Shape(pair.Value.head, t, pair.Value.diameter), pair.Value.diameter, pair.Value.glow);
                }
                var c = pair.Value.color;
                c.a = remaining;
                pair.Value.renderer.GetPropertyBlock(fadeBlock);
                fadeBlock.SetColor(BaseColorId, c);
                fadeBlock.SetColor(ColorId, c);
                pair.Value.renderer.SetPropertyBlock(fadeBlock);
            }
            for (int i = 0; i < fadeDone.Count; i++)
            {
                var f = fading[fadeDone[i]];
                fading.Remove(fadeDone[i]);
                EndFade(f);
            }
        }

        private void EndFade(Fading f)
        {
            if (f.trail != null)
            {
                f.trail.SetActive(false);
                trailPool.Push(f.trail);
                f.trail = null;
            }
            f.renderer.sharedMaterial = material;
            f.renderer.SetPropertyBlock(null);
            f.go.transform.localScale = Vector3.one * DiameterOf(false, config.ShotRadius);
            f.go.SetActive(false);
            pool.Push(f.go);
        }

        private void Release((string, long, int) key)
        {
            ReleaseTrail(key);
            if (spheres.TryGetValue(key, out var go))
            {
                go.SetActive(false);
                pool.Push(go);
                spheres.Remove(key);
                bombSpheres.Remove(key);
            }
        }

        public void Dispose()
        {
            if (driver != null) Object.Destroy(driver.gameObject);
            if (root != null) Object.Destroy(root.gameObject);
            if (material != null) Object.Destroy(material);
            if (trailMaterial != null) Object.Destroy(trailMaterial);
            if (trailTexture != null) Object.Destroy(trailTexture);
            if (sparkMaterial != null) Object.Destroy(sparkMaterial);
            if (sparkTexture != null) Object.Destroy(sparkTexture);
            if (fadeMaterial != null) Object.Destroy(fadeMaterial);
            if (bombMaterial != null) Object.Destroy(bombMaterial);
            shapes.Dispose();
        }
    }
}
