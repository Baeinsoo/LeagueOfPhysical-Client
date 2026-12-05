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
    /// 몸은 치는 쪽으로 기울고 비틀며, 다 허물면 망치를 흔들며 뛴다. 몸의 실제 자리는 건드리지 않고 모델만 움직인다.
    /// </summary>
    public class BrickWallHammerView : IStartable, IDisposable
    {
        private const int StarCount = 3;
        private const float StarHeight = 1.35f, StarRadius = 0.3f, StarSpeed = 4f;

        private sealed class Hammer
        {
            public GameObject Root;
            public Transform[] Stars;
            public BrickWallLook.HammerParts Parts;
            public bool Swung;
            public int Dir = 2;
            public bool Ok;
            public float StartTime = -100f;
            public bool WasStunned;
            public float StunEndTime = -100f;
            public bool WasDone;
            public float DoneTime = -100f;
            public Transform Model;
            public Vector3 ModelPos, ModelScale;
            public Quaternion ModelRot;
        }

        private readonly BrickWallClientState state;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly EntityRenderClock renderClock;
        private readonly ActorRegistry actors;
        private readonly BrickSwingTracker tracker = new BrickSwingTracker();
        private readonly Dictionary<string, Hammer> hammers = new Dictionary<string, Hammer>();
        private readonly List<BrickPlayer> players = new List<BrickPlayer>();
        private readonly HashSet<string> alive = new HashSet<string>();
        private readonly List<string> gone = new List<string>();
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private BrickWallLook.HammerKit kit;
        private Material starMat;
        private GameObject worldRoot;
        private KnockbackLateUpdateDriver driver;

        public BrickWallHammerView(BrickWallClientState state, GameFramework.Runner.IRunner runner, EntityRenderClock renderClock, ActorRegistry actors)
        {
            this.state = state;
            this.runner = runner;
            this.renderClock = renderClock;
            this.actors = actors;
        }

        /// <summary>선수의 망치 뿌리(시험용). 없으면 null.</summary>
        public Transform HammerOf(string entityId) => hammers.TryGetValue(entityId, out var h) ? h.Root.transform : null;

        public void Start()
        {
            kit = BrickWallLook.HammerKit.Create();
            starMat = CardRushDraw.Opaque("BrickWall_Star", TriGrabPalette.Star);
            worldRoot = new GameObject("BrickWallHammers");
            driver = KnockbackLateUpdateDriver.Create("BrickWallHammerDriver", Refresh);
        }

        /// <summary>한 프레임 그리기(LateUpdate가 부른다 — 시험에서도 직접 부른다).</summary>
        public void Refresh() => Refresh(Time.time);

        /// <summary>시각을 넣어 한 프레임 그리기(시험용).</summary>
        public void Refresh(float now)
        {
            if (state.Match == null) return;
            int n = state.Match.Players.Count;
            double local = TriGrabRenderTicks.Local(runner), remote = TriGrabRenderTicks.Remote(renderClock);
            string me = state.MyEntityId;
            BrickWallViewPlayers.Collect(state, players);

            alive.Clear();
            foreach (var p in players)
            {
                alive.Add(p.EntityId);
                if (!hammers.TryGetValue(p.EntityId, out var h))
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
                }

                var frame = BrickWallLayout.FrameRotation(p.Seat, n);
                var towerPos = BrickWallSeats.TowerPos(p.Seat, n);
                actors.TryGet(p.EntityId, out var actor);
                var visual = actor != null ? actor.visualGameObject : null;
                var bodyInFrame = visual != null
                    ? Quaternion.Inverse(frame) * (visual.transform.position - towerPos)
                    : new Vector3(0f, 0f, BrickWallSeats.BodyOffset);
                double tickD = p.EntityId == me ? local : remote;
                bool stunned = !double.IsNaN(tickD) && p.StunUntilTick > (long)Math.Floor(tickD);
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

                PlaceStars(h, stunned, visual, now);
                var lean = frame * new Vector3((pose.Pivot.x - BrickWallHammerPose.Pivot(bodyInFrame).x) * 0.5f, 0f, 0f);
                PoseBody(h, visual, stunned, now, since, lean);
            }

            gone.Clear();
            foreach (var key in hammers.Keys) if (!alive.Contains(key)) gone.Add(key);
            foreach (var id in gone)
            {
                RestoreBody(hammers[id]);
                Kill(hammers[id].Root);
                hammers.Remove(id);
                tracker.Forget(id);
            }
        }

        private void PlaceStars(Hammer h, bool on, GameObject visual, float now)
        {
            foreach (var star in h.Stars)
            {
                if (star.gameObject.activeSelf != (on && visual != null)) star.gameObject.SetActive(on && visual != null);
            }
            if (!on || visual == null) return;
            var center = visual.transform.position + Vector3.up * StarHeight;
            for (int i = 0; i < h.Stars.Length; i++)
            {
                float a = now * StarSpeed + i * Mathf.PI * 2f / h.Stars.Length;
                h.Stars[i].position = center + new Vector3(Mathf.Cos(a), Mathf.Sin(now * 6f + i) * 0.05f, Mathf.Sin(a)) * StarRadius;
                h.Stars[i].Rotate(0f, 360f * Time.deltaTime, 0f, Space.World);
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
            float yaw = BrickWallLayout.LateralX(side) * 0.35f * twist * Mathf.Rad2Deg;
            float roll = stunned ? Mathf.Sin(now * 11f) * 14f : BrickWallLayout.LateralX(side) * 0.12f * twist * Mathf.Rad2Deg;
            float bob = h.WasDone ? BrickWallHammerPose.FinishJump(now - h.DoneTime)
                : h.Swung && !stunned ? BrickWallHammerPose.Bob(since) : 0f;
            //  닿는 순간 몸이 살짝 눌린다(0.1초).
            float sy = 1f, sx = 1f;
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

            var stars = new Transform[StarCount];
            for (int i = 0; i < StarCount; i++)
            {
                var star = CardRushDraw.Box("Star", root.transform, Vector3.zero, Vector3.one * 0.14f, starMat);
                star.SetActive(false);
                stars[i] = star.transform;
            }
            return new Hammer { Root = root, Stars = stars, Parts = parts };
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
            if (worldRoot != null) Kill(worldRoot);
            kit?.Destroy();
            if (starMat != null) Kill(starMat);
        }
    }
}
