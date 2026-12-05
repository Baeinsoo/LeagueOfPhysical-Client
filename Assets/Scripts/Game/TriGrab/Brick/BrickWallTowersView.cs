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
    /// 벽돌이 깨지면 맨 아래가 날아가며 조각이 튀고 탑이 한 칸 내려앉는다. 게임 규칙은 모르고 상태를 읽어 그리기만 한다.
    /// 내 탑은 내 예측(state.Me), 남의 탑은 서버 상태.
    /// </summary>
    public class BrickWallTowersView : IStartable, IDisposable
    {
        private const float FlyDelay = 0.08f, FlyLife = 1.1f, Gravity = 9f;
        private const int DebrisCount = 10;

        private static readonly Color BottomBackground = Hex("#16121f");
        private static readonly Color BottomBorder = Hex("#c9b8ff");
        private static readonly Color JunkText = Hex("#ffe2b0");
        private static readonly Color JunkDebris = Hex("#b08a52");

        private sealed class Slot
        {
            public GameObject Root;
            public Renderer Body, Quad;
            public BrickWallFace Face;
            public int Signature = int.MinValue;
            public bool Junk;
            public int Ink, Emoji;
            public float Delay, Age;
            public Vector3 Velocity, Spin;
        }

        private sealed class Tower
        {
            public GameObject Root;
            public readonly List<Slot> Slots = new List<Slot>();
            public int LastIdx = -1;
            public float DropStart = -100f;
        }

        private sealed class Piece
        {
            public Transform T;
            public Vector3 Velocity;
            public float Delay, Age, Life;
        }

        private readonly BrickWallClientState state;
        private readonly BrickSwingTracker tracker = new BrickSwingTracker();
        private readonly Dictionary<string, Tower> towers = new Dictionary<string, Tower>();
        private readonly List<Slot> flyers = new List<Slot>();
        private readonly List<Slot> free = new List<Slot>();
        private readonly List<Piece> pieces = new List<Piece>();
        private readonly List<BrickPlayer> players = new List<BrickPlayer>();
        private readonly HashSet<string> alive = new HashSet<string>();
        private readonly List<string> gone = new List<string>();
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private Material baseMat, columnMat, topMat, tintMat, stoneMat, crateMat, stonePlateMat, cratePlateMat, crackedPlateMat, debrisMat;
        private Texture2D stoneTex, crateTex, stonePlateTex, cratePlateTex, crackedPlateTex;
        private Mesh brickMesh, plateMesh, ringMesh;
        private GameObject worldRoot;
        private BrickWallShardPool shards;
        private KnockbackLateUpdateDriver driver;
        private uint noise = 1234567u;

        public BrickWallTowersView(BrickWallClientState state)
        {
            this.state = state;
        }

        /// <summary>선수 탑 꼭대기 위 월드 자리(이름표용). 아직 상태를 못 받았으면 false.</summary>
        /// <summary>만들어 둔 조각 상자 수(시험용).</summary>
        public int ShardsMade => shards?.Made ?? 0;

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
            debrisMat = CardRushDraw.Opaque("BrickWall_Debris", Color.white);
            worldRoot = new GameObject("BrickWallTowers");
            shards = new BrickWallShardPool(worldRoot.transform, debrisMat);
            driver = KnockbackLateUpdateDriver.Create("BrickWallTowersDriver", Refresh);
        }

        /// <summary>한 프레임 그리기(LateUpdate가 부른다 — 시험에서도 직접 부른다).</summary>
        public void Refresh()
        {
            float now = Time.time, dt = Time.deltaTime;
            StepFlyers(dt);
            StepPieces(dt);
            if (state.Match == null) return;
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
            return new Tower { Root = root };
        }

        private void PlaceTower(Tower tower, BrickPlayer p, int n, float now)
        {
            tower.Root.transform.SetPositionAndRotation(BrickWallSeats.TowerPos(p.Seat, n), BrickWallLayout.FrameRotation(p.Seat, n));

            if (tracker.Detect(p, out var swing)) OnSwing(tower, p, swing);
            if (tower.LastIdx >= 0 && p.Idx > tower.LastIdx) tower.DropStart = now;
            tower.LastIdx = p.Idx;

            int want = BrickWallLayout.VisibleCount(p.Remaining);
            while (tower.Slots.Count < want) tower.Slots.Add(Take(tower.Root.transform));
            while (tower.Slots.Count > want)
            {
                Release(tower.Slots[tower.Slots.Count - 1]);
                tower.Slots.RemoveAt(tower.Slots.Count - 1);
            }

            float drop = BrickWallLayout.DropOffset(now - tower.DropStart);
            for (int i = 0; i < tower.Slots.Count; i++)
            {
                var slot = tower.Slots[i];
                slot.Root.transform.localPosition = new Vector3(0f, BrickWallLayout.BrickCenterY(i) + drop, 0f);
                slot.Root.transform.localRotation = Quaternion.identity;
                Apply(slot, p.Queue[p.Idx + i], i == 0);
            }
        }

        private void OnSwing(Tower tower, BrickPlayer p, BrickSwingTracker.Swing swing)
        {
            if (!swing.Broke || tower.Slots.Count == 0) return;
            var slot = tower.Slots[0];
            tower.Slots.RemoveAt(0);

            int side = BrickWallHammerPose.Side(swing.Dir);
            bool up = BrickWallHammerPose.IsUp(swing.Dir);
            var frame = tower.Root.transform;
            slot.Root.transform.SetParent(worldRoot.transform, true);
            slot.Delay = FlyDelay;
            slot.Age = 0f;
            slot.Velocity = frame.TransformDirection(new Vector3(BrickWallLayout.LateralX(side * 4.5f), up ? 3.2f : 0.7f, 0.6f));
            slot.Spin = new Vector3(Noise() * 200f, Noise() * 160f, -side * 400f);
            flyers.Add(slot);

            var hit = frame.TransformPoint(BrickWallHammerPose.HitPoint(swing.Dir) + new Vector3(0f, 0f, 0.25f));
            var color = swing.BrokenJunk ? JunkDebris : TriGrabPalette.Ink(swing.BrokenInk);
            for (int i = 0; i < DebrisCount; i++)
            {
                var cube = shards.Take(hit, color);
                float r = (Noise() + 1f) * 0.5f;
                pieces.Add(new Piece
                {
                    T = cube,
                    Velocity = frame.TransformDirection(new Vector3(BrickWallLayout.LateralX(side * (0.5f + r * 2f)), (up ? 1f : -0.25f) + (Noise() + 1f) * 0.75f, (Noise() + 0.2f) * 0.75f)),
                    Delay = FlyDelay, Life = 0.25f + (Noise() + 1f) * 0.2f,
                });
            }
        }

        private void StepFlyers(float dt)
        {
            for (int i = flyers.Count - 1; i >= 0; i--)
            {
                var f = flyers[i];
                if (f.Delay > 0f) { f.Delay -= dt; continue; }
                f.Age += dt;
                f.Velocity.y -= Gravity * dt;
                var t = f.Root.transform;
                t.position += f.Velocity * dt;
                t.Rotate(f.Spin * dt, Space.World);
                if (f.Age > FlyLife)
                {
                    flyers.RemoveAt(i);
                    Release(f);
                }
            }
        }

        private void StepPieces(float dt)
        {
            for (int i = pieces.Count - 1; i >= 0; i--)
            {
                var q = pieces[i];
                if (q.Delay > 0f) { q.Delay -= dt; continue; }
                q.Age += dt;
                q.Velocity.y -= Gravity * 0.67f * dt;
                q.T.position += q.Velocity * dt;
                if (q.Age > q.Life)
                {
                    shards.Release(q.T);
                    pieces.RemoveAt(i);
                }
            }
        }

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
            if (worldRoot != null) BrickWallLook.Kill(worldRoot);
            foreach (UnityEngine.Object o in new UnityEngine.Object[]
                     {
                         baseMat, columnMat, topMat, tintMat, stoneMat, crateMat, stonePlateMat, cratePlateMat, crackedPlateMat, debrisMat,
                         stoneTex, crateTex, stonePlateTex, cratePlateTex, crackedPlateTex, brickMesh, plateMesh, ringMesh,
                     })
            {
                BrickWallLook.Kill(o);
            }
        }
    }
}
