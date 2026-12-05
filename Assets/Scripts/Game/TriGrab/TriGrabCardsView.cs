using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;
using TG = LOP.TriGrab;

namespace LOP
{
    /// <summary>그림이 쓰는 두 시각. 둘 다 소수 틱이다.</summary>
    public static class TriGrabRenderTicks
    {
        /// <summary>내 몸·내 손을 그리는 시각 — 내 몸 보간과 같은 "한 틱 전".</summary>
        public static double Local(GameFramework.Runner.IRunner runner)
        {
            var t = runner?.tickUpdater;
            if (t == null || t.interval <= 0d) return double.NaN;
            return (t.elapsedTime - t.interval) / t.interval;
        }

        /// <summary>
        /// 남의 몸을 그리는 시각(원격 보간 재생 시계). 카드·두더지·남의 손도 이 시각으로 그려야 남의 몸과 어긋나 보이지 않는다.
        /// </summary>
        public static double Remote(EntityRenderClock clock)
        {
            if (clock == null || clock.SecondsPerTick <= 0d) return double.NaN;
            return clock.TimeFor(null) / clock.SecondsPerTick;
        }
    }

    /// <summary>
    /// id마다 하나씩 꺼내 쓰고, 이번 프레임에 안 쓴 것은 숨겨 다음 id에 다시 준다(지우지 않는다).
    /// </summary>
    public sealed class TriGrabPool<T> where T : class
    {
        private readonly Func<T> make;
        private readonly Action<T> hide;
        private readonly Dictionary<int, T> used = new Dictionary<int, T>();
        private readonly Stack<T> free = new Stack<T>();
        private readonly HashSet<int> touched = new HashSet<int>();
        private readonly List<int> drop = new List<int>();

        public TriGrabPool(Func<T> make, Action<T> hide)
        {
            this.make = make;
            this.hide = hide;
        }

        public int Made { get; private set; }
        public int InUse => used.Count;
        public IEnumerable<T> All => used.Values;

        /// <summary>이 id의 그림. 처음이면 숨겨 둔 것을 다시 쓰거나 새로 만든다. <paramref name="fresh"/>는 이번에 새로 맡았나.</summary>
        public T Get(int id, out bool fresh)
        {
            touched.Add(id);
            if (used.TryGetValue(id, out var item))
            {
                fresh = false;
                return item;
            }
            fresh = true;
            if (free.Count > 0) item = free.Pop();
            else
            {
                item = make();
                Made++;
            }
            used[id] = item;
            return item;
        }

        /// <summary>이번 프레임에 <see cref="Get"/>하지 않은 것을 숨겨 돌려놓는다.</summary>
        public void EndFrame()
        {
            drop.Clear();
            foreach (var pair in used)
            {
                if (!touched.Contains(pair.Key)) drop.Add(pair.Key);
            }
            foreach (var id in drop)
            {
                var item = used[id];
                used.Remove(id);
                if (item != null)
                {
                    hide?.Invoke(item);
                    free.Push(item);
                }
            }
            touched.Clear();
        }
    }

    /// <summary>
    /// 트랙 겉모습(길·잔디)과 동전 카드. 카드 정체는 상태, 자리는 <see cref="TriGrabCardTrack"/>이 대형 식으로 계산한다(내 몸과 같은 시각).
    /// 끌려가는 카드는 그 손끝에 붙는다(내 손이면 앞서 그린 손끝). 새 카드는 위에서 떨어지며 커진다(PopK).
    /// </summary>
    public class TriGrabCardsView : IStartable, IDisposable
    {
        /// <summary>판 윗면 높이(m). 맵 받침(0.05)보다 조금 위.</summary>
        public const float PlateTop = 0.08f;
        public const float CoinThickness = 0.12f;
        /// <summary>새 카드가 떨어지기 시작하는 높이(m) — 시안 14.</summary>
        public const float PopDrop = 1.4f;
        //  육상 트랙 색(시안 V33b init3d): 붉은 갈색 길, 흰 레인 선, 잔디 필드, 흰 테두리.
        public static readonly Color TrackColor = Hex(0xa8482f);
        public static readonly Color LaneLineColor = Hex(0xf4efe3);
        public static readonly Color EdgeColor = Hex(0xefe6d2);
        public static readonly Color FieldColor = Hex(0x2f6b3f);
        /// <summary>길 안 레인 선 수(길을 넷으로 나누는 세 줄 — 시안).</summary>
        public const int LaneLines = 3;
        public const float LaneLineWidth = 0.05f;
        /// <summary>반원 하나를 그리는 조각 수.</summary>
        public const int ArcSteps = 36;
        /// <summary>깡총 높이(m) — 시안 4.2 × 0.0577.</summary>
        public const float HopHeight = 4.2f * TG.TriGrabConfig.FormationScale;
        private static readonly Color CoinBaseColor = new Color(0.05f, 0.04f, 0.09f);

