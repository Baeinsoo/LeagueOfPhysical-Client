using System;
using System.Collections.Generic;
using LOP.TriGrab.Brick;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 선수마다 손 앞의 망치와 기절 별. 쓸기가 새로 생기면(내 것은 예측 즉시, 남의 것은 LastTick이 바뀔 때) 휘두른다:
    /// 당김 → 늘어나며 휘두름 → 납작해지며 벽돌 옆면을 침(<see cref="BrickWallHammerPose"/>). 닿는 순간 망치 그림만 35 ms 멈춘다(히트스톱 — 입력·시뮬과 무관).
    /// 틀리면 망치가 튕겨 아래로 돌아 나와 자기 머리를 치고(<see cref="BrickWallHammerPose"/>), 머리 위로 별·새가 돈다(<see cref="BrickWallStunFx"/>).
    /// 기절한 몸은 비틀거리고, 망치에 맞는 순간 납작해졌다 튄다.
    /// 몸은 치는 쪽으로 기울고 비틀며, 다 허물면 망치를 흔들며 뛴다. 몸의 실제 자리는 건드리지 않고 모델만 움직인다.
    /// 생기(시안 v6): 콤보 5 이상 맞힘마다 깡충(10 이상은 더 높이). 판 중 누가 다 허물면 아직 못 끝낸 선수들이 1.2초 그쪽을 쳐다보고,
    /// 판이 끝나면 다른 선수 모두 1등 탑을 3초 쳐다본다(고개는 ±1.3 라디안 안). 다시 휘두르면 바로 제 탑으로 돌아온다.
    /// </summary>
    public class BrickWallHammerView : IStartable, IDisposable
    {
        private sealed class Hammer
        {
            public GameObject Root;
            public BrickWallLook.HammerParts Parts;
            public bool Swung;
            public int Dir = 2;
            public bool Ok;
            public float StartTime = -100f;
            public bool WasStunned;
            public float StunStartTime = -100f;
            public float StunEndTime = -100f;
            public bool WasDone;
            public float DoneTime = -100f;
            public int Combo;
            public Color Heat = new Color(-1f, 0f, 0f, 0f);
            public int LookSeat = -1;
            public float LookStart, LookDuration;
            public float LookYaw;
            public Transform Model;
            public Vector3 ModelPos, ModelScale;
            public Quaternion ModelRot;
        }

        private readonly BrickWallClientState state;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly EntityRenderClock renderClock;
        private readonly ActorRegistry actors;
        private readonly BrickWallTowersView towers;
        private readonly BrickSwingTracker tracker = new BrickSwingTracker();
        private readonly Dictionary<string, Hammer> hammers = new Dictionary<string, Hammer>();
        private readonly List<BrickPlayer> players = new List<BrickPlayer>();
        private readonly HashSet<string> alive = new HashSet<string>();
        private readonly List<string> gone = new List<string>();
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private BrickPhase? lastPhase;
        private uint noise = 13579u;
        private BrickWallLook.HammerKit kit;
        private BrickWallStunFx stunFx;
        private GameObject worldRoot;
        private KnockbackLateUpdateDriver driver;

        public BrickWallHammerView(BrickWallClientState state, GameFramework.Runner.IRunner runner, EntityRenderClock renderClock, ActorRegistry actors,
            BrickWallTowersView towers = null)
        {
            this.towers = towers;
            this.state = state;
            this.runner = runner;
            this.renderClock = renderClock;
            this.actors = actors;
        }

        /// <summary>선수의 망치 뿌리(시험용). 없으면 null.</summary>
        public Transform HammerOf(string entityId) => hammers.TryGetValue(entityId, out var h) ? h.Root.transform : null;

        /// <summary>선수 몸이 지금 고개를 돌린 각도(라디안, 시험용). 없으면 0.</summary>
        public float LookYawOf(string entityId) => hammers.TryGetValue(entityId, out var h) ? h.LookYaw : 0f;

        /// <summary>망치 머리에 더한 열기 빛(시험용). 없으면 검정.</summary>
        public Color HeatOf(string entityId) => hammers.TryGetValue(entityId, out var h) && h.Heat.r >= 0f ? h.Heat : Color.black;

        /// <summary>기절 별·새(시험용).</summary>
        public BrickWallStunFx Stun => stunFx;

        public void Start()
        {
            kit = BrickWallLook.HammerKit.Create();
            worldRoot = new GameObject("BrickWallHammers");
            stunFx = new BrickWallStunFx(worldRoot.transform);
            driver = KnockbackLateUpdateDriver.Create("BrickWallHammerDriver", Refresh);
        }

        /// <summary>한 프레임 그리기(LateUpdate가 부른다 — 시험에서도 직접 부른다).</summary>
        public void Refresh() => Refresh(Time.time);

        /// <summary>시각을 넣어 한 프레임 그리기(시험용).</summary>
        public void Refresh(float now) => Refresh(now, TriGrabRenderTicks.Local(runner), TriGrabRenderTicks.Remote(renderClock));

        /// <summary>시각과 그리는 틱(내 것·남의 것)을 넣어 한 프레임 그리기(시험용 — 기절은 틱으로 가른다).</summary>
        public void Refresh(float now, double local, double remote)
        {
            if (state.Match == null)
            {
                stunFx?.HideAll();
                return;
            }
            //  판이 끝나면 기절도 끝이다 — 별·새를 거둔다.
            bool over = state.Match.Phase == BrickPhase.Over;
            int n = state.Match.Players.Count;
            string me = state.MyEntityId;
            BrickWallViewPlayers.Collect(state, players);

            //  판 끝을 본 순간: 다른 선수 모두 1등 탑을 쳐다본다(끝난 뒤 들어오면 없음).
            var phase = state.Match.Phase;
            if (phase == BrickPhase.Over && lastPhase == BrickPhase.Live)
            {
                int first = BrickWallAlive.FinaleSeat(players);
                if (first >= 0)
                    foreach (var p in players)
                        if (p.Seat != first && hammers.TryGetValue(p.EntityId, out var o))
                            Look(o, first, now + 0.1f + Rand() * 0.25f, BrickWallAlive.LookFinaleSeconds);
            }
            lastPhase = phase;

            alive.Clear();
            foreach (var p in players)
            {
                alive.Add(p.EntityId);
                bool known = hammers.TryGetValue(p.EntityId, out var h);
                if (!known)
                {
                    h = Build(TriGrabPalette.Seat(p.Seat));
                    hammers[p.EntityId] = h;
                }
                if (tracker.Detect(p, out var swing))
                {
                    h.Swung = true;
                    h.Dir = ((swing.Dir % 4) + 4) % 4;
                    h.Ok = swing.Ok;
                    h.StartTime = now;
                    h.Combo = p.Streak;
                    h.LookSeat = -1;   //  치면 고개를 돌려 제 탑을 본다
                }
                //  판 중 남이 다 허문 순간(처음 본 선수는 빼고): 아직 못 끝낸 다른 선수들이 그쪽을 쳐다본다.
                if (known && p.Done && !h.WasDone && phase == BrickPhase.Live)
                {
                    foreach (var o in players)
                        if (o.EntityId != p.EntityId && !o.Done && hammers.TryGetValue(o.EntityId, out var oh))
                            Look(oh, p.Seat, now + 0.15f + Rand() * 0.2f, BrickWallAlive.LookFinishSeconds);
                }

                var frame = BrickWallLayout.FrameRotation(p.Seat, n);
                var towerPos = BrickWallSeats.TowerPos(p.Seat, n);
                actors.TryGet(p.EntityId, out var actor);
                var visual = actor != null ? actor.visualGameObject : null;
                var bodyInFrame = visual != null
                    ? Quaternion.Inverse(frame) * (visual.transform.position - towerPos)
                    : new Vector3(0f, 0f, BrickWallSeats.BodyOffset);
                double tickD = p.EntityId == me ? local : remote;
                bool stunned = !over && BrickWallStunFx.IsStunned(p.StunUntilTick, tickD);
                if (!h.WasStunned && stunned) h.StunStartTime = now;
                if (h.WasStunned && !stunned) h.StunEndTime = now;
                h.WasStunned = stunned;
                if (p.Done && !h.WasDone) h.DoneTime = now;
                h.WasDone = p.Done;

                float since = now - h.StartTime;
                var pose = BrickWallHammerPose.Solve(new BrickWallHammerPose.SwingState
                {
                    Dir = h.Dir, Ok = h.Ok, Swung = h.Swung, Stunned = stunned, Done = p.Done,
                    Since = since, SinceStunEnd = now - h.StunEndTime, Now = now, Body = bodyInFrame,
                });
                h.Root.transform.SetPositionAndRotation(towerPos + frame * pose.Pivot, frame * pose.Rotation);
                h.Parts.Scale.localScale = pose.Scale;
                ApplyHeat(h, p.EntityId, p.EntityId == me);

                //  몸 모델이 아직 없으면 자리 식의 몸 위치에 띄운다(몸은 늘 그 자리에 선다).
                var bodyWorld = visual != null ? visual.transform.position : BrickWallSeats.BodyPos(p.Seat, n);
                stunFx.Set(p.EntityId, p.EntityId == me, stunned, bodyWorld, frame, now);
                var lean = frame * new Vector3((pose.Pivot.x - BrickWallHammerPose.Pivot(bodyInFrame).x) * 0.5f, 0f, 0f);
                h.LookYaw = !stunned && h.LookSeat >= 0 && h.LookSeat < n
                    ? BrickWallAlive.LookYaw(p.Seat, h.LookSeat, n) * BrickWallAlive.LookWeight(now - h.LookStart, h.LookDuration)
                    : 0f;
                if (h.LookSeat >= 0 && now - h.LookStart > h.LookDuration) h.LookSeat = -1;
                PoseBody(h, visual, stunned, now, since, lean);
            }

            gone.Clear();
            foreach (var key in hammers.Keys) if (!alive.Contains(key)) gone.Add(key);
            foreach (var id in gone)
            {
                RestoreBody(hammers[id]);
                Kill(hammers[id].Root);
                stunFx.Forget(id);
                hammers.Remove(id);
                tracker.Forget(id);
            }
        }

        private void PoseBody(Hammer h, GameObject visual, bool stunned, float now, float since, Vector3 leanWorld)
        {
            if (visual == null) return;
            if (h.Model == null || !h.Model.IsChildOf(visual.transform))
            {
                RestoreBody(h);
                //  치비 모델이 아직 안 붙었으면 다음 프레임에 다시 찾는다.
                var model = visual.transform.Find(ChibiRig.ModelChildName);
                if (model == null) return;
                h.Model = model;
                h.ModelPos = model.localPosition;
                h.ModelRot = model.localRotation;
                h.ModelScale = model.localScale;
            }
            if (h.Model == null) return;
            float vt = BrickWallHammerPose.VisualTime(since);
            float twist = h.Swung && !h.WasDone ? BrickWallHammerPose.Twist(vt) : 0f;
            int side = BrickWallHammerPose.Side(h.Dir);
            float yaw = BrickWallLayout.LateralX(side) * 0.35f * twist * Mathf.Rad2Deg + h.LookYaw * Mathf.Rad2Deg;
            float roll = stunned ? BrickWallHammerPose.StunRoll(now - h.StunStartTime, now) * Mathf.Rad2Deg : BrickWallLayout.LateralX(side) * 0.12f * twist * Mathf.Rad2Deg;
            float bob = h.WasDone ? BrickWallHammerPose.FinishJump(now - h.DoneTime)
                : h.Swung && !stunned ? BrickWallHammerPose.Bob(since) + BrickWallAlive.ComboHop(h.Combo, h.Ok, since) : 0f;
            //  닿는 순간 몸이 살짝 눌린다(0.1초). 기절하면 자기 망치에 맞는 순간 납작해졌다 출렁인다.
            float sy = stunned ? BrickWallHammerPose.StunSquash(since) : 1f, sx = 2f - sy;
            if (h.Swung && !stunned && !h.WasDone && vt >= BrickWallHammerPose.HitSeconds && vt < BrickWallHammerPose.HitSeconds + 0.1f)
            {
                float k = (vt - BrickWallHammerPose.HitSeconds) / 0.1f;
                sy = 1f - 0.09f * (1f - k);
                sx = 1f + 0.07f * (1f - k);
            }
            var parent = h.Model.parent;
            var offset = leanWorld + Vector3.up * bob;
            h.Model.localRotation = h.ModelRot * Quaternion.Euler(0f, yaw, roll);
            h.Model.localPosition = h.ModelPos + (parent != null ? parent.InverseTransformVector(offset) : offset);
            h.Model.localScale = Vector3.Scale(h.ModelScale, new Vector3(sx, sy, sx));
        }

        /// <summary>열기: 빠르게 칠수록 쇠머리가 달아오른다(번개 연속 3 이상이면 푸른빛, 남의 망치는 약하게). 바뀔 때만 칠한다.</summary>
        private void ApplyHeat(Hammer h, string entityId, bool mine)
        {
            var g = towers?.Grades?.Of(entityId);
            var heat = g != null ? BrickWallHitGrade.HeatColor(g.Heat, g.Zap, mine) : new Color(0f, 0f, 0f, 0f);
            //  1/100 단위로만 다시 칠한다 — 식는 동안 매 프레임 속성 블록을 바꾸지 않게.
            heat = new Color(Mathf.Round(heat.r * 100f) / 100f, Mathf.Round(heat.g * 100f) / 100f, Mathf.Round(heat.b * 100f) / 100f, 0f);
            if (heat == h.Heat || h.Parts.Barrel == null) return;
            h.Heat = heat;
            var iron = BrickWallLook.HammerIron;
            CardRushDraw.Tint(h.Parts.Barrel, block, new Color(iron.r + heat.r, iron.g + heat.g, iron.b + heat.b), 1f);
        }

        private static void Look(Hammer h, int seat, float start, float duration)
        {
            h.LookSeat = seat;
            h.LookStart = start;
            h.LookDuration = duration;
        }

        private float Rand()
        {
            noise = noise * 1664525u + 1013904223u;
            return ((noise >> 8) & 0xFFFF) / 65536f;
        }

        private static void RestoreBody(Hammer h)
        {
            if (h.Model == null) return;
            h.Model.localPosition = h.ModelPos;
            h.Model.localRotation = h.ModelRot;
            h.Model.localScale = h.ModelScale;
            h.Model = null;
        }

        private Hammer Build(Color seat)
        {
            var parts = BrickWallLook.BuildHammer(worldRoot.transform, kit, seat, block);
            var root = parts.Root.gameObject;

            return new Hammer { Root = root, Parts = parts };
        }

        //  재생 중이 아니면(시험) Destroy가 먹지 않아 바로 지운다.
        private static void Kill(UnityEngine.Object o)
        {
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }

        public void Dispose()
        {
            if (driver != null) Kill(driver.gameObject);
            foreach (var h in hammers.Values) RestoreBody(h);
            hammers.Clear();
            stunFx?.Dispose();
            if (worldRoot != null) Kill(worldRoot);
            kit?.Destroy();
        }
    }
}
