using System;
using System.Collections.Generic;
using LOP.TriGrab.Brick;
using UnityEngine;
using VContainer.Unity;
using Random = UnityEngine.Random;

namespace LOP
{
    /// <summary>
    /// 장독 와장창(맵 24)의 그림 전체: 선수마다 <see cref="BrickJarSeat"/>를 세우고, 기절 별·쳐다보기·바닥 자리 판을 맡는다.
    /// 규칙은 모르고 상태를 읽어 그리기만 한다. 내 자리는 내 예측(state.Me), 남의 자리는 서버 상태.
    /// </summary>
    public class BrickJarView : IStartable, IDisposable
    {
        private sealed class Place
        {
            public BrickJarSeat Seat;
            public bool WasDone;
            public int LookSeat = -1;
            public float LookStart, LookDuration, LookNow;
        }

        private readonly BrickWallClientState state;
        private readonly CameraController cameraController;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly EntityRenderClock renderClock;
        private readonly ActorRegistry actors;
        private readonly BrickWallStageLighting lighting;
        private readonly BrickJarStage shared = new BrickJarStage();
        private readonly Dictionary<string, Place> places = new Dictionary<string, Place>();
        private readonly List<BrickPlayer> players = new List<BrickPlayer>();
        private readonly HashSet<string> alive = new HashSet<string>();
        private readonly List<string> gone = new List<string>();
        private BrickPhase? lastPhase;
        private GameObject world;
        private Material numberMaterial;
        private readonly List<Mesh> numbers = new List<Mesh>();
        private readonly BrickJarWarmUp warmUp = new BrickJarWarmUp();
        private KnockbackLateUpdateDriver driver;

        public BrickJarView(BrickWallClientState state, CameraController cameraController = null, BrickWallArenaDecor decor = null,
            GameFramework.Runner.IRunner runner = null, EntityRenderClock renderClock = null, ActorRegistry actors = null,
            BrickWallStageLighting lighting = null)
        {
            this.state = state;
            this.cameraController = cameraController;
            this.runner = runner;
            this.renderClock = renderClock;
            this.actors = actors;
            this.lighting = lighting;
            shared.Decor = decor;
            shared.Feel = new BrickJarFeel();
            shared.Sound = (sfx, volume, pitch) => Sounded?.Invoke(sfx, volume, pitch);
            shared.Happened = e => Happened?.Invoke(e);
        }

        /// <summary>깨짐·틀림·완주 같은 일이 그려지는 순간.</summary>
        public event Action<BrickJarEvent> Happened;
        /// <summary>소리를 낼 때(소리, 크기, 높이).</summary>
        public event Action<BrickWallSfx, float, float> Sounded;
        /// <summary>조각이 바닥에 부딪힘(작은 조각인가, 세기).</summary>
        public event Action<bool, float> Clacked;

        /// <summary>카메라가 읽는 한 방의 무게.</summary>
        public BrickJarFeel Feel => shared.Feel;
        public BrickJarLook Look => shared.Look;
        /// <summary>지금 도는 이펙트(시험용).</summary>
        public BrickJarStage Shared => shared;
        public BrickJarFx Pieces => shared.Fx;
        public BrickWallStunFx Stun { get; private set; }
        internal BrickJarWarmUp WarmUp => warmUp;

        public BrickJarSeat SeatOf(string entityId) =>
            entityId != null && places.TryGetValue(entityId, out var place) ? place.Seat : null;

        /// <summary>몸이 옆을 보느라 돈 각도(시험용).</summary>
        internal float LookOf(string entityId) => places.TryGetValue(entityId, out var place) ? place.LookNow : 0f;

        /// <summary>내 자리. 아직 없으면 null.</summary>
        public BrickJarSeat Mine => SeatOf(state.MyEntityId);

        /// <summary>선수 탑 꼭대기 위 월드 자리(이름표용). 아직 상태를 못 받았으면 false.</summary>
        public bool TryTowerTop(string entityId, out Vector3 top)
        {
            top = default;
            if (state.Match == null) return false;
            var p = entityId == state.MyEntityId && state.Me != null ? state.Me : state.Match.Get(entityId);
            if (p == null) return false;
            top = BrickWallSeats.TowerPos(p.Seat, state.Match.Players.Count) + Vector3.up * BrickJarLayout.TopHeight(p.Idx, state.Match.Height);
            return true;
        }