        /// <summary>
        /// 3D 동물 외형을 쓸까(기본 켬 — 12-03 트랙 설계). 켜면 동전 대신 동물 모델이 서고, 머리 위 팻말이 동전 얼굴이다.
        /// </summary>
        public static bool Use3D = true;

        /// <summary>
        /// 3D 동물 몸 크기 = 카드 지름 × 이 배율. 비스듬한 카메라에선 동전 지름만 하면 팻말 뒤에 묻혀 안 보인다(12-03 사용자 결정).
        /// 잡히는 크기(판정)는 동전 그대로다 — 그림만 크다.
        /// </summary>
        public const float CritterScale = 1.5f;
        /// <summary>
        /// 3D 동물 머리 위 이름표 폭 = 카드 지름 × 이 배율 — 동물 폭과 같다. 글자가 잘 읽히게(12-03 사용자).
        /// </summary>
        public const float CritterSignScale = CritterScale;

        /// <summary>몸을 카메라 쪽으로 눕히는 비율(시안 pivot.rotation.x = -pitch × 0.92).</summary>
        public const float LayBackRatio = 0.92f;

        /// <summary>이 카드에 세울 모델의 그림 번호. 3D가 꺼졌거나 번호가 범위 밖이면 -1(동전으로 그린다).</summary>
        public static int ModelIndexFor(bool use3D, int pic)
            => use3D && TriGrabCritters.ResourcePath(pic) != null ? pic : -1;

        private sealed class Coin
        {
            public readonly GameObject[] Models = new GameObject[TriGrabCritters.Files.Length];
            //  모델 크기를 카드 크기에 맞추려고 처음 세울 때 잰 값(그림마다 다르다).
            public readonly float[] ModelSize = new float[TriGrabCritters.Files.Length];
            public readonly float[] ModelHeight = new float[TriGrabCritters.Files.Length];
            public GameObject Root;
            public Transform Base;
            public Renderer BaseRenderer;
            public TriGrabCardFace Face;
        }

        private readonly GameFramework.Runner.IRunner runner;
        private readonly EntityRenderClock renderClock;
        private readonly TriGrabClientState state;
        private readonly TriGrabCardTrack track;
        private readonly TriGrabMyHook myHook;
        private readonly IPlayerContext playerContext;

        private TriGrabPool<Coin> coins;
        private GameObject root;
        private Material baseMaterial;
        private readonly List<Material> trackMaterials = new List<Material>();
        private readonly List<Mesh> trackMeshes = new List<Mesh>();
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private KnockbackLateUpdateDriver driver;

        public TriGrabCardsView(GameFramework.Runner.IRunner runner, EntityRenderClock renderClock, TriGrabClientState state,
                                TriGrabCardTrack track, TriGrabMyHook myHook, IPlayerContext playerContext)
        {
            this.runner = runner;
            this.renderClock = renderClock;
            this.state = state;
            this.track = track;
            this.myHook = myHook;
            this.playerContext = playerContext;
        }

