using System;
using System.Collections.Generic;
using LOP.TriGrab.Palm;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 손바닥 수련의 무대 — 코드로 만든 산사 마당에 선수마다 길 하나와 제자 줄을 놓고 카메라를 잡는다.
    /// 경기장 맵은 안 쓰고 <see cref="Origin"/>에 따로 세운다(맵 씬·판정 몸은 그대로 둔다).
    /// 내 길이 늘 가운데, 남의 길은 양옆 둘씩까지만 그린다.
    /// </summary>
    public sealed class PalmStage : IStartable, IDisposable
    {
        public static readonly Vector3 Origin = new Vector3(300f, 0f, 0f);
        public const int MaxOtherLanes = 4;
        private const int MyQueue = 4, OtherQueue = 3;
        private const float GateEvery = 16f;
        private const int GateCount = 5;
        private static readonly Color HiddenInk = new Color(0.42f, 0.36f, 0.42f);
        /// <summary>마지막 제자 앞에서 하늘·안개에 곱하는 색(저녁).</summary>
        private static readonly Color Dusk = new Color(0.68f, 0.52f, 0.72f);

        private sealed class Lane
        {
            public string EntityId;
            public bool Mine;
            public Transform Root;
            public PalmRacer Racer;
            public GameObject Dressed;
            public float Shown;
            public bool Placed;
            public readonly List<PalmPupil> Queue = new List<PalmPupil>();
            public readonly List<PalmPupil> Aside = new List<PalmPupil>();
            /// <summary>문제판, 왼손, 오른손.</summary>
            public BrickWallFace[] Faces;
            public (int idx, int tries) FaceKey = (-1, -1);
        }

        private struct Bit { public Transform T; public Vector3 Velocity, Spin; public float Until; }

        private readonly PalmClientState state;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly ActorRegistry actors;
        private readonly CameraController cameraController;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly CosmeticCatalog catalog;
        private readonly AppearanceColorPalette colors;
        private readonly PalmFxTracker tracker = new PalmFxTracker();
        private readonly List<PalmFxEvent> events = new List<PalmFxEvent>();
        private readonly List<PalmPlayer> players = new List<PalmPlayer>();
        private readonly List<Lane> lanes = new List<Lane>();
        private readonly Stack<PalmPupil> pool = new Stack<PalmPupil>();
        private readonly List<Bit> bits = new List<Bit>();
        private readonly Transform[] gates = new Transform[GateCount];

        private PalmLook look;
        private GameObject root;
        private Transform floor;
        private KnockbackLateUpdateDriver driver;
        private float shake, lastTime = -1f;
        private Color horizon = PalmLook.Horizon;

        private bool fogSaved, fog;
        private FogMode fogMode;
        private Color fogColor;
        private float fogStart, fogEnd;
        private Camera camera;
        private CameraClearFlags clearFlags;
        private Color background;
        private float fieldOfView, farClip;

        /// <summary>그림에서 방금 일어난 일. 소리와 HUD가 듣는다.</summary>
        public event Action<PalmFxEvent> Fx;

        public PalmStage(PalmClientState state, GameFramework.Runner.IRunner runner, ActorRegistry actors, CameraController cameraController,
                         GameFramework.World.EntityRegistry entityRegistry, CosmeticCatalog catalog, AppearanceColorPalette colors)
        {
            this.entityRegistry = entityRegistry;
            this.catalog = catalog;
            this.colors = colors;
            this.state = state;
            this.runner = runner;
            this.actors = actors;
            this.cameraController = cameraController;
        }

        public Transform Root => root != null ? root.transform : null;

        public void Start()
        {
            look = new PalmLook();
            root = new GameObject("PalmStage");
            root.transform.position = Origin;
            floor = BrickWallLook.MeshObject("Floor", root.transform, look.FloorMesh, look.Floor, Vector3.zero, Quaternion.identity, Vector3.one).transform;
            BrickWallLook.ShadowsOn(floor.gameObject, false, true);
            var sky = BrickWallLook.MeshObject("Sky", root.transform, look.SkyMesh, look.Sky, Vector3.zero, Quaternion.identity, Vector3.one);
            BrickWallLook.ShadowsOn(sky, false, false);
            for (int i = 0; i < GateCount; i++)
                gates[i] = BrickWallLook.MeshObject("Gate", root.transform, look.Gate, look.Body, Vector3.zero, Quaternion.identity, Vector3.one).transform;
            SaveFog();
            driver = KnockbackLateUpdateDriver.Create("PalmStageDriver", () => Refresh(Time.time, TriGrabRenderTicks.Local(runner)));
        }

        /// <summary>한 프레임 그리기. LateUpdate가 부르고 시험도 부른다.</summary>
        public void Refresh(float now, double localTick)
        {
            float dt = lastTime < 0f ? 0f : Mathf.Clamp(now - lastTime, 0f, 0.05f);
            lastTime = now;
            PlaceCamera(dt);
            if (state.Match == null) return;
            state.Collect(players);
            MatchLanes();

            events.Clear();
            foreach (var p in players) tracker.Observe(p, p.EntityId == state.MyEntityId, events);
            foreach (var e in events) React(e, now);

            long tick = double.IsNaN(localTick) ? -1 : (long)Math.Floor(localTick);
            bool open = state.Match.Phase == PalmPhase.Over || (tick >= 0 && tick >= state.OpenTick);
            float myShown = 0f;
            int myIdx = state.Me?.Idx ?? 0;
            for (int i = 0; i < lanes.Count; i++)
            {
                var lane = lanes[i];
                var p = PlayerOf(lane.EntityId);
                if (p == null) continue;
                Draw(lane, p, i, myIdx, open, tick, now, dt);
                if (lane.Mine) myShown = lane.Shown;
            }
            Scroll(myShown);
            Darken(myShown / state.Match.Height);
            StepBits(now, dt);
            foreach (var e in events) Fx?.Invoke(e);
        }

        private PalmPlayer PlayerOf(string id)
        {
            foreach (var p in players) if (p.EntityId == id) return p;
            return null;
        }

        /// <summary>길 번호를 내 길에서 떨어진 칸 수로. 0은 나, 그다음 오른쪽·왼쪽을 번갈아 채운다.</summary>
        public static int LaneSlot(int order) => order == 0 ? 0 : (order % 2 == 1 ? 1 : -1) * ((order + 1) / 2);

        private void MatchLanes()
        {
            if (lanes.Count > 0 || players.Count == 0) return;
            string me = state.MyEntityId;
            foreach (var p in players) if (p.EntityId == me) lanes.Add(MakeLane(p, true));
            //  내가 판에 없으면(자리 배정 전) 다음 상태를 기다린다.
            if (lanes.Count == 0) return;
            foreach (var p in players)
                if (p.EntityId != me && lanes.Count <= MaxOtherLanes) lanes.Add(MakeLane(p, false));
        }

        private Lane MakeLane(PalmPlayer p, bool mine)
        {
            var node = CardRushDraw.Node("Lane_" + p.Seat, root.transform).transform;
            var lane = new Lane { EntityId = p.EntityId, Mine = mine, Root = node, Racer = new PalmRacer(look, node), Shown = p.Idx };
            lane.Faces = new BrickWallFace[3];
            for (int i = 0; i < lane.Faces.Length; i++) lane.Faces[i] = BrickWallFace.Create("PalmFace" + i, node);
            return lane;
        }

        private void React(PalmFxEvent e, float now)
        {
            var lane = lanes.Find(l => l.EntityId == e.EntityId);
            if (lane == null) return;
            lane.Racer.On(e, now);
            if (e.Kind == PalmFxKind.Finish) Burst(lane.Root, now);
            if (!e.Mine) return;
            float kick = e.Kind == PalmFxKind.LongMiss ? 0.45f : e.Kind == PalmFxKind.Miss ? 0.28f : e.Kind == PalmFxKind.Clap ? 0.1f : 0f;
            shake = Mathf.Max(shake, kick);
        }

        private void Draw(Lane lane, PalmPlayer p, int order, int myIdx, bool open, long tick, float now, float dt)
        {
            //  서버가 내 쓸기를 안 받아 되감기면 제자 번호가 줄어든다 — 줄을 새로 세운다.
            if (lane.Queue.Count > 0 && lane.Queue[0].Index > p.Idx) Clear(lane);

            while (lane.Queue.Count > 0 && lane.Queue[0].Index < p.Idx)
            {
                var gone = lane.Queue[0];
                lane.Queue.RemoveAt(0);
                bool last = gone.Index == p.Idx - 1 && p.LastOk;
                bool pinched = last && p.LastDir == PalmDir.Up;
                int side = last && !pinched ? (p.LastDir == PalmDir.Right ? 1 : -1) : gone.Index % 2 == 1 ? 1 : -1;
                gone.StartAside(side, pinched, now);
                lane.Aside.Add(gone);
            }
            int height = state.Match.Height, want = lane.Mine ? MyQueue : OtherQueue;
            while (lane.Queue.Count < want && p.Idx + lane.Queue.Count < height)
            {
                var pupil = pool.Count > 0 ? pool.Pop() : new PalmPupil(look, lane.Root);
                pupil.Root.SetParent(lane.Root, false);
                pupil.Assign(p.Idx + lane.Queue.Count, height);
                lane.Queue.Add(pupil);
            }

            lane.Shown = Mathf.Lerp(lane.Shown, p.Idx, 1f - Mathf.Exp(-dt * 22f));
            float z = lane.Mine ? 0f : -Mathf.Clamp((p.Idx - myIdx) * 1.1f, -0.8f, 8f) - 2.4f;
            var at = PalmMotion.Pos(new Vector3(LaneSlot(order) * PalmMotion.LaneGap, 0f, z));
            lane.Root.localPosition = lane.Placed ? Vector3.Lerp(lane.Root.localPosition, at, 1f - Mathf.Exp(-dt * 6f)) : at;
            lane.Placed = true;

            if (lane.Queue.Count > 0 && open) lane.Queue[0].Wake(now, lane.Faces[0] != null);
            float miss = lane.Racer.MissAge(now);
            for (int i = 0; i < lane.Queue.Count; i++)
                lane.Queue[i].PoseQueue(now, lane.Queue[i].Index - lane.Shown, i == 0 ? miss : -1f, lane.Racer.LongMiss, lane.Racer.MissSide);
            for (int i = lane.Aside.Count - 1; i >= 0; i--)
            {
                if (lane.Aside[i].PoseAside(now)) continue;
                Recycle(lane.Aside[i]);
                lane.Aside.RemoveAt(i);
            }

            if (actors != null && actors.TryGet(lane.EntityId, out var actor))
            {
                Dress(lane, actor.visualGameObject);
                lane.Racer.Borrow(actor.visualGameObject);
            }
            lane.Racer.Pose(now, p.Done);
            DrawFaces(lane, p, open, tick, now);
        }

        //  고른 옷·머리·살색·모자·표정을 입힌다. 이 맵에는 그 일을 하는 다른 그림 코드가 없다.
        private void Dress(Lane lane, GameObject visual)
        {
            if (visual == null || lane.Dressed == visual) return;
            lane.Dressed = visual;
            if (ChibiDresser.IsChibi(visual)) ChibiDresser.Dress(visual, null, entityRegistry?.Get(lane.EntityId)?.Get<PlayerLook>(), catalog, colors);
        }

        /// <summary>지금 보여 줄 문제. 벌을 받는 동안엔 방금 틀린 문제를 그대로 둔다(HUD가 그 정답을 알려 준다).</summary>
        public static PalmQuestion? ShownQuestion(PalmMatch match, PalmPlayer p, long tick)
        {
            if (p == null || p.Idx >= match.Height) return null;
            bool stunned = p.Tries > 0 && tick >= 0 && tick < p.StunUntilTick;
            return match.Sequence.Question(p.Idx, stunned ? p.Tries - 1 : p.Tries);
        }

        private void DrawFaces(Lane lane, PalmPlayer p, bool open, long tick, float now)
        {
            var q = open && lane.Queue.Count > 0 ? ShownQuestion(state.Match, p, tick) : null;
            if (q == null)
            {
                foreach (var f in lane.Faces) f?.Hide();
                lane.FaceKey = (-1, -1);
                return;
            }
            var front = lane.Queue[0];
            bool stunned = p.Tries > 0 && tick >= 0 && tick < p.StunUntilTick;
            var key = (p.Idx, stunned ? p.Tries - 1 : p.Tries);
            if (lane.FaceKey != key)
            {
                lane.FaceKey = key;
                if (lane.Mine)
                {
                    Write(lane.Faces[0], q.Value.Word, q.Value.Ink);
                    Write(lane.Faces[1], q.Value.LeftWord, q.Value.LeftInk);
                    Write(lane.Faces[2], q.Value.RightWord, q.Value.RightInk);
                }
                //  모두 같은 순서로 문제를 푼다 — 앞선 사람의 문제를 보이면 내 다음 문제가 샌다.
                else foreach (var f in lane.Faces) f?.Show("?", HiddenInk, Color.clear, Color.clear, null, false);
            }
            //  문제판이 켜질 때 살짝 튀어나온다.
            float bump = 1f + 0.35f * (1f - PalmMotion.Out((now - front.WokenAt) / 0.14f));
            Stick(lane.Faces[0], front.Board, 0.075f, 2.4f * bump);
            Stick(lane.Faces[1], front.Palms[0], 0.125f, 1.35f);
            Stick(lane.Faces[2], front.Palms[1], 0.125f, 1.35f);
        }

        private static void Write(BrickWallFace face, int word, int ink) =>
            face?.Show(TriGrabPalette.ColorName(word), TriGrabPalette.Ink(ink), Color.clear, Color.clear, null, false);

        //  글자 판을 물건 앞면에 붙인다. 부모를 바꾸면 UI 문서가 트리를 새로 지으므로 자리만 따라간다.
        private static void Stick(BrickWallFace face, Transform to, float front, float scale)
        {
            if (face == null) return;
            face.Transform.SetPositionAndRotation(to.TransformPoint(PalmMotion.Pos(new Vector3(0f, 0f, front))), to.rotation);
            face.Transform.localScale = Vector3.one * (scale * to.lossyScale.x);
        }

        private void Clear(Lane lane)
        {
            foreach (var o in lane.Queue) Recycle(o);
            foreach (var o in lane.Aside) Recycle(o);
            lane.Queue.Clear();
            lane.Aside.Clear();
        }

        private void Recycle(PalmPupil pupil)
        {
            pupil.Hide();
            pool.Push(pupil);
        }

        private void Scroll(float shown)
        {
            float far = shown * PalmMotion.Step;
            floor.localPosition = new Vector3(0f, 0f, -Mathf.Repeat(far, PalmLook.TileLoop));
            for (int i = 0; i < GateCount; i++)
                gates[i].localPosition = new Vector3(0f, 0f, (i + 0.75f) * GateEvery - Mathf.Repeat(far, GateEvery));
        }

        private void Darken(float progress)
        {
            look.Sky.color = Color.Lerp(Color.white, Dusk, progress);
            horizon = PalmLook.Horizon * look.Sky.color;
            RenderSettings.fogColor = horizon;
        }

        private void Burst(Transform lane, float now)
        {
            for (int i = 0; i < 28; i++)
            {
                var t = BrickWallLook.MeshObject("Confetti", root.transform, look.Confetti[i % look.Confetti.Length], look.Body,
                    lane.localPosition + new Vector3(0f, 2.4f, 1f), UnityEngine.Random.rotation, Vector3.one * 0.6f).transform;
                var side = UnityEngine.Random.insideUnitCircle * 4.5f;
                bits.Add(new Bit
                {
                    T = t, Velocity = new Vector3(side.x, 4f + UnityEngine.Random.value * 5f, side.y),
                    Spin = UnityEngine.Random.insideUnitSphere * 700f, Until = now + 1.6f,
                });
            }
        }

        private void StepBits(float now, float dt)
        {
            for (int i = bits.Count - 1; i >= 0; i--)
            {
                var b = bits[i];
                if (now >= b.Until || b.T == null)
                {
                    if (b.T != null) BrickWallLook.Kill(b.T.gameObject);
                    bits.RemoveAt(i);
                    continue;
                }
                b.Velocity += Vector3.down * (14f * dt);
                b.T.localPosition += b.Velocity * dt;
                b.T.Rotate(b.Spin * dt, Space.Self);
                bits[i] = b;
            }
        }

        // ---------------------------------------------------------------- 카메라·안개

        private void PlaceCamera(float dt)
        {
            if (camera == null)
            {
                camera = cameraController != null ? cameraController.MainCamera : null;
                if (camera == null) return;
                clearFlags = camera.clearFlags;
                background = camera.backgroundColor;
                fieldOfView = camera.fieldOfView;
                farClip = camera.farClipPlane;
            }
            shake *= Mathf.Exp(-dt * 9f);
            float s = FlappyDisplayPrefs.ShakeOff ? 0f : shake;
            float sx = (UnityEngine.Random.value - 0.5f) * s, sy = (UnityEngine.Random.value - 0.5f) * s;
            float back = PalmMotion.CameraBack(camera.aspect);
            var from = PalmMotion.Pos(new Vector3(sx, 2.95f + back * 0.35f + sy, 4.9f * back));
            var to = PalmMotion.Pos(new Vector3(0f, 1.72f, -2f));
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = horizon;
            camera.fieldOfView = 48f;
            camera.farClipPlane = Mathf.Max(farClip, 150f);
            camera.transform.SetPositionAndRotation(Origin + from, Quaternion.LookRotation(to - from));
        }

        private void SaveFog()
        {
            fog = RenderSettings.fog;
            fogMode = RenderSettings.fogMode;
            fogColor = RenderSettings.fogColor;
            fogStart = RenderSettings.fogStartDistance;
            fogEnd = RenderSettings.fogEndDistance;
            fogSaved = true;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = PalmLook.Horizon;
            RenderSettings.fogStartDistance = 26f;
            RenderSettings.fogEndDistance = 74f;
        }

        /// <summary>이름표를 달 자리(머리 위). 안 그리는 선수면 false.</summary>
        public bool TryHead(string entityId, out Vector3 world)
        {
            world = default;
            foreach (var lane in lanes)
                if (lane.EntityId == entityId)
                {
                    world = lane.Root.TransformPoint(new Vector3(0f, 2.15f, 0f));
                    return true;
                }
            return false;
        }

        public void Dispose()
        {
            if (driver != null) BrickWallLook.Kill(driver.gameObject);
            driver = null;
            foreach (var lane in lanes)
            {
                lane.Racer.Return();
                foreach (var f in lane.Faces) f?.Destroy();
            }
            lanes.Clear();
            bits.Clear();
            if (root != null) BrickWallLook.Kill(root);
            root = null;
            look?.Dispose();
            look = null;
            if (camera != null)
            {
                camera.clearFlags = clearFlags;
                camera.backgroundColor = background;
                camera.fieldOfView = fieldOfView;
                camera.farClipPlane = farClip;
            }
            camera = null;
            if (!fogSaved) return;
            fogSaved = false;
            RenderSettings.fog = fog;
            RenderSettings.fogMode = fogMode;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogStartDistance = fogStart;
            RenderSettings.fogEndDistance = fogEnd;
        }
    }
}