        public void Start()
        {
            world = new GameObject("BrickJars");
            shared.Look = new BrickJarLook();
            shared.Fx = new BrickJarFx(shared.Look);
            shared.Fx.Clacked += OnClacked;
            Stun = new BrickWallStunFx(world.transform);
            numberMaterial = BrickStagePlace.Calm("BrickJar_Number", BrickStagePlace.Picture("Seats"), new Color(1.05f, 1.08f, 1.16f));
            driver = KnockbackLateUpdateDriver.Create("BrickJarDriver", Refresh);
        }

        private void OnClacked(bool small, float power) => Clacked?.Invoke(small, power);

        /// <summary>한 프레임 그리기(LateUpdate가 부른다).</summary>
        public void Refresh() => Refresh(Time.time, Time.deltaTime, TriGrabRenderTicks.Local(runner), TriGrabRenderTicks.Remote(renderClock));

        /// <summary>시각과 그리는 틱(내 것·남의 것)을 넣어 한 프레임 그리기(시험용).</summary>
        public void Refresh(float now, float dt, double local, double remote)
        {
            var match = state.Match;
            var camera = cameraController != null ? cameraController.MainCamera : null;
            var eye = camera != null ? camera.transform.rotation : Quaternion.identity;
            dt = Mathf.Min(dt, 0.05f);
            var my = Mine;
            float drawn = shared.Feel.Step(dt, my != null && my.Hyped, my != null ? my.BigClose : 0f);
            if (match == null)
            {
                Stun.HideAll();
                shared.Fx.Step(drawn, camera, null, false);
                return;
            }

            BrickWallViewPlayers.Collect(state, players);
            int n = match.Players.Count;
            var phase = match.Phase;
            if (phase == BrickPhase.Over && lastPhase == BrickPhase.Live) LookAtWinner(now);
            lastPhase = phase;
            float intro = BrickWallIntro.Progress(state, local);

            alive.Clear();
            foreach (var p in players)
            {
                alive.Add(p.EntityId);
                if (!places.TryGetValue(p.EntityId, out var place)) places[p.EntityId] = place = Build(p);
                var seat = place.Seat;
                seat.SeatCount = n;
                seat.Root.SetPositionAndRotation(BrickWallSeats.TowerPos(p.Seat, n), BrickJarLayout.StageRotation(p.Seat, n));
                if (p.Done && !place.WasDone && phase == BrickPhase.Live) LookAtFinisher(p, now);
                place.WasDone = p.Done;

                bool mine = p.EntityId == state.MyEntityId;
                if (mine) lighting?.FaceSeat(seat.Root.eulerAngles.y);
                double tick = mine ? local : remote;
                seat.Step(new BrickJarSeat.Frame
                {
                    Match = match, Player = p, Visual = VisualOf(p.EntityId),
                    Tick = tick, OpenTick = state.OpenTick, Now = now, Dt = drawn,
                    Sky = BrickWallIntro.DropOffset(p.Seat, intro), Live = phase == BrickPhase.Live, Over = phase == BrickPhase.Over,
                    Look = place.LookNow = LookYaw(place, p.Seat, n, now), Eye = eye, EyeForward = eye * Vector3.forward,
                });
                if (seat.JustSwung) place.LookSeat = -1;
                float left = double.IsNaN(tick) ? 0f : (float)((p.StunUntilTick - tick) / (seat.LongStun ? BrickConfig.LongStunTicks : BrickConfig.StunTicks));
                Stun.Set(p.EntityId, mine, seat.Stunned, seat.LongStun, left, seat.Root.TransformPoint(seat.Body.At),
                    BrickWallLayout.FrameRotation(p.Seat, n), now);
            }
            if (now < rainUntil && rainOn != null)
            {
                rainOwed += drawn * RainPerSecond;
                shared.Fx.Rain(rainOn.Root, rainColor, (int)rainOwed);
                rainOwed -= (int)rainOwed;
            }
            shared.Fx.Step(drawn, camera, my != null ? my.Root : null, state.Me != null && state.Me.Done);
            RemoveGone();
            if (players.Count > 0) warmUp.Step(camera, shared, world.transform, Mine);
        }

        private GameObject VisualOf(string entityId) =>
            actors != null && actors.TryGet(entityId, out var actor) && actor != null ? actor.visualGameObject : null;