        /// <summary>새 카드 크기 배율과 떠 있는 높이(시안 syncCards). Live가 아니면 다 나타난 것으로 본다.</summary>
        public static void Pop(TG.TriGrabCard c, double renderTick, bool live, out float scale, out float lift)
        {
            float k = live ? TG.TriGrabCards.PopK(c, (long)Math.Floor(renderTick)) : 1f;
            k = Mathf.Clamp01(k);
            scale = 0.35f + 0.65f * k;
            lift = (1f - k) * PopDrop;
        }

        /// <summary>
        /// 그 카드를 그릴 바닥 자리. 끌던 손이 그 카드에 닿은 틱(돌아선 틱) 이후의 시각이면 손끝, 그 전이면 대형 식 자리.
        /// 사라진 카드도 사라진 틱 전까지는 그린다 — 상태는 바로 오지만 카드는 조금 과거 시각으로 그리기 때문이다.
        /// 손 시각은 내 손이면 내 시각, 남의 손이면 원격 시각. 그릴 수 없으면 false.
        /// </summary>
        public static bool TryCardPosition(TG.TriGrabCard c, TriGrabClientState state, TriGrabCardTrack track,
                                           TriGrabMyHook myHook, string myId, double remoteTick, double localTick,
                                           out Vector2 pos, out bool carried)
        {
            carried = false;
            pos = default;
            //  서버 소식 전에 미리 그린 내 손이 화면 속에서 이 카드에 닿았다 — 돌아오는 동안 집게에 붙이고, 몸에 닿으면 숨긴다.
            //  서버가 이미 다른 사람 것·사라진 것으로 알리면 서버를 따른다.
            myHook.Current(myId, (long)Math.Floor(localTick));
            var mine = myHook.Predicted;
            if (mine != null && mine.State == TG.TriGrabHookState.Back && mine.CardId == c.Id && !c.Gone
                && (c.CarriedBy == null || c.CarriedBy == myId) && localTick >= mine.TurnTick)
            {
                if (localTick >= TriGrabHookPath.EndTick(mine)) return false;
                pos = TriGrabHookPath.TipAt(mine, localTick);
                carried = true;
                return true;
            }
            TG.TriGrabHook hook = null;
            if (c.Gone)
            {
                hook = state.LastCarrierOf(c.Id);
                double t = hook != null && hook.Owner == myId ? localTick : remoteTick;
                if (t >= state.GoneTickOf(c.Id)) return false;
            }
            else if (c.CarriedBy != null)
            {
                hook = c.CarriedBy == myId ? myHook.Current(myId, (long)Math.Floor(localTick)) : state.HookOf(c.CarriedBy);
                if (hook != null && hook.CardId != c.Id) hook = null;
            }
            if (hook != null)
            {
                double t = hook.Owner == myId ? localTick : remoteTick;
                if (t >= hook.TurnTick)
                {
                    pos = TriGrabHookPath.TipAt(hook, t);
                    carried = true;
                    return true;
                }
            }
            //  판 위 카드는 내 몸과 같은 시각으로 그린다 — 서버는 내가 쏜 틱의 카드 자리로 재므로 화면 = 판정이어야 한다.
            //  남이 끌고 있는 카드만 남의 손(원격 시각)이 닿기 전까지 원격 시각에 둔다.
            bool carriedByOther = c.CarriedBy != null ? c.CarriedBy != myId : hook != null && hook.Owner != myId;
            return track.TryGet(c.Id, carriedByOther ? remoteTick : localTick, out pos);
        }

        public void Start()
        {
            root = new GameObject("TriGrabCards");
            baseMaterial = CardRushDraw.Opaque("TriGrab_CoinBase", CoinBaseColor);
            BuildTrack();
            coins = new TriGrabPool<Coin>(MakeCoin, HideCoin);
            driver = KnockbackLateUpdateDriver.Create("TriGrabCardsDriver", Place);
        }

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);

