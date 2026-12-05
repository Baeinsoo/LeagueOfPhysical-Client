using System;
using System.Collections.Generic;
using LOP.TriGrab.Brick;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 선수마다 손 앞의 망치와 기절 별. 쓸기가 새로 생기면(내 것은 예측 즉시, 남의 것은 LastTick이 바뀔 때) 휘두르고,
    /// 몸은 제자리에서 휘두르는 쪽으로 살짝 비튼다. 몸의 실제 자리는 건드리지 않고 모델만 돌린다.
    /// </summary>
    public class BrickWallHammerView : IStartable, IDisposable
    {
        private const int StarCount = 3;
        private const float StarHeight = 1.35f, StarRadius = 0.3f, StarSpeed = 4f;

        private sealed class Hammer
        {
            public GameObject Root;
            public Transform[] Stars;
            public bool Swung;
            public int Dir = 2;
            public bool Ok;
            public float StartTime = -100f;
            public Transform Model;
            public Vector3 ModelPos;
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
        private Material handleMat, headMat, capMat, starMat;
        private GameObject worldRoot;
        private KnockbackLateUpdateDriver driver;

        public BrickWallHammerView(BrickWallClientState state, GameFramework.Runner.IRunner runner, EntityRenderClock renderClock, ActorRegistry actors)
        {
            this.state = state;
            this.runner = runner;
            this.renderClock = renderClock;
            this.actors = actors;
        }

        public void Start()
        {
            handleMat = CardRushDraw.Opaque("BrickWall_Handle", Hex("#8a5a2b"));
            headMat = CardRushDraw.Opaque("BrickWall_HammerHead", Hex("#9aa3b5"));
            capMat = CardRushDraw.Opaque("BrickWall_HammerCap", Hex("#d9e0ee"));
            starMat = CardRushDraw.Opaque("BrickWall_Star", TriGrabPalette.Star);
            worldRoot = new GameObject("BrickWallHammers");
            driver = KnockbackLateUpdateDriver.Create("BrickWallHammerDriver", Refresh);
        }

        /// <summary>한 프레임 그리기(LateUpdate가 부른다 — 시험에서도 직접 부른다).</summary>
        public void Refresh()
        {
            if (state.Match == null) return;
            int n = state.Match.Players.Count;
            double local = TriGrabRenderTicks.Local(runner), remote = TriGrabRenderTicks.Remote(renderClock);
            string me = state.MyEntityId;
            float now = Time.time;
            BrickWallViewPlayers.Collect(state, players);

            alive.Clear();
            foreach (var p in players)
            {
                alive.Add(p.EntityId);
                if (!hammers.TryGetValue(p.EntityId, out var h))
                {
                    h = Build();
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
                var pivot = BrickWallHammerPose.Pivot(bodyInFrame);

                float since = now - h.StartTime;
                h.Root.transform.SetPositionAndRotation(towerPos + frame * pivot,
                    frame * BrickWallHammerPose.Rotation(h.Dir, h.Ok, h.Swung, since, pivot));

                double tickD = p.EntityId == me ? local : remote;
                bool stunned = !double.IsNaN(tickD) && p.StunUntilTick > (long)Math.Floor(tickD);
                PlaceStars(h, stunned, visual, now);
                PoseBody(h, visual, stunned, now, since);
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

        private void PoseBody(Hammer h, GameObject visual, bool stunned, float now, float since)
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
            }
            if (h.Model == null) return;
            float twist = h.Swung ? BrickWallHammerPose.Twist(since) : 0f;
            int side = BrickWallHammerPose.Side(h.Dir);
            float yaw = BrickWallLayout.LateralX(side) * 0.35f * twist * Mathf.Rad2Deg;
            float roll = stunned ? Mathf.Sin(now * 11f) * 14f : BrickWallLayout.LateralX(side) * 0.12f * twist * Mathf.Rad2Deg;
            float bob = h.Swung && !stunned ? BrickWallHammerPose.Bob(since) : 0f;
            h.Model.localRotation = h.ModelRot * Quaternion.Euler(0f, yaw, roll);
            h.Model.localPosition = h.ModelPos + Vector3.up * bob;
        }

        private static void RestoreBody(Hammer h)
        {
            if (h.Model == null) return;
            h.Model.localPosition = h.ModelPos;
            h.Model.localRotation = h.ModelRot;
            h.Model = null;
        }

        private Hammer Build()
        {
            var root = new GameObject("Hammer");
            root.transform.SetParent(worldRoot.transform, false);
            float len = BrickWallHammerPose.HandleLength;
            var handle = CardRushDraw.Primitive(PrimitiveType.Cylinder, "Handle", root.transform, handleMat);
            handle.transform.localPosition = new Vector3(0f, len * 0.5f, 0f);
            handle.transform.localScale = new Vector3(0.07f, len * 0.5f, 0.07f);
            CardRushDraw.Box("Head", root.transform, new Vector3(0f, len, 0f), new Vector3(0.39f, 0.21f, 0.21f), headMat);
            CardRushDraw.Box("CapL", root.transform, new Vector3(0.2f, len, 0f), new Vector3(0.03f, 0.22f, 0.22f), capMat);
            CardRushDraw.Box("CapR", root.transform, new Vector3(-0.2f, len, 0f), new Vector3(0.03f, 0.22f, 0.22f), capMat);

            var stars = new Transform[StarCount];
            for (int i = 0; i < StarCount; i++)
            {
                var star = CardRushDraw.Box("Star", root.transform, Vector3.zero, Vector3.one * 0.14f, starMat);
                star.SetActive(false);
                stars[i] = star.transform;
            }
            return new Hammer { Root = root, Stars = stars };
        }

        //  재생 중이 아니면(시험) Destroy가 먹지 않아 바로 지운다.
        private static void Kill(UnityEngine.Object o)
        {
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }

        private static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }

        public void Dispose()
        {
            if (driver != null) Kill(driver.gameObject);
            foreach (var h in hammers.Values) RestoreBody(h);
            hammers.Clear();
            if (worldRoot != null) Kill(worldRoot);
            foreach (var m in new[] { handleMat, headMat, capMat, starMat })
            {
                if (m != null) Kill(m);
            }
        }
    }
}