        private Place Build(BrickPlayer p)
        {
            bool mine = p.EntityId == state.MyEntityId;
            var seat = new BrickJarSeat(shared, world.transform, p, mine, true);
            AddNumber(seat.Root, p.Seat);
            return new Place { Seat = seat, WasDone = p.Done };
        }

        internal const float NumberRadius = 0.42f;
        internal static readonly Vector3 NumberAt = new Vector3(1.05f, BrickWallArenaDecor.CourtY + 0.02f, BrickJarPath.StandZ + 0.72f);

        //  선수 옆 바닥의 자리 번호 판. 선수 쪽에서 바로 읽힌다.
        private void AddNumber(Transform root, int seat)
        {
            const int Sides = 36;
            var cell = BrickStagePlace.SeatCell(seat);
            var b = new BrickWallLook.Builder();
            int c = b.Vertex(Vector3.zero, Vector3.up, cell.center);
            for (int i = 0; i <= Sides; i++)
            {
                float a = i * 2f * Mathf.PI / Sides;
                var d = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                b.Vertex(new Vector3(d.x, 0f, d.y) * NumberRadius, Vector3.up, cell.center + Vector2.Scale(d, cell.size) * 0.49f);
            }
            for (int i = 0; i < Sides; i++) b.Tri(c, c + 1 + i, c + 2 + i, Vector3.up);
            var mesh = b.Build("BrickJar_Number");
            numbers.Add(mesh);
            var go = BrickWallLook.MeshObject("Number", root, mesh, numberMaterial, NumberAt, Quaternion.identity, Vector3.one);
            BrickWallLook.ShadowsOn(go, false, true);
        }

        //  1등 탑 위에 내리는 색종이.
        private const float RainSeconds = 2.6f, RainPerSecond = 150f;
        private BrickJarSeat rainOn;
        private Color rainColor;
        private float rainUntil = -1f, rainOwed;

        // ── 쳐다보기 ──────────────────────────────────────

        //  판이 끝나는 순간을 본 사람에게만: 모두 1등 탑을 본다.
        private void LookAtWinner(float now)
        {
            int winner = BrickWallAlive.FinaleSeat(players);
            if (winner < 0) return;
            foreach (var p in players)
            {
                if (p.Seat == winner && places.TryGetValue(p.EntityId, out var place)) rainOn = place.Seat;
            }
            rainColor = TriGrabPalette.Seat(winner);
            rainUntil = now + RainSeconds;
            foreach (var p in players)
                if (p.Seat != winner) TurnTo(p, winner, now + 0.1f + Random.value * 0.25f, BrickWallAlive.LookFinaleSeconds);
        }

        private void LookAtFinisher(BrickPlayer finisher, float now)
        {
            foreach (var p in players)
                if (p.EntityId != finisher.EntityId && !p.Done) TurnTo(p, finisher.Seat, now + 0.15f + Random.value * 0.2f, BrickWallAlive.LookFinishSeconds);
        }

        private void TurnTo(BrickPlayer p, int seat, float start, float duration)
        {
            if (!places.TryGetValue(p.EntityId, out var place)) return;
            place.LookSeat = seat;
            place.LookStart = start;
            place.LookDuration = duration;
        }

        private static float LookYaw(Place place, int seat, int n, float now)
        {
            if (place.LookSeat < 0 || place.LookSeat >= n) return 0f;
            float since = now - place.LookStart;
            if (since > place.LookDuration)
            {
                place.LookSeat = -1;
                return 0f;
            }
            return BrickWallAlive.LookYaw(seat, place.LookSeat, n) * BrickWallAlive.LookWeight(since, place.LookDuration) * Mathf.Rad2Deg;
        }

        private void RemoveGone()
        {
            gone.Clear();
            foreach (var key in places.Keys) if (!alive.Contains(key)) gone.Add(key);
            foreach (var key in gone)
            {
                places[key].Seat.Destroy();
                places.Remove(key);
                Stun.Forget(key);
            }
        }

        public void Dispose()
        {
            if (driver != null) BrickWallLook.Kill(driver.gameObject);
            foreach (var place in places.Values) place.Seat.Destroy();
            places.Clear();
            if (shared.Fx != null) shared.Fx.Clacked -= OnClacked;
            shared.Fx?.Dispose();
            Stun?.Dispose();
            shared.Look?.Dispose();
            BrickWallLook.Kill(world);
            BrickWallLook.Kill(numberMaterial);
            foreach (var m in numbers) BrickWallLook.Kill(m);
            numbers.Clear();
        }
    }
}