        /// <summary>
        /// 판(그릴 때) 위 깡총 높이 — 카드마다 박자가 다르다(시안 syncCards). 그림만 들썩이고 판정 자리는 대형 식 그대로다.
        /// </summary>
        public static float Hop(float phase, double seconds)
        {
            double beat = phase - Math.Floor(phase);
            return Mathf.Abs((float)Math.Sin(seconds * (2.4 + beat * 1.8) + phase * 3.0)) * HopHeight;
        }

        /// <summary>
        /// 트랙 가운데 선분에서 거리 rIn~rOut인 띠를 높이 y에 까는 메시(rIn = 0이면 꽉 찬 트랙 모양). 위에서 보이게 면이 위를 본다.
        /// </summary>
        public static Mesh BandMesh(float rIn, float rOut, float y)
        {
            var samples = new List<double>();
            double h = TG.TriGrabTrack.HalfLength, arc = Math.PI * TG.TriGrabTrack.Seat;
            //  곧은 쪽은 양 끝만, 둥근 끝은 ArcSteps 조각. s 순서는 TriGrabTrack.Point와 같다.
            samples.Add(0);
            samples.Add(h);
            for (int i = 1; i <= ArcSteps; i++) samples.Add(h + arc * i / ArcSteps);
            samples.Add(3 * h + arc);
            for (int i = 1; i <= ArcSteps; i++) samples.Add(3 * h + arc + arc * i / ArcSteps);
            samples.Add(TG.TriGrabTrack.Perimeter);
            var verts = new Vector3[samples.Count * 2];
            for (int i = 0; i < samples.Count; i++)
            {
                var a = TG.TriGrabTrack.Point(samples[i], rIn);
                var b = TG.TriGrabTrack.Point(samples[i], rOut);
                verts[i * 2] = new Vector3(a.X, y, a.Y);
                verts[i * 2 + 1] = new Vector3(b.X, y, b.Y);
            }
            var tris = new List<int>();
            for (int i = 0; i + 1 < samples.Count; i++)
            {
                int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
                AddUp(verts, tris, a, b, c);
                AddUp(verts, tris, b, d, c);
            }
            var normals = new Vector3[verts.Length];
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
            var mesh = new Mesh { name = "TriGrabBand" };
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        //  유니티는 시계 방향(위에서 볼 때)이 앞면이다 — 면이 위를 보게 차례를 맞춘다.
        static void AddUp(Vector3[] v, List<int> tris, int a, int b, int c)
        {
            var n = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            if (n.sqrMagnitude < 1e-12f) return;
            if (n.y > 0f) { tris.Add(a); tris.Add(b); tris.Add(c); }
            else { tris.Add(a); tris.Add(c); tris.Add(b); }
        }

        //  맵의 둥근 판 그림은 TriGrabArenaFit이 끈다 — 육상 트랙 겉모습을 코드로 그린다(시안 V33b).
        private void BuildTrack()
        {
            float fence = TG.TriGrabTrack.FenceOuter, wall = TG.TriGrabTrack.WallInner, field = TG.TriGrabTrack.Field;
            Band("Road", fence, wall, 0.01f, TrackColor);
            for (int k = 1; k <= LaneLines; k++)
            {
                float r = fence + (wall - fence) * k / (LaneLines + 1);
                Band("LaneLine" + k, r - LaneLineWidth / 2f, r + LaneLineWidth / 2f, 0.015f, LaneLineColor);
            }
            Band("Edge", wall, wall + 0.5f, 0.012f, EdgeColor);
            //  울타리 띠는 바닥 높이로 그린다 — 0.4(콜라이더 윗면)에 그리면 가장자리 카드의 이름표가 그 밑에 묻혔다.
            Band("Fence", field, fence, 0.013f, EdgeColor);
            Band("Field", 0f, field, PlateTop - 0.01f, FieldColor);
            Band("FieldRim", field - 0.09f, field, PlateTop - 0.005f, LaneLineColor);
        }

        private void Band(string name, float rIn, float rOut, float y, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            var mesh = BandMesh(rIn, rOut, y);
            trackMeshes.Add(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            var m = CardRushDraw.Opaque("TriGrab_" + name, color);
            trackMaterials.Add(m);
            mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private Coin MakeCoin()
        {
            var go = new GameObject("Coin");
            go.transform.SetParent(root.transform, false);
            var b = CardRushDraw.Primitive(PrimitiveType.Cylinder, "Base", go.transform, baseMaterial);
            return new Coin
            {
                Root = go,
                Base = b.transform,
                BaseRenderer = b.GetComponent<Renderer>(),
                Face = TriGrabCardFace.Create("Face", go.transform),
            };
        }

        private static void HideCoin(Coin coin)
        {
            if (coin.Base != null) coin.Base.gameObject.SetActive(false);
            coin.Face?.Hide();
            HideModels(coin, -1);
        }

        private static void HideModels(Coin coin, int keep)
        {
            for (int i = 0; i < coin.Models.Length; i++)
            {
                var m = coin.Models[i];
                if (m != null && i != keep && m.activeSelf) m.SetActive(false);
            }
        }

        //  리소스가 없으면 null(그 카드는 모델 없이 얼굴만 — 게임은 계속된다).
        private GameObject ModelOf(Coin coin, int index)
        {
            var model = coin.Models[index];
            if (model != null) return model;
            var prefab = TriGrabCritters.LoadModel(index);
            if (prefab == null) return null;
            model = UnityEngine.Object.Instantiate(prefab, coin.Root.transform, false);
            model.name = "Critter" + index;
            Bounds bounds = default;
            bool any = false;
            foreach (var rend in model.GetComponentsInChildren<Renderer>())
            {
                if (!any) { bounds = rend.bounds; any = true; }
                else bounds.Encapsulate(rend.bounds);
            }
            coin.ModelSize[index] = any ? Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z, 0.0001f) : 1f;
            coin.ModelHeight[index] = any ? Mathf.Max(bounds.size.y, 0.0001f) : 1f;
            coin.Models[index] = model;
            return model;
        }

        /// <summary>
        /// 동전 면은 동전 윗면에 눕힌다 — 글자 위쪽이 화면 위(먼 쪽)를 향하게. 카메라를 마주 보게 세우면 비스듬한 카메라에서
        /// 면의 아래 절반이 동전 몸통·바닥에 묻힌다.
        /// </summary>
        public static Quaternion CoinFaceFacing(Camera camera)
        {
            var ground = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up);
            if (ground.sqrMagnitude < 1e-4f) ground = Vector3.ProjectOnPlane(camera.transform.up, Vector3.up);
            if (ground.sqrMagnitude < 1e-4f) ground = Vector3.forward;
            return Quaternion.LookRotation(Vector3.down, ground.normalized);
        }

        /// <summary>
        /// 3D 동물의 자세 — 얼굴이 카메라를 보고, 머리는 카메라 반대쪽으로 젖힌다(얼굴이 위를 향해 카메라에 보인다).
        /// 반대로 젖히면 정수리가 카메라를 보고 머리 위 이름표가 얼굴을 덮는다(12-03 화면에서 겪음).
        /// </summary>
        public static Quaternion CritterRotation(Camera camera)
        {
            var groundForward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up);
            if (groundForward.sqrMagnitude < 1e-4f) groundForward = Vector3.ProjectOnPlane(camera.transform.up, Vector3.up);
            if (groundForward.sqrMagnitude < 1e-4f) groundForward = Vector3.forward;
            groundForward.Normalize();
            float pitch = Vector3.Angle(groundForward, camera.transform.forward);
            var side = Vector3.Cross(Vector3.up, groundForward);
            return Quaternion.AngleAxis(pitch * LayBackRatio, side) * Quaternion.LookRotation(-groundForward, Vector3.up);
        }

