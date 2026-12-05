using System;
using System.Collections.Generic;
using LOP.TriGrab.Brick;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 선수마다 층진 받침대(내 색 띠)와 벽돌 탑(보이는 최대 5개)을 세운다. 벽돌은 모서리가 둥근 얼룩 돌, 방해 벽돌은 나무 상자(첫 방에 금).
    /// 맨 아래 벽돌만 앞면 글자, 위는 빈 얼굴판.
    /// 벽돌이 깨지면 맨 아래가 덩어리·판 조각·부스러기·먼지로 부서지고(<see cref="BrickWallFx"/>) 탑이 0.11초에 한 칸 내려앉는다.
    /// 방해 상자는 첫 방에 금·나뭇조각, 둘째 방에 부서진다. 내 쾅!·퍽!·빡!·쩍!은 탑 옆 위쪽 빈자리, 남의 팅!은 작게(내 얼굴판·판 넷에 걸리면 안 그림).
    /// 틀리면 옆면에 불꽃이 튀고 내 것은 "팅!", 0.17초 뒤 내 머리 옆에 "띠용~".
    /// 방해 상자는 보낸 탑 위에서 받는 탑 둘째 칸으로 포물선을 그리며 날아가고(<see cref="BrickWallJunkFlight"/>), 떨어지면 흙먼지와 함께
    /// 위쪽 벽돌만 납작해진다(맨 아래 그대로). 내가 보내면 "발사!", 내 탑에 떨어지면 "쿵!".
    /// 다 허물면 색종이·"완주!" 도장·관중 환호. 사건은 <see cref="Fx"/>로도 알린다(소리가 붙는 자리).
    /// 게임 규칙은 모르고 상태를 읽어 그리기만 한다. 내 탑은 내 예측(state.Me), 남의 탑은 서버 상태.
    /// </summary>
    public class BrickWallTowersView : IStartable, IDisposable
    {
        private static readonly string[] HitWords = { "쾅!", "퍽!", "빡!" };
        private static readonly Color HitWordColor = Hex("#fff3b0");
        private static readonly Color CrackWordColor = Hex("#ffd9a0");
        private static readonly Color MissWordColor = Hex("#d9e6ff");
        private static readonly Color StampColor = Hex("#ff4d6d");
        private static readonly Color BoingColor = Hex("#ffd9f0");
        private static readonly Color LaunchColor = Hex("#ffd23f");
        private static readonly Color LandColor = Hex("#ffb0b0");

        /// <summary>틀린 뒤 "띠용~"이 뜨기까지(초) — 시안은 쨍 소리 0.17초 뒤 띠용.</summary>
        public const float BoingDelay = 0.17f;
        /// <summary>동시에 그리는 방해 상자 수 상한.</summary>
        public const int MaxCrates = 8;

        private static readonly Color BottomBackground = Hex("#16121f");
        private static readonly Color BottomBorder = Hex("#c9b8ff");
        private static readonly Color JunkText = Hex("#ffe2b0");

        private sealed class Slot
        {
            public GameObject Root;
            public Renderer Body, Quad;
            public BrickWallFace Face;
            public int Signature = int.MinValue;
            public bool Junk;
            public int Ink, Emoji;
        }

        private sealed class Tower
        {
            public GameObject Root;
            public readonly List<Slot> Slots = new List<Slot>();
            public int LastIdx = -1;
            public float DropStart = -100f;
            public float SquashStart = -100f;
            public bool WasDone;
        }

        private sealed class Flight
        {
            public string From, To;
            public long LandTick;
            public float SeenAt;
            public Vector3 Spin;
            public Transform Crate;
            public bool Present, Landed;
        }

        private struct PendingStun
        {
            public float At;
            public string EntityId;
            public bool Mine;
            public int Seat;
        }

        private readonly BrickWallClientState state;
        private readonly CameraController cameraController;
        private readonly BrickWallArenaDecor decor;
        private readonly BrickSwingTracker tracker = new BrickSwingTracker();
        private readonly Dictionary<string, Tower> towers = new Dictionary<string, Tower>();
        private readonly List<Slot> free = new List<Slot>();
        private readonly List<BrickPlayer> players = new List<BrickPlayer>();
        private readonly HashSet<string> alive = new HashSet<string>();
        private readonly List<string> gone = new List<string>();
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private readonly GameFramework.Runner.IRunner runner;
        private readonly Dictionary<(string, string, long), Flight> flights = new Dictionary<(string, string, long), Flight>();
        private readonly List<(string, string, long)> landedGone = new List<(string, string, long)>();
        private readonly List<Transform> freeCrates = new List<Transform>();
        private int cratesMade;
        //  내 발사는 예측으로 먼저 알린다 — 서버 상태로 같은 상자가 오면 두 번 알리지 않게 그 시각을 기억한다.
        private readonly List<float> myLaunches = new List<float>();
        private readonly List<PendingStun> stuns = new List<PendingStun>();
        //  내 "띠용~": 기절 끝 틱까지만 — 판이 끝나거나 보정으로 기절이 일찍 풀려도 남지 않게 매 프레임 확인한다.
        private bool boing;
        private int boingToken = -1;
        private Material baseMat, columnMat, topMat, tintMat, stoneMat, crateMat, stonePlateMat, cratePlateMat, crackedPlateMat;
        private Texture2D stoneTex, crateTex, stonePlateTex, cratePlateTex, crackedPlateTex;
        private Mesh brickMesh, plateMesh, ringMesh;
        private GameObject worldRoot;
        private BrickWallFx fx;
        private BrickWallPopText pops;
        private KnockbackLateUpdateDriver driver;
        private uint noise = 1234567u;

        public BrickWallTowersView(BrickWallClientState state, CameraController cameraController = null, BrickWallArenaDecor decor = null,
            GameFramework.Runner.IRunner runner = null)
        {
            this.state = state;
            this.cameraController = cameraController;
            this.decor = decor;
            this.runner = runner;
        }

        /// <summary>맞힘·금·깨짐·틀림·완주가 그려지는 순간마다. 소리는 여기에 붙는다(내 것은 <see cref="BrickWallFxEvent.Mine"/>).</summary>
        public event Action<BrickWallFxEvent> Fx;

        /// <summary>내 선수 아이디(소리가 "나에게 온 방해 상자"를 가를 때 쓴다).</summary>
        public string MyEntityId => state.MyEntityId;

        /// <summary>깨짐 조각(시험용).</summary>
        public BrickWallFx Pieces => fx;

        /// <summary>선수 탑의 아래서 i번째 벽돌(시험용). 없으면 null.</summary>
        public Transform SlotOf(string entityId, int i)
            => towers.TryGetValue(entityId, out var t) && i >= 0 && i < t.Slots.Count ? t.Slots[i].Root.transform : null;

        /// <summary>내 "띠용~"이 떠 있어야 하나(시험용 — 에디터 시험에선 글자 자체는 만들지 않는다).</summary>
        public bool BoingShown => boing;

        /// <summary>지금 날아가는 방해 상자(시험용).</summary>
        public void Crates(List<Transform> into)
        {
            into.Clear();
            foreach (var f in flights.Values) if (f.Crate != null) into.Add(f.Crate);
        }

        /// <summary>선수 탑 꼭대기 위 월드 자리(이름표용). 아직 상태를 못 받았으면 false.</summary>
        public bool TryTowerTop(string entityId, out Vector3 world)
        {
            world = default;
            if (state.Match == null) return false;
            BrickPlayer p = entityId == state.MyEntityId && state.Me != null ? state.Me : state.Match.Get(entityId);
            if (p == null) return false;
            world = BrickWallLayout.TowerTopWorld(p.Seat, state.Match.Players.Count, p.Remaining);
            return true;
        }

        public void Start()
        {
            baseMat = CardRushDraw.Opaque("BrickWall_PedestalBase", BrickWallLook.PedestalBase);
            columnMat = CardRushDraw.Opaque("BrickWall_PedestalColumn", BrickWallLook.PedestalColumn);
            topMat = CardRushDraw.Opaque("BrickWall_PedestalTop", BrickWallLook.PedestalTop);
            tintMat = CardRushDraw.Opaque("BrickWall_SeatTint", Color.white);
            stoneTex = BrickWallLook.StoneSpeckle();
            crateTex = BrickWallLook.CrateSpeckle();
            stonePlateTex = BrickWallLook.PlateTexture(BrickWallLook.Plate.Stone);
            cratePlateTex = BrickWallLook.PlateTexture(BrickWallLook.Plate.Crate);
            crackedPlateTex = BrickWallLook.PlateTexture(BrickWallLook.Plate.CrateCracked);
            stoneMat = BrickWallLook.Toon("BrickWall_Stone", BrickWallLook.Stone, stoneTex);
            crateMat = BrickWallLook.Toon("BrickWall_Crate", BrickWallLook.Crate, crateTex);
            stonePlateMat = BrickWallLook.Unlit("BrickWall_StonePlate", Color.white, stonePlateTex);
            cratePlateMat = BrickWallLook.Unlit("BrickWall_CratePlate", Color.white, cratePlateTex);
            crackedPlateMat = BrickWallLook.Unlit("BrickWall_CrackedPlate", Color.white, crackedPlateTex);
            brickMesh = BrickWallLook.RoundedBoxMesh(new Vector3(BrickWallLayout.BrickW, BrickWallLayout.BrickH, BrickWallLayout.BrickD), BrickWallLook.BrickCorner);
            plateMesh = BrickWallLook.PlateMesh(BrickWallLayout.BrickW - 0.05f, BrickWallLayout.BrickH - 0.04f);
            ringMesh = BrickWallLook.RingMesh(0.875f, 0.95f, 40);
            worldRoot = new GameObject("BrickWallTowers");
            fx = new BrickWallFx(worldRoot.transform);
            pops = new BrickWallPopText(worldRoot.transform);
            driver = KnockbackLateUpdateDriver.Create("BrickWallTowersDriver", Refresh);
        }

        /// <summary>한 프레임 그리기(LateUpdate가 부른다 — 시험에서도 직접 부른다).</summary>
        public void Refresh() => Refresh(Time.time, Time.deltaTime);

        /// <summary>시각을 넣어 한 프레임 그리기(시험용 — 에디터 시험에선 Time이 흐르지 않는다).</summary>
        public void Refresh(float now, float dt) => Refresh(now, dt, TriGrabRenderTicks.Local(runner));

        /// <summary>시각과 그리는 틱을 넣어 한 프레임 그리기(시험용 — 방해 상자 비행은 틱으로 잰다).</summary>
        public void Refresh(float now, float dt, double tick)
        {
            var cam = Camera;
            fx.Step(dt, cam != null ? cam.transform.rotation : (Quaternion?)null);
            pops.Step(now, cam);
            if (state.Match == null)
            {
                ClearStuns();
                return;
            }
            int n = state.Match.Players.Count;
            BrickWallViewPlayers.Collect(state, players);

            alive.Clear();
            foreach (var p in players)
            {
                alive.Add(p.EntityId);
                if (!towers.TryGetValue(p.EntityId, out var tower))
                {
                    tower = BuildTower(p);
                    towers[p.EntityId] = tower;
                }
                PlaceTower(tower, p, n, now);
            }
            StepStuns(now, n, tick);
            StepFlights(now, tick, n);

            gone.Clear();
            foreach (var pair in towers) if (!alive.Contains(pair.Key)) gone.Add(pair.Key);
            foreach (var id in gone)
            {
                foreach (var s in towers[id].Slots) Release(s);
                BrickWallLook.Kill(towers[id].Root);
                towers.Remove(id);
                tracker.Forget(id);
            }
        }

        private Camera Camera => cameraController != null ? cameraController.MainCamera : null;

        private Tower BuildTower(BrickPlayer p)
        {
            var root = new GameObject("Tower_" + p.Seat);
            root.transform.SetParent(worldRoot.transform, false);
            //  층진 받침대: 넓은 밑판 → 기둥 → 내 색 띠 → 윗판(시안 비율). 띠는 머리와 맨 아래 벽돌 사이 보이는 높이에 둔다.
            float w = BrickWallLayout.BrickW, d = BrickWallLayout.BrickD, top = BrickWallLayout.PedestalH;
            CardRushDraw.Box("PedestalBase", root.transform, new Vector3(0f, 0.09f, 0f), new Vector3(w + 0.4f, 0.18f, d + 0.4f), baseMat);
            CardRushDraw.Box("PedestalColumn", root.transform, new Vector3(0f, (0.18f + top - 0.06f) * 0.5f, 0f), new Vector3(w + 0.17f, top - 0.24f, d + 0.17f), columnMat);
            var stripe = CardRushDraw.Box("PedestalStripe", root.transform, new Vector3(0f, top - 0.24f, 0f), new Vector3(w + 0.18f, 0.08f, d + 0.18f), tintMat);
            CardRushDraw.Tint(stripe.GetComponent<Renderer>(), block, TriGrabPalette.Seat(p.Seat), 1f);
            CardRushDraw.Box("PedestalTop", root.transform, new Vector3(0f, top - 0.03f, 0f), new Vector3(w + 0.25f, 0.06f, d + 0.25f), topMat);

            var seat = TriGrabPalette.Seat(p.Seat);
            var pad = CardRushDraw.Primitive(PrimitiveType.Cylinder, "Pad", root.transform, tintMat);
            pad.transform.localPosition = new Vector3(0f, BrickWallArenaDecor.CourtY + 0.01f, BrickWallSeats.BodyOffset);
            pad.transform.localScale = new Vector3(1.9f, 0.01f, 1.9f);
            CardRushDraw.Tint(pad.GetComponent<Renderer>(), block, seat * 0.5f, 1f);
            var ring = BrickWallLook.MeshObject("PadRing", root.transform, ringMesh, tintMat,
                new Vector3(0f, BrickWallArenaDecor.CourtY + 0.022f, BrickWallSeats.BodyOffset), Quaternion.identity, Vector3.one);
            CardRushDraw.Tint(ring.GetComponent<Renderer>(), block, seat, 1f);
            return new Tower { Root = root, WasDone = p.Done };
        }

        private void PlaceTower(Tower tower, BrickPlayer p, int n, float now)
        {
            tower.Root.transform.SetPositionAndRotation(BrickWallSeats.TowerPos(p.Seat, n), BrickWallLayout.FrameRotation(p.Seat, n));

            if (tracker.Detect(p, out var swing)) OnSwing(tower, p, n, swing, now);
            if (tower.LastIdx >= 0 && p.Idx > tower.LastIdx) tower.DropStart = now;
            tower.LastIdx = p.Idx;
            if (p.Done && !tower.WasDone) OnFinish(tower, p, n, now);
            tower.WasDone = p.Done;

            int want = BrickWallLayout.VisibleCount(p.Remaining);
            while (tower.Slots.Count < want) tower.Slots.Add(Take(tower.Root.transform));
            while (tower.Slots.Count > want)
            {
                Release(tower.Slots[tower.Slots.Count - 1]);
                tower.Slots.RemoveAt(tower.Slots.Count - 1);
            }

            float drop = BrickWallLayout.DropOffset(now - tower.DropStart);
            var squash = BrickWallJunkFlight.Squash(now - tower.SquashStart);
            for (int i = 0; i < tower.Slots.Count; i++)
            {
                var slot = tower.Slots[i];
                slot.Root.transform.localPosition = new Vector3(0f, BrickWallLayout.BrickCenterY(i) + drop, 0f);
                slot.Root.transform.localRotation = Quaternion.identity;
                //  방해 상자가 떨어지면 위쪽 벽돌만 납작해진다 — 맨 아래(읽는 벽돌)는 그대로.
                slot.Root.transform.localScale = i == 0 ? Vector3.one : new Vector3(squash.x, squash.y, 1f);
                Apply(slot, p.Queue[p.Idx + i], i == 0);
            }
        }

        private void OnSwing(Tower tower, BrickPlayer p, int n, BrickSwingTracker.Swing swing, float now)
        {
            bool mine = p.EntityId == state.MyEntityId;
            var towerPos = tower.Root.transform.position;
            var frame = tower.Root.transform.rotation;
            var at = towerPos + frame * BrickWallHammerPose.HitPoint(swing.Dir);
            var e = new BrickWallFxEvent { EntityId = p.EntityId, Mine = mine, Dir = swing.Dir, Position = at, Junk = swing.BrokenJunk };
            int popSide = -BrickWallHammerPose.Side(swing.Dir);

            if (!swing.Ok)
            {
                Emit(e, BrickWallFxKind.Miss);
                fx.Sparks(towerPos, frame, swing.Dir, mine);
                if (mine) MyPop("팅!", MissWordColor, popSide, now, BrickWallPopLayout.MissFont);
                else OtherMissPop(tower, swing.Dir, n, now);
                stuns.Add(new PendingStun { At = now + BoingDelay, EntityId = p.EntityId, Mine = mine, Seat = p.Seat });
                return;
            }
            Emit(e, BrickWallFxKind.Hit);
            if (swing.Broke)
            {
                //  맨 아래 벽돌은 바로 빠지고(탑이 한 칸 위에서 내려앉기 시작) 그 자리에서 조각이 튄다.
                if (tower.Slots.Count > 0)
                {
                    Release(tower.Slots[0]);
                    tower.Slots.RemoveAt(0);
                }
                fx.Break(towerPos, frame, swing.Dir, swing.BrokenJunk, TriGrabPalette.Ink(swing.BrokenInk), mine);
                Emit(e, BrickWallFxKind.Break);
                if (mine && !swing.BrokenJunk) MyPop(HitWords[NoiseIndex(HitWords.Length)], HitWordColor, popSide, now);
                //  다섯 번 연속 맞히면 규칙이 방해 상자를 보낸다(연속 칸이 0으로 돌아간다). 서버 상태보다 먼저 "발사!".
                if (mine && !swing.BrokenJunk && p.Streak == 0 && HasJunkTarget(p.EntityId)) MyLaunch(p, n, now);
            }
            else if (swing.BrokenJunk)
            {
                fx.Crack(towerPos, frame, swing.Dir, mine);
                Emit(e, BrickWallFxKind.Crack);
                if (mine) MyPop("쩍!", CrackWordColor, popSide, now);
            }
        }

        private void OnFinish(Tower tower, BrickPlayer p, int n, float now)
        {
            bool mine = p.EntityId == state.MyEntityId;
            var t = tower.Root.transform;
            fx.Confetti(t.position, t.rotation, mine);
            decor?.Cheer(mine ? 1f : 0.4f);
            Emit(new BrickWallFxEvent { EntityId = p.EntityId, Mine = mine, Dir = -1, Position = t.position + Vector3.up * BrickWallLayout.PedestalH }, BrickWallFxKind.Finish);
            var cam = Camera;
            if (!mine || cam == null) return;
            //  다 허물어 얼굴판이 없어진 자리에 도장을 찍는다(시안: 얼굴판 가운데에서 위로 40).
            var face = cam.WorldToViewportPoint(BrickWallLayout.BottomBrickFront(p.Seat, n));
            if (face.z <= 0f) return;
            var size = BrickWallPopLayout.PanelSize(cam.aspect);
            pops.Show("완주!", StampColor, new Vector2(face.x, face.y + 40f * 1080f / 585f / size.y), face.z, BrickWallPopLayout.StampFont, 0.12f, now,
                duration: 2.2f, rise: 0f, stamp: true);
        }

        /// <summary>내 소리 글자: 탑 옆 위쪽 빈자리(망치가 친 쪽).</summary>
        private void MyPop(string text, Color color, int side, float now, float font = BrickWallPopLayout.MyFont)
        {
            var cam = Camera;
            if (cam == null || state.Me == null || state.Match == null) return;
            var face = cam.WorldToViewportPoint(BrickWallLayout.BottomBrickFront(state.Me.Seat, state.Match.Players.Count));
            if (face.z <= 0f) return;
            var center = BrickWallPopLayout.MyPopCenter(face, side);
            float tilt = side * (0.1f + (Noise() + 1f) * 0.06f);
            pops.Show(text, color, center, face.z, font, tilt, now);
        }

        /// <summary>얼굴판 기준 자리에 띄우는 내 글자("발사!"·"쿵!").</summary>
        private void FacePop(string text, Color color, Func<Vector2, Vector2> place, float font, float tilt, float duration, float now)
        {
            var cam = Camera;
            if (cam == null || state.Me == null || state.Match == null) return;
            var face = cam.WorldToViewportPoint(BrickWallLayout.BottomBrickFront(state.Me.Seat, state.Match.Players.Count));
            if (face.z <= 0f) return;
            pops.Show(text, color, place(face), face.z, font, tilt, now, duration: duration, rise: BrickWallPopLayout.BigRise);
        }

        // ---------------------------------------------------------------- 기절

        private void StepStuns(float now, int n, double tick)
        {
            //  판이 끝나면 기절 연출도 끝난다 — 띠용·Stun 사건을 내지 않는다.
            if (state.Match.Phase == BrickPhase.Over)
            {
                ClearStuns();
                return;
            }
            if (boing && !MyStunned(tick)) HideBoing();
            for (int i = stuns.Count - 1; i >= 0; i--)
            {
                var s = stuns[i];
                if (s.At > now) continue;
                stuns.RemoveAt(i);
                if (s.Mine && !MyStunned(tick)) continue;   //  띠용 전에 이미 풀렸다
                var head = BrickWallSeats.BodyPos(s.Seat, n) + Vector3.up * BrickWallPopLayout.HeadHeight;
                Emit(new BrickWallFxEvent { EntityId = s.EntityId, Mine = s.Mine, Dir = -1, Position = head }, BrickWallFxKind.Stun);
                if (!s.Mine) continue;
                HideBoing();
                boing = true;
                var cam = Camera;
                if (cam == null) continue;
                var v = cam.WorldToViewportPoint(head);
                if (v.z <= 0f) continue;
                //  글자 수명은 남은 기절만큼(틱을 모르면 규칙의 기절 길이) — 위에서 끝 틱에 바로 끈다.
                float left = double.IsNaN(tick)
                    ? BrickConfig.StunTicks * BrickConfig.TickSeconds - BoingDelay
                    : (float)((state.Me.StunUntilTick - tick) * BrickConfig.TickSeconds);
                boingToken = pops.Show("띠용~", BoingColor, BrickWallPopLayout.BoingCenter(v), v.z, BrickWallPopLayout.BoingFont, -0.12f, now, duration: left, rise: 0f);
            }
        }

        /// <summary>내 선수가 지금 그리는 틱에 기절 중인가. 틱을 모르면 기절로 본다(그땐 글자 수명이 규칙의 기절 길이로 끝난다).</summary>
        private bool MyStunned(double tick)
            => state.Me != null && (double.IsNaN(tick) || BrickWallStunFx.IsStunned(state.Me.StunUntilTick, tick));

        private void HideBoing()
        {
            pops?.Hide(boingToken);
            boingToken = -1;
            boing = false;
        }

        private void ClearStuns()
        {
            stuns.Clear();
            HideBoing();
        }

        // ---------------------------------------------------------------- 방해 상자

        /// <summary>규칙이 방해 상자를 보낼 상대가 있나(나 말고 자리를 지키는 미완주).</summary>
        private bool HasJunkTarget(string from)
        {
            foreach (var o in state.Match.Players)
            {
                if (o.EntityId != from && o.Active && !o.Done) return true;
            }
            return false;
        }

        private void MyLaunch(BrickPlayer p, int n, float now)
        {
            myLaunches.Add(now);
            AnnounceLaunch(p.EntityId, null, true, BrickWallJunkFlight.LaunchPoint(p.Seat, n), now);
        }

        private void AnnounceLaunch(string from, string to, bool mine, Vector3 at, float now)
        {
            Emit(new BrickWallFxEvent { EntityId = from, Target = to, Mine = mine, Dir = -1, Position = at, Junk = true }, BrickWallFxKind.JunkLaunch);
            if (!mine) return;
            FacePop("발사!", LaunchColor, BrickWallPopLayout.LaunchCenter, BrickWallPopLayout.LaunchFont, -0.15f, 0.8f, now);
            decor?.Cheer(0.6f);
        }

        private BrickPlayer PlayerOf(string id)
        {
            if (id == state.MyEntityId && state.Me != null) return state.Me;
            return state.Match.Get(id);
        }

        private void StepFlights(float now, double tick, int n)
        {
            myLaunches.RemoveAll(t => now - t > 1.5f);
            foreach (var f in flights.Values) f.Present = false;
            foreach (var inc in state.Match.Incoming)
            {
                var key = (inc.From, inc.To, inc.LandTick);
                if (!flights.TryGetValue(key, out var f))
                {
                    f = new Flight
                    {
                        From = inc.From, To = inc.To, LandTick = inc.LandTick, SeenAt = now,
                        Spin = new Vector3(3f + (Noise() + 1f) * 3f, (Noise() + 1f) * 2f, (Noise() + 1f) * 3f),   //  시안 값(라디안/초)
                    };
                    flights[key] = f;
                    OnFlightSeen(f, n, now);
                }
                f.Present = true;
            }

            landedGone.Clear();
            foreach (var pair in flights)
            {
                var f = pair.Value;
                float k = BrickWallJunkFlight.Progress(f.LandTick, tick) ?? Mathf.Clamp01((now - f.SeenAt) / BrickWallJunkFlight.Seconds);
                var to = PlayerOf(f.To);
                if (!f.Landed && (k >= 1f || !f.Present))
                {
                    f.Landed = true;
                    //  다 날기 전에 목록에서 빠졌으면 서버가 이미 떨어뜨렸다 — 받는 사람이 아직 허무는 중일 때만 착지로 그린다.
                    if (to != null && !to.Done && state.Match.Phase != BrickPhase.Over) Land(f, to, n, now);
                }
                if (!f.Present) landedGone.Add(pair.Key);
                if (f.Landed || to == null)
                {
                    ReleaseCrate(f);
                    continue;
                }
                if (f.Crate == null) f.Crate = TakeCrate();
                if (f.Crate == null) continue;
                var from = PlayerOf(f.From);
                var b = BrickWallJunkFlight.LandPoint(to.Seat, n);
                var a = from != null ? BrickWallJunkFlight.LaunchPoint(from.Seat, n) : b + Vector3.up * 4f;
                f.Crate.SetPositionAndRotation(BrickWallJunkFlight.Position(a, b, k),
                    BrickWallJunkFlight.Rotation(BrickWallLayout.FrameRotation(to.Seat, n), f.Spin, k));
            }
            foreach (var key in landedGone) flights.Remove(key);
        }

        private void OnFlightSeen(Flight f, int n, float now)
        {
            bool mine = f.From == state.MyEntityId;
            if (mine && myLaunches.Count > 0)
            {
                myLaunches.RemoveAt(0);   //  예측으로 이미 "발사!"를 띄웠다
                return;
            }
            var from = PlayerOf(f.From);
            var at = from != null ? BrickWallJunkFlight.LaunchPoint(from.Seat, n) : Vector3.zero;
            AnnounceLaunch(f.From, f.To, mine, at, now);
        }

        private void Land(Flight f, BrickPlayer to, int n, float now)
        {
            bool mine = f.To == state.MyEntityId;
            var at = BrickWallJunkFlight.LandPoint(to.Seat, n);
            if (towers.TryGetValue(f.To, out var tower)) tower.SquashStart = now;
            fx.Land(at, BrickWallLayout.FrameRotation(to.Seat, n), mine);
            Emit(new BrickWallFxEvent { EntityId = f.To, Mine = mine, Dir = -1, Position = at, Junk = true, Target = f.To }, BrickWallFxKind.JunkLand);
            if (mine) FacePop("쿵!", LandColor, BrickWallPopLayout.LandCenter, BrickWallPopLayout.LandFont, 0.12f, 0.7f, now);
        }

        private Transform TakeCrate()
        {
            if (freeCrates.Count > 0)
            {
                var t = freeCrates[freeCrates.Count - 1];
                freeCrates.RemoveAt(freeCrates.Count - 1);
                t.gameObject.SetActive(true);
                return t;
            }
            if (cratesMade >= MaxCrates) return null;
            cratesMade++;
            var root = new GameObject("JunkCrate");
            root.transform.SetParent(worldRoot.transform, false);
            root.transform.localScale = Vector3.one * BrickWallJunkFlight.CrateScale;
            BrickWallLook.MeshObject("Body", root.transform, brickMesh, crateMat, Vector3.zero, Quaternion.identity, Vector3.one);
            //  돌며 날아가니 앞뒤 둘 다 판자 판.
            BrickWallLook.MeshObject("Front", root.transform, plateMesh, cratePlateMat, new Vector3(0f, 0f, BrickWallLayout.FrontZ), Quaternion.identity, Vector3.one);
            BrickWallLook.MeshObject("Back", root.transform, plateMesh, cratePlateMat, new Vector3(0f, 0f, -BrickWallLayout.FrontZ), Quaternion.Euler(0f, 180f, 0f), Vector3.one);
            return root.transform;
        }

        private void ReleaseCrate(Flight f)
        {
            if (f.Crate == null) return;
            f.Crate.gameObject.SetActive(false);
            freeCrates.Add(f.Crate);
            f.Crate = null;
        }

        /// <summary>남의 팅!: 그 탑 망치 자리 위에 작게. 내 얼굴판·판 넷에 걸리면 그리지 않는다.</summary>
        private void OtherMissPop(Tower tower, int dir, int n, float now)
        {
            var cam = Camera;
            if (cam == null) return;
            var world = tower.Root.transform.TransformPoint(BrickWallHammerPose.HitPoint(dir) + Vector3.up * 0.3f);
            var v = cam.WorldToViewportPoint(world);
            if (v.z <= 0f || v.x < 0f || v.x > 1f || v.y < 0f || v.y > 1f) return;
            var rect = BrickWallPopLayout.Bounds(v, "팅!", BrickWallPopLayout.OtherFont, cam.aspect, peak: 1.2f, tilt: 0f, rise: 0f);
            int mySeat = state.Me != null ? state.Me.Seat : -1;
            if (BrickWallPopLayout.Blocked(rect, cam, mySeat, n)) return;
            pops.Show("팅!", MissWordColor, v, v.z, BrickWallPopLayout.OtherFont, 0f, now, duration: 0.29f, delay: 0.06f, rise: 0f);
        }

        private void Emit(BrickWallFxEvent e, BrickWallFxKind kind)
        {
            e.Kind = kind;
            Fx?.Invoke(e);
        }

        private int NoiseIndex(int count) => Mathf.Clamp((int)((Noise() + 1f) * 0.5f * count), 0, count - 1);

        private Slot Take(Transform parent)
        {
            Slot slot;
            if (free.Count > 0)
            {
                slot = free[free.Count - 1];
                free.RemoveAt(free.Count - 1);
                slot.Root.transform.SetParent(parent, false);
                slot.Signature = int.MinValue;
                return slot;
            }
            slot = new Slot { Root = new GameObject("Brick") };
            slot.Root.transform.SetParent(parent, false);
            slot.Body = BrickWallLook.MeshObject("Body", slot.Root.transform, brickMesh, stoneMat, Vector3.zero, Quaternion.identity, Vector3.one).GetComponent<Renderer>();
            slot.Quad = BrickWallLook.MeshObject("Front", slot.Root.transform, plateMesh, stonePlateMat,
                new Vector3(0f, 0f, BrickWallLayout.FrontZ), Quaternion.identity, Vector3.one).GetComponent<Renderer>();
            return slot;
        }

        private void Release(Slot slot)
        {
            slot.Root.transform.SetParent(worldRoot.transform, false);
            slot.Root.transform.position = new Vector3(0f, -1000f, 0f);
            slot.Face?.Hide();
            slot.Signature = int.MinValue;
            free.Add(slot);
        }

        private void Apply(Slot slot, BrickCell c, bool bottom)
        {
            int sig = c.Junk ? 1000 + c.Emoji * 10 + Mathf.Clamp(c.Hp, 0, 9) : bottom ? 100 + c.Word * 4 + c.Ink : 0;
            slot.Junk = c.Junk;
            slot.Ink = c.Ink;
            slot.Emoji = c.Emoji;
            if (sig == slot.Signature) return;
            slot.Signature = sig;
            slot.Body.sharedMaterial = c.Junk ? crateMat : stoneMat;
            slot.Quad.sharedMaterial = !c.Junk ? stonePlateMat : c.Hp > 1 ? cratePlateMat : crackedPlateMat;

            if (!c.Junk && !bottom)
            {
                slot.Face?.Hide();
                return;
            }
            if (slot.Face == null)
            {
                slot.Face = BrickWallFace.Create("Face", slot.Root.transform);
                if (slot.Face == null) return;
                slot.Face.Transform.localPosition = new Vector3(0f, 0f, BrickWallLayout.FaceZ);
                slot.Face.Transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }
            if (c.Junk)
            {
                //  바탕은 비워 둔다 — 상자 판자·금(앞면 판 텍스처)이 글자 뒤로 보인다.
                slot.Face.Show(c.Hp > 1 ? "두 번!" : "한 번 더", JunkText, Color.clear, Color.clear, TriGrabCritters.LoadTexture(4 + c.Emoji), true);
            }
            else
            {
                slot.Face.Show(TriGrabPalette.ColorName(c.Word), TriGrabPalette.Ink(c.Ink), BottomBackground, BottomBorder, null, false);
            }
        }

        private float Noise()
        {
            noise = noise * 1664525u + 1013904223u;
            return ((noise >> 8) & 0xFFFF) / 32768f - 1f;
        }

        private static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }

        public void Dispose()
        {
            if (driver != null) BrickWallLook.Kill(driver.gameObject);
            pops?.Dispose();
            fx?.Dispose();
            if (worldRoot != null) BrickWallLook.Kill(worldRoot);
            foreach (UnityEngine.Object o in new UnityEngine.Object[]
                     {
                         baseMat, columnMat, topMat, tintMat, stoneMat, crateMat, stonePlateMat, cratePlateMat, crackedPlateMat,
                         stoneTex, crateTex, stonePlateTex, cratePlateTex, crackedPlateTex, brickMesh, plateMesh, ringMesh,
                     })
            {
                BrickWallLook.Kill(o);
            }
        }
    }
}
