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
    /// 선수 입장(<see cref="BrickWallIntro"/>) 동안 벽돌 탑은 자리 순서대로 하늘에서 떨어져 받침대에 쿵 닿고(흙먼지, 위쪽 벽돌만 납작),
    /// 입장이 지난 뒤 들어온 사람에겐 처음부터 내려앉아 있다. 방해 상자 날리기 연출은 없다(규칙에서 껐다) — 탑에 낀 상자 벽돌은 그대로 그린다.
    /// 매 타격(시안 v7): 빠르기 판정(<see cref="BrickWallHitGrade"/>)에 따라 덩어리가 더 세게 흩어지고, 빠름·번개는 휘두른 궤적, 번개는 바깥쪽 번개 줄기.
    /// 내 판정 글자는 소리 글자 바로 아래. 남의 것은 번개 궤적만 작게.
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

        /// <summary>틀린 뒤 "띠용~"이 뜨기까지(초) — 시안은 쨍 소리 0.17초 뒤 띠용.</summary>
        public const float BoingDelay = 0.17f;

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
            /// <summary>입장 중 하늘에 떠 있는 걸 봤다 — 닿는 순간 한 번만 쿵을 낸다(입장이 지난 뒤 들어오면 쿵 없음).</summary>
            public bool Airborne;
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
        private readonly BrickGradeTracker grades = new BrickGradeTracker();
        private readonly Dictionary<string, Tower> towers = new Dictionary<string, Tower>();
        private readonly List<Slot> free = new List<Slot>();
        private readonly List<BrickPlayer> players = new List<BrickPlayer>();
        private readonly HashSet<string> alive = new HashSet<string>();
        private readonly List<string> gone = new List<string>();
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private readonly GameFramework.Runner.IRunner runner;
        //  지난 프레임의 입장 진행. 0(입장 전·모름)에서 곧장 1로 건너뛰면(늦게 들어옴) 착지 쿵을 내지 않는다.
        private float lastIntro;
        private readonly List<PendingStun> stuns = new List<PendingStun>();
        //  내 "띠용~": 기절 끝 틱까지만 — 판이 끝나거나 보정으로 기절이 일찍 풀려도 남지 않게 매 프레임 확인한다.
        private bool boing;
        private int boingToken = -1;
        private Material tintMat, crateMat, cratePlateMat, crackedPlateMat;
        private Texture2D cratePlateTex, crackedPlateTex;
        private Mesh plateMesh, ringMesh;
        private int slotsMade;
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

        /// <summary>맞힘·금·깨짐·틀림·완주·입장 착지가 그려지는 순간마다. 소리는 여기에 붙는다(내 것은 <see cref="BrickWallFxEvent.Mine"/>).</summary>
        public event Action<BrickWallFxEvent> Fx;

        /// <summary>깨짐 조각(시험용).</summary>
        public BrickWallFx Pieces => fx;

        /// <summary>선수마다 빠르기 판정·번개 연속·열기(망치 열기 색이 읽는다).</summary>
        public BrickGradeTracker Grades => grades;

        /// <summary>선수 탑의 아래서 i번째 벽돌(시험용). 없으면 null.</summary>
        public Transform SlotOf(string entityId, int i)
            => towers.TryGetValue(entityId, out var t) && i >= 0 && i < t.Slots.Count ? t.Slots[i].Root.transform : null;

        /// <summary>내 "띠용~"이 떠 있어야 하나(시험용 — 에디터 시험에선 글자 자체는 만들지 않는다).</summary>
        public bool BoingShown => boing;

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
            tintMat = CardRushDraw.Opaque("BrickWall_SeatTint", Color.white);
            cratePlateTex = BrickWallLook.PlateTexture(BrickWallLook.Plate.Crate);
            crackedPlateTex = BrickWallLook.PlateTexture(BrickWallLook.Plate.CrateCracked);
            //  방해 상자는 돌과 같은 FBX 메시에 상자 색 재질 하나만 입힌다(돌은 FBX 재질 그대로).
            crateMat = BrickWallLook.Toon("BrickWall_Crate", BrickWallLook.Crate);
            BrickWallLook.Rim(crateMat, BrickWallLook.RimLight, 0.28f, 3f);
            cratePlateMat = BrickWallLook.Unlit("BrickWall_CratePlate", Color.white, cratePlateTex);
            crackedPlateMat = BrickWallLook.Unlit("BrickWall_CrackedPlate", Color.white, crackedPlateTex);
            plateMesh = BrickWallLook.PlateMesh(BrickWallLayout.BrickW - 0.072f, BrickWallLayout.BrickH - 0.066f);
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

        /// <summary>시각과 그리는 틱을 넣어 한 프레임 그리기(시험용 — 입장 낙하·기절은 틱으로 잰다).</summary>
        public void Refresh(float now, float dt, double tick)
        {
            var cam = Camera;
            grades.Cool(dt);
            fx.Step(dt, cam != null ? cam.transform.rotation : (Quaternion?)null);
            pops.Step(now, cam);
            if (state.Match == null)
            {
                ClearStuns();
                return;
            }
            int n = state.Match.Players.Count;
            float intro = BrickWallIntro.Progress(state, tick);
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
                PlaceTower(tower, p, n, now, intro, lastIntro > 0f);
            }
            lastIntro = intro;
            StepStuns(now, n, tick);

            gone.Clear();
            foreach (var pair in towers) if (!alive.Contains(pair.Key)) gone.Add(pair.Key);
            foreach (var id in gone)
            {
                foreach (var s in towers[id].Slots) Release(s);
                BrickWallLook.Kill(towers[id].Root);
                towers.Remove(id);
                tracker.Forget(id);
                grades.Forget(id);
            }
        }

        private Camera Camera => cameraController != null ? cameraController.MainCamera : null;

        private Tower BuildTower(BrickPlayer p)
        {
            var root = new GameObject("Tower_" + p.Seat);
            root.transform.SetParent(worldRoot.transform, false);
            //  받침대는 FBX 하나. 자리 색 띠는 자식 Trim에 칠한다.
            var pedestal = UnityEngine.Object.Instantiate(BrickWallModels.Pedestal, root.transform);
            pedestal.name = "Pedestal";
            pedestal.transform.localPosition = Vector3.zero;
            pedestal.transform.localRotation = Quaternion.identity;
            foreach (var t in pedestal.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "Trim") continue;
                var tr = t.GetComponent<Renderer>();
                if (tr != null) CardRushDraw.Tint(tr, block, TriGrabPalette.Seat(p.Seat), 1f);
            }

            var seat = TriGrabPalette.Seat(p.Seat);
            var pad = CardRushDraw.Primitive(PrimitiveType.Cylinder, "Pad", root.transform, tintMat);
            pad.transform.localPosition = new Vector3(0f, BrickWallArenaDecor.CourtY + 0.01f, BrickWallSeats.BodyOffset);
            pad.transform.localScale = new Vector3(1.9f, 0.01f, 1.9f);
            CardRushDraw.Tint(pad.GetComponent<Renderer>(), block, seat * 0.5f, 1f);
            var ring = BrickWallLook.MeshObject("PadRing", root.transform, ringMesh, tintMat,
                new Vector3(0f, BrickWallArenaDecor.CourtY + 0.022f, BrickWallSeats.BodyOffset), Quaternion.identity, Vector3.one);
            CardRushDraw.Tint(ring.GetComponent<Renderer>(), block, seat, 1f);
            //  받침대는 그림자를 드리우고 받는다. 바닥에 붙은 자리 판·고리는 받기만.
            BrickWallLook.ShadowsOn(pedestal, true, true);
            BrickWallLook.ShadowsOn(pad, false, true);
            BrickWallLook.ShadowsOn(ring, false, true);
            return new Tower { Root = root, WasDone = p.Done };
        }

        private void PlaceTower(Tower tower, BrickPlayer p, int n, float now, float intro, bool introRunning)
        {
            tower.Root.transform.SetPositionAndRotation(BrickWallSeats.TowerPos(p.Seat, n), BrickWallLayout.FrameRotation(p.Seat, n));

            grades.Rewind(p.EntityId, p.Idx);
            if (p.EntityId == state.MyEntityId) RewindMyMiss();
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

            //  입장 낙하는 벽돌만 — 받침대는 처음부터 서 있다(시안).
            float sky = BrickWallIntro.DropOffset(p.Seat, intro);
            if (sky > 0f) tower.Airborne = true;
            else if (tower.Airborne)
            {
                tower.Airborne = false;
                if (introRunning) OnIntroLand(tower, p, now);
            }
            float drop = BrickWallLayout.DropOffset(now - tower.DropStart) + sky;
            var squash = BrickWallIntro.Squash(now - tower.SquashStart);
            for (int i = 0; i < tower.Slots.Count; i++)
            {
                var slot = tower.Slots[i];
                slot.Root.transform.localPosition = new Vector3(0f, BrickWallLayout.BrickCenterY(i) + drop, 0f);
                slot.Root.transform.localRotation = Quaternion.identity;
                //  탑이 닿으면 위쪽 벽돌만 납작해진다 — 맨 아래(읽는 벽돌)는 그대로.
                slot.Root.transform.localScale = i == 0 ? Vector3.one : new Vector3(squash.x, squash.y, 1f);
                Apply(slot, p.Queue[p.Idx + i], i == 0);
            }
        }

        /// <summary>서버가 받지 않은 내 예측 틀림을 되돌린다. 남 선수는 서버 값만 그리므로 되감을 것이 없다.</summary>
        private void RewindMyMiss()
        {
            var server = state.Match.Get(state.MyEntityId);
            if (server == null) return;
            //  서버가 내 입력을 어디까지 봤나 — 예측 보정(BrickPrediction.Reconcile)과 같은 기준.
            long seen = server.InputTick >= 0 ? server.InputTick : state.ServerTick;
            grades.RewindMiss(state.MyEntityId, seen, server.StunUntilTick);
        }

        private void OnSwing(Tower tower, BrickPlayer p, int n, BrickSwingTracker.Swing swing, float now)
        {
            bool mine = p.EntityId == state.MyEntityId;
            var towerPos = tower.Root.transform.position;
            var frame = tower.Root.transform.rotation;
            var at = towerPos + frame * BrickWallHammerPose.HitPoint(swing.Dir);
            int grade = grades.OnSwing(p.EntityId, swing.Ok, swing.Broke, swing.BrokenJunk, swing.CellLayout, swing.CellIdx, p.LastTick, p.StunUntilTick, state.OpenTick);
            var e = new BrickWallFxEvent
            {
                EntityId = p.EntityId, Mine = mine, Dir = swing.Dir, Position = at, Junk = swing.BrokenJunk,
                Grade = grade, Zap = grades.ZapOf(p.EntityId), Combo = p.Streak, Ink = TriGrabPalette.Ink(swing.BrokenInk),
            };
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
                fx.Break(towerPos, frame, swing.Dir, swing.BrokenJunk, TriGrabPalette.Ink(swing.BrokenInk), mine, BrickWallHitGrade.BreakStrength(grade));
                fx.Grade(towerPos, frame, swing.Dir, BrickWallHammerPose.DefaultBody, grade, mine);
                if (!swing.BrokenJunk && p.Streak >= BrickWallAlive.EmberCombo) fx.Ember(towerPos, frame, swing.Dir, p.Streak >= BrickWallAlive.EmberPurpleCombo, mine);
                Emit(e, BrickWallFxKind.Break);
                if (mine && !swing.BrokenJunk)
                {
                    MyPop(HitWords[NoiseIndex(HitWords.Length)], HitWordColor, popSide, now);
                    GradePop(grade, popSide, now);
                }
                for (int k = 1; k < swing.Broken; k++) BreakMore(tower, p, swing, k, e, mine, k < BreakFxMax);
            }
            else if (swing.BrokenJunk)
            {
                fx.Crack(towerPos, frame, swing.Dir, mine);
                Emit(e, BrickWallFxKind.Crack);
                if (mine) MyPop("쩍!", CrackWordColor, popSide, now);
            }
        }

        /// <summary>
        /// 스냅 하나에 실려 온 둘째 깨짐부터(남 선수). 벽돌마다 깨짐 연출·판정을 내고, 판정은 반응 시간을 모르니 좋음 이하.
        /// 벽돌은 큐에서 순서대로 읽는다(없으면 첫 벽돌 것). 망치는 한 번만 휘두른다(HammerView).
        /// </summary>
        //  한 스냅에 깨짐이 이만큼 넘게 실려 와도(멈췄다 돌아온 폰 등) 연출·사건은 이만큼만 낸다. 판정 기록·벽돌 치우기는 전부 센다.
        public const int BreakFxMax = 3;

        private void BreakMore(Tower tower, BrickPlayer p, BrickSwingTracker.Swing swing, int k, BrickWallFxEvent e, bool mine, bool withFx)
        {
            int idx = swing.CellIdx + k;
            var cell = idx >= 0 && idx < p.Queue.Count ? p.Queue[idx] : null;
            bool junk = cell?.Junk ?? swing.BrokenJunk;
            int ink = cell?.Ink ?? swing.BrokenInk;
            int layout = cell?.Layout ?? swing.CellLayout;
            int grade = grades.OnSwing(p.EntityId, true, true, junk, layout, idx, p.LastTick, p.StunUntilTick, state.OpenTick, BrickWallHitGrade.Good);
            var towerPos = tower.Root.transform.position;
            var frame = tower.Root.transform.rotation;
            if (tower.Slots.Count > 0)
            {
                Release(tower.Slots[0]);
                tower.Slots.RemoveAt(0);
            }
            if (!withFx) return;
            fx.Break(towerPos, frame, swing.Dir, junk, TriGrabPalette.Ink(ink), mine, BrickWallHitGrade.BreakStrength(grade));
            fx.Grade(towerPos, frame, swing.Dir, BrickWallHammerPose.DefaultBody, grade, mine);
            e.Junk = junk;
            e.Grade = grade;
            e.Zap = grades.ZapOf(p.EntityId);
            e.Ink = TriGrabPalette.Ink(ink);
            Emit(e, BrickWallFxKind.Break);
        }

        private void OnIntroLand(Tower tower, BrickPlayer p, float now)
        {
            bool mine = p.EntityId == state.MyEntityId;
            var t = tower.Root.transform;
            tower.SquashStart = now;
            fx.TowerLand(t.position, t.rotation, mine);
            Emit(new BrickWallFxEvent { EntityId = p.EntityId, Mine = mine, Dir = -1, Position = t.position + Vector3.up * BrickWallLayout.PedestalH }, BrickWallFxKind.TowerLand);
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

        /// <summary>내 판정 글자: 소리 글자 바로 아래, 망치가 친 쪽(시안 gradePop — 0.55초, 번개는 더 크게·더 기울게).</summary>
        private void GradePop(int grade, int side, float now)
        {
            if (grade <= BrickWallHitGrade.None) return;
            var cam = Camera;
            if (cam == null || state.Me == null || state.Match == null) return;
            var face = cam.WorldToViewportPoint(BrickWallLayout.BottomBrickFront(state.Me.Seat, state.Match.Players.Count));
            if (face.z <= 0f) return;
            bool bolt = grade == BrickWallHitGrade.Bolt;
            pops.Show(BrickWallHitGrade.Text(grade), BrickWallHitGrade.TextColor(grade), BrickWallHitGrade.TextCenter(face, side), face.z,
                BrickWallHitGrade.FontProto(grade) * BrickWallPopLayout.ProtoToPanel, side * (bolt ? 0.08f : 0.04f), now,
                duration: BrickWallHitGrade.TextSeconds, rise: (bolt ? 12f : 8f) * BrickWallPopLayout.ProtoToPanel, bolt: bolt);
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
            slot.Body = BrickWallLook.MeshObject("Body", slot.Root.transform, BrickWallModels.Brick(slotsMade++), BrickWallModels.Prop, Vector3.zero, Quaternion.identity, Vector3.one).GetComponent<Renderer>();
            BrickWallLook.ShadowsOn(slot.Body.gameObject, true, true);
            slot.Quad = BrickWallLook.MeshObject("Front", slot.Root.transform, plateMesh, cratePlateMat,
                new Vector3(0f, 0f, BrickWallLayout.FrontZ), Quaternion.identity, Vector3.one).GetComponent<Renderer>();
            return slot;
        }

        //  벽돌 메시는 서브메시(돌·어두운 돌)가 둘이라 칸마다 같은 재질을 채운다.
        private static Material[] BodyMaterials(Renderer body, Material m)
        {
            int n = Mathf.Max(1, body.GetComponent<MeshFilter>().sharedMesh.subMeshCount);
            var list = new Material[n];
            for (int i = 0; i < n; i++) list[i] = m;
            return list;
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
            slot.Body.sharedMaterials = BodyMaterials(slot.Body, c.Junk ? crateMat : BrickWallModels.Prop);
            //  돌 벽돌은 FBX의 남색 판이 그대로 보여야 하니 앞판 쿼드를 그리지 않는다. 상자만 판자·금 그림을 얹는다.
            slot.Quad.enabled = c.Junk;
            if (c.Junk) slot.Quad.sharedMaterial = c.Hp > 1 ? cratePlateMat : crackedPlateMat;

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
                         tintMat, crateMat, cratePlateMat, crackedPlateMat,
                         cratePlateTex, crackedPlateTex, plateMesh, ringMesh,
                     })
            {
                BrickWallLook.Kill(o);
            }
        }
    }
}
