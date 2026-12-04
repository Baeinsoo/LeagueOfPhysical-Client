using System;
using System.Collections.Generic;
using LOP.TriGrab.Brick;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 선수마다 받침대와 벽돌 탑(보이는 최대 5개)을 세운다. 맨 아래 벽돌만 앞면 글자, 위는 빈 벽돌, 방해 벽돌은 갈색 + 그림.
    /// 벽돌이 깨지면 맨 아래가 날아가며 조각이 튀고 탑이 한 칸 내려앉는다. 게임 규칙은 모르고 상태를 읽어 그리기만 한다.
    /// 내 탑은 내 예측(state.Me), 남의 탑은 서버 상태.
    /// </summary>
    public class BrickWallTowersView : IStartable, IDisposable
    {
        private const float FlyDelay = 0.08f, FlyLife = 1.1f, Gravity = 9f;
        private const int DebrisCount = 10;

        private static readonly Color PedestalColor = Hex("#3a3058");
        private static readonly Color SideColor = Hex("#2b2440");
        private static readonly Color EmptyFaceColor = Hex("#3d3359");
        private static readonly Color BottomBackground = Hex("#16121f");
        private static readonly Color BottomBorder = Hex("#c9b8ff");
        private static readonly Color JunkSide = Hex("#4a3620");
        private static readonly Color JunkBackground = Hex("#5b4326");
        private static readonly Color JunkBorder = Hex("#2b1f10");
        private static readonly Color JunkText = Hex("#ffd9a0");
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
        private Material pedestalMat, sideMat, faceMat, junkSideMat, junkFaceMat, debrisMat;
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
            pedestalMat = CardRushDraw.Opaque("BrickWall_Pedestal", PedestalColor);
            sideMat = CardRushDraw.Opaque("BrickWall_Side", SideColor);
            faceMat = CardRushDraw.Opaque("BrickWall_Face", EmptyFaceColor);
            junkSideMat = CardRushDraw.Opaque("BrickWall_JunkSide", JunkSide);
            junkFaceMat = CardRushDraw.Opaque("BrickWall_JunkFace", JunkBackground);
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
                UnityEngine.Object.Destroy(towers[id].Root);
                towers.Remove(id);
                tracker.Forget(id);
            }
        }

        private Tower BuildTower(BrickPlayer p)
        {
            var root = new GameObject("Tower_" + p.Seat);
            root.transform.SetParent(worldRoot.transform, false);
            CardRushDraw.Box("Pedestal", root.transform, new Vector3(0f, BrickWallLayout.PedestalH * 0.5f, 0f), BrickWallLayout.PedestalSize, pedestalMat);
            var pad = CardRushDraw.Primitive(PrimitiveType.Cylinder, "Pad", root.transform, pedestalMat);
            pad.transform.localPosition = new Vector3(0f, 0.02f, BrickWallSeats.BodyOffset);
            pad.transform.localScale = new Vector3(1.9f, 0.02f, 1.9f);
            CardRushDraw.Tint(pad.GetComponent<Renderer>(), block, TriGrabPalette.Seat(p.Seat) * 0.45f, 1f);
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
            slot.Body = CardRushDraw.Box("Body", slot.Root.transform, Vector3.zero,
                new Vector3(BrickWallLayout.BrickW, BrickWallLayout.BrickH, BrickWallLayout.BrickD), sideMat).GetComponent<Renderer>();
            slot.Quad = CardRushDraw.Box("Front", slot.Root.transform, new Vector3(0f, 0f, BrickWallLayout.BrickD * 0.5f + 0.002f),
                new Vector3(BrickWallLayout.BrickW - 0.08f, BrickWallLayout.BrickH - 0.08f, 0.01f), faceMat).GetComponent<Renderer>();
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
            if (c.Junk != slot.Junk || slot.Signature == int.MinValue)
            {
                slot.Body.sharedMaterial = c.Junk ? junkSideMat : sideMat;
                slot.Quad.sharedMaterial = c.Junk ? junkFaceMat : faceMat;
                slot.Junk = c.Junk;
            }
            slot.Ink = c.Ink;
            slot.Emoji = c.Emoji;
            if (sig == slot.Signature) return;
            slot.Signature = sig;

            if (!c.Junk && !bottom)
            {
                slot.Face?.Hide();
                return;
            }
            if (slot.Face == null)
            {
                slot.Face = BrickWallFace.Create("Face", slot.Root.transform);
                if (slot.Face == null) return;
                slot.Face.Transform.localPosition = new Vector3(0f, 0f, BrickWallLayout.BrickD * 0.5f + 0.006f);
                slot.Face.Transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }
            if (c.Junk)
            {
                slot.Face.Show(c.Hp > 1 ? "두 번!" : "한 번 더", JunkText, JunkBackground, JunkBorder, TriGrabCritters.LoadTexture(4 + c.Emoji), true);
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
            if (driver != null) UnityEngine.Object.Destroy(driver.gameObject);
            if (worldRoot != null) UnityEngine.Object.Destroy(worldRoot);
            foreach (var m in new[] { pedestalMat, sideMat, faceMat, junkSideMat, junkFaceMat, debrisMat })
            {
                if (m != null) UnityEngine.Object.Destroy(m);
            }
        }
    }
}