        private void Place()
        {
            double remote = TriGrabRenderTicks.Remote(renderClock);
            double local = TriGrabRenderTicks.Local(runner);
            var camera = Camera.main;
            if (double.IsNaN(remote) || double.IsNaN(local) || camera == null || root == null) return;

            var phase = state.PhaseAt((long)Math.Floor(local));
            //  카드는 준비(Prep) 때 깔리므로 솟는 연출도 그때 보인다.
            bool live = phase == TG.TriGrabPhase.Live || phase == TG.TriGrabPhase.Prep;
            bool resolved = phase == TG.TriGrabPhase.Resolved;
            string me = playerContext.entityId;
            var facing = camera.transform.rotation;
            var flat = CoinFaceFacing(camera);
            float r = TG.TriGrabConfig.CoinRadius;

            foreach (var c in state.Cards)
            {
                //  정체는 신뢰 소식이라 그리는 시각보다 먼저 올 수 있다 — 생긴 틱 전엔 그리지 않는다.
                if (local < c.BornTick) continue;
                if (!TryCardPosition(c, state, track, myHook, me, remote, local, out var p, out bool carried)) continue;
                var coin = coins.Get(c.Id, out _);
                Pop(c, local, live && !carried, out float scale, out float lift);
                float hop = carried ? 0f : Hop(c.Phase, local * TG.TriGrabConfig.TickSeconds);
                float y = carried ? TriGrabHookView.HookHeight - 0.1f : PlateTop + lift + hop;

                int modelIndex = ModelIndexFor(Use3D, c.Pic);
                var model = modelIndex >= 0 ? ModelOf(coin, modelIndex) : null;
                bool critter = model != null;
                HideModels(coin, critter ? modelIndex : -1);

                coin.Base.gameObject.SetActive(!critter && !(resolved && !c.Ok));
                coin.Base.position = new Vector3(p.x, y + CoinThickness * 0.5f * scale, p.y);
                float baseDiameter = (r + 0.045f) * 2f * scale * (resolved && c.Ok ? 1.12f : 1f);
                coin.Base.localScale = new Vector3(baseDiameter, CoinThickness * 0.5f * scale, baseDiameter);
                CardRushDraw.Tint(coin.BaseRenderer, block, resolved && c.Ok ? TriGrabPalette.Correct : CoinBaseColor, 1f);

                if (critter)
                {
                    bool show = !(resolved && !c.Ok);
                    if (model.activeSelf != show) model.SetActive(show);
                    //  몸 크기 = 카드 지름. 머리가 카메라 쪽으로 기울도록 눕히고, 팻말은 그 머리 위에 띄운다.
                    float fit = r * 2f * scale * CritterScale / coin.ModelSize[modelIndex];
                    var rot = CritterRotation(camera);
                    var feet = new Vector3(p.x, y, p.y);
                    model.transform.SetPositionAndRotation(feet, rot);
                    model.transform.localScale = Vector3.one * fit;
                    float signSize = r * 2f * scale * CritterSignScale;
                    var signAt = feet + rot * Vector3.up * (coin.ModelHeight[modelIndex] * fit + signSize * 0.04f);
                    float popSign = live ? 1f - Mathf.Clamp01((float)((local - c.BornTick) / TG.TriGrabConfig.PopTicks)) : 0f;
                    coin.Face?.Show(c, signAt, facing, signSize, resolved && c.Ok, resolved && !c.Ok, popSign, showPic: false);
                    continue;
                }

                float pop = live ? 1f - Mathf.Clamp01((float)((local - c.BornTick) / TG.TriGrabConfig.PopTicks)) : 0f;
                coin.Face?.Show(c, new Vector3(p.x, y + CoinThickness * scale + 0.005f, p.y), flat,
                                r * 2f * scale, resolved && c.Ok, resolved && !c.Ok, pop, showPic: true);
            }
            coins.EndFrame();
        }

        public void Dispose()
        {
            if (driver != null) UnityEngine.Object.Destroy(driver.gameObject);
            if (root != null) UnityEngine.Object.Destroy(root);
            if (baseMaterial != null) UnityEngine.Object.Destroy(baseMaterial);
            foreach (var m in trackMaterials)
            {
                if (m != null) UnityEngine.Object.Destroy(m);
            }
            foreach (var m in trackMeshes)
            {
                if (m != null) UnityEngine.Object.Destroy(m);
            }
        }
    }
}
