using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;
using E = LOP.Elevator;

namespace LOP
{
    /// <summary>그림이 쓰는 시각 — 내 몸을 그리는 "한 틱 전" 소수 틱. <c>tickUpdater.tick</c>은 뷰에서 쓰지 않는다.</summary>
    public static class ElevatorRenderTick
    {
        public static double Local(GameFramework.Runner.IRunner runner)
        {
            var t = runner?.tickUpdater;
            if (t == null || t.interval <= 0d) return double.NaN;
            return (t.elapsedTime - t.interval) / t.interval;
        }
    }

    /// <summary>플레이 중엔 Destroy, 에디터 시험에선 DestroyImmediate.</summary>
    public static class ElevatorDestroy
    {
        public static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }
    }

    /// <summary>
    /// 복도·바닥·벽·두 엘리베이터 칸·문 짝·표시판. 코드로 짓는다(씬에 올린 것 없음). 서버가 판정하는 콜라이더와 같은 자리에 그린다.
    /// 문은 콜라이더가 닫히는 틱(닫힘 틱)에 완전히 닫히고 열리는 틱부터 10틱 동안 열린다 — 닫히는 그림이 콜라이더보다 늦는 일은 없다.
    /// </summary>
    public sealed class ElevatorHallView : ITickable, IDisposable
    {
        public const int DoorBlendTicks = 10;
        private const float DoorHeight = E.ElevatorArena.CarWallHeight;
        private const float SignScale = 0.9f;
        private static readonly Vector3 SignOffset = new Vector3(0f, 2.75f, E.ElevatorLayout.CarMaxZ - 0.4f);

        private static readonly Color GroundColor = new Color(0.11f, 0.12f, 0.15f);
        private static readonly Color HallFloorColor = new Color(0.81f, 0.83f, 0.85f);
        private static readonly Color GridColor = new Color(0.72f, 0.74f, 0.78f);
        private static readonly Color WallColor = new Color(0.40f, 0.42f, 0.48f);
        private static readonly Color CarWallColor = new Color(0.33f, 0.35f, 0.40f);
        private static readonly Color CarFloorOpen = new Color(0.60f, 0.64f, 0.71f);
        private static readonly Color CarFloorShut = new Color(0.17f, 0.18f, 0.23f);
        private static readonly Color DoorColor = new Color(0.42f, 0.46f, 0.52f);
        private static readonly Color RedColor = new Color(1f, 0.42f, 0.42f);

        private sealed class CarArt
        {
            public Renderer Floor;
            public readonly List<Renderer> Walls = new List<Renderer>();
            public Transform LeafA, LeafB;
            public ElevatorSignFace Sign;
            public float ShownOpen = -1f;
            public bool Tinted;
            public bool ShownRed;
            public bool ShownShut;
            public long KeyVersion = long.MinValue, KeyTicks = long.MinValue;
            public int KeyPhase = -1;
            public string Main, Sub;
            public ElevatorSignTone Tone;
        }

        private readonly GameFramework.Runner.IRunner runner;
        private readonly ElevatorClientState state;
        private readonly CarArt[] cars = { new CarArt(), new CarArt() };
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        private GameObject root;

        public ElevatorHallView(GameFramework.Runner.IRunner runner, ElevatorClientState state)
        {
            this.runner = runner;
            this.state = state;
        }

        public bool Built => root != null;

        /// <summary>
        /// 문이 얼마나 열려 보이나(0 닫힘 ~ 1 활짝). 열리는 틱부터 <see cref="DoorBlendTicks"/>틱 동안 열리고,
        /// 닫히는 틱(<see cref="E.ElevatorConfig.OpenTicks"/>) 전 같은 길이 동안 닫혀 닫히는 틱에 완전히 닫힌다.
        /// </summary>
        public static float DoorOpenness(int car, double renderTick, long startTick)
        {
            if (startTick < 0 || renderTick < startTick || renderTick >= startTick + E.ElevatorConfig.MatchTicks) return 0f;
            double t = renderTick - startTick - E.ElevatorCycle.OffsetTicks(car);
            if (t < 0d) return 0f;
            double p = t % E.ElevatorConfig.CycleTicks;
            if (p >= E.ElevatorConfig.OpenTicks) return 0f;
            if (p < DoorBlendTicks) return (float)(p / DoorBlendTicks);
            if (p > E.ElevatorConfig.OpenTicks - DoorBlendTicks) return (float)((E.ElevatorConfig.OpenTicks - p) / DoorBlendTicks);
            return 1f;
        }

        public void Tick()
        {
            if (root == null) Build();
            double render = ElevatorRenderTick.Local(runner);
            if (double.IsNaN(render)) return;

            var s = state.State;
            long start = s.Phase == E.ElevatorPhase.Waiting ? -1 : s.StartTick;
            long tick = (long)Math.Floor(render);
            for (int i = 0; i < cars.Length; i++) Update(i, cars[i], s, render, tick, start);
        }

        private void Update(int index, CarArt art, E.ElevatorMatchState s, double render, long tick, long start)
        {
            float open = DoorOpenness(index, render, start);
            if (!Mathf.Approximately(open, art.ShownOpen))
            {
                art.ShownOpen = open;
                PlaceLeaves(index, art, open);
            }

            var phase = start < 0 ? E.ElevatorCarPhase.Closed : E.ElevatorCycle.PhaseAt(index, tick, start);
            long toClose = start < 0 ? -1 : E.ElevatorCycle.TicksToClose(index, tick, start);
            var car = s.Cars[index];

            // 글은 입력이 바뀔 때만 다시 만든다(프레임마다 문자열을 새로 만들지 않는다).
            if (art.KeyVersion != s.Version || art.KeyTicks != toClose || art.KeyPhase != (int)phase)
            {
                art.KeyVersion = s.Version;
                art.KeyTicks = toClose;
                art.KeyPhase = (int)phase;
                var (text, tone) = ElevatorSignText.For(car, s.Capacity, phase, toClose);
                art.Main = text;
                art.Tone = tone;
                art.Sub = phase == E.ElevatorCarPhase.Open && toClose >= 0 ? ElevatorSignText.DoorCountdown(toClose) : null;
            }

            bool red = art.Tone == ElevatorSignTone.Over;
            bool shut = phase != E.ElevatorCarPhase.Open;
            if (red != art.ShownRed || shut != art.ShownShut || !art.Tinted)
            {
                art.ShownRed = red;
                art.ShownShut = shut;
                art.Tinted = true;
                CardRushDraw.Tint(art.Floor, block, shut ? CarFloorShut : CarFloorOpen, 1f);
                foreach (var w in art.Walls) CardRushDraw.Tint(w, block, red ? RedColor : CarWallColor, 1f);
            }

            var rect = E.ElevatorLayout.Car(index);
            var at = new Vector3(rect.CenterX, 0f, 0f) + SignOffset;
            art.Sign?.ShowSign(at, ElevatorCameraFit.View, SignScale, art.Main, art.Tone, art.Sub, red);
        }

        private void PlaceLeaves(int index, CarArt art, float open)
        {
            var r = E.ElevatorLayout.Car(index);
            float inner = r.MinX + E.ElevatorLayout.Jamb, outer = r.MaxX - E.ElevatorLayout.Jamb;
            float half = (outer - inner) * 0.5f;
            float w = half * (1f - open);
            bool on = w > 0.02f;
            // 짝은 문틀 쪽으로 줄어들며 열린다.
            SetLeaf(art.LeafA, on, inner + w * 0.5f, w);
            SetLeaf(art.LeafB, on, outer - w * 0.5f, w);
        }

        private static void SetLeaf(Transform leaf, bool on, float x, float width)
        {
            if (leaf == null) return;
            if (leaf.gameObject.activeSelf != on) leaf.gameObject.SetActive(on);
            if (!on) return;
            var p = leaf.localPosition;
            leaf.localPosition = new Vector3(x, p.y, p.z);
            var sc = leaf.localScale;
            leaf.localScale = new Vector3(width, sc.y, sc.z);
        }

        private Material Mat(string name, Color color)
        {
            var m = CardRushDraw.Opaque(name, color);
            owned.Add(m);
            return m;
        }

        private GameObject Slab(string name, Material m, float minX, float maxX, float minZ, float maxZ, float minY, float maxY)
            => CardRushDraw.Box(name, root.transform,
                new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, (minZ + maxZ) * 0.5f),
                new Vector3(maxX - minX, maxY - minY, maxZ - minZ), m);

        private void Build()
        {
            root = new GameObject("ElevatorHall");
            var ground = Mat("Elevator_Ground", GroundColor);
            var floor = Mat("Elevator_HallFloor", HallFloorColor);
            var grid = Mat("Elevator_Grid", GridColor);
            var wall = Mat("Elevator_Wall", WallColor);
            var carWall = Mat("Elevator_CarWall", CarWallColor);
            var carFloor = Mat("Elevator_CarFloor", CarFloorOpen);
            var door = Mat("Elevator_Door", DoorColor);

            const float t = E.ElevatorArena.WallThickness;
            float x0 = E.ElevatorLayout.HallMinX, x1 = E.ElevatorLayout.HallMaxX;
            float z0 = E.ElevatorLayout.HallMinZ, z1 = E.ElevatorLayout.WallMinZ, z2 = E.ElevatorLayout.WallMaxZ;
            float wh = E.ElevatorArena.WallHeight, ch = E.ElevatorArena.CarWallHeight;

            Slab("Ground", ground, -30f, 30f, -20f, 22f, -0.3f, -0.1f);
            Slab("HallFloor", floor, x0, x1, z0, z1, -0.1f, 0f);
            for (float x = x0 + 2f; x < x1; x += 2f) Slab("Grid", grid, x - 0.015f, x + 0.015f, z0, z1, 0f, 0.008f);

            // 앞(남쪽) 벽은 낮게 — 높으면 앞줄 출발 자리의 몸이 가려진다.
            Slab("WallSouth", wall, x0 - t, x1 + t, z0 - t, z0, 0f, 0.4f);
            Slab("WallWest", wall, x0 - t, x0, z0, z1, 0f, wh);
            Slab("WallEast", wall, x1, x1 + t, z0, z1, 0f, wh);

            var c0 = E.ElevatorLayout.Car(0);
            var c1 = E.ElevatorLayout.Car(1);
            float j = E.ElevatorLayout.Jamb;
            Slab("WallTopLeft", wall, x0 - t, c0.MinX + j, z1, z2, 0f, wh);
            Slab("WallTopMid", wall, c0.MaxX - j, c1.MinX + j, z1, z2, 0f, wh);
            Slab("WallTopRight", wall, c1.MaxX - j, x1 + t, z1, z2, 0f, wh);

            for (int i = 0; i < cars.Length; i++)
            {
                var art = cars[i];
                var r = E.ElevatorLayout.Car(i);
                float zb = E.ElevatorLayout.CarMaxZ;
                art.Floor = Slab("CarFloor" + i, carFloor, r.MinX, r.MaxX, E.ElevatorLayout.CarMinZ, zb, -0.1f, 0f).GetComponent<Renderer>();
                art.Walls.Add(Slab("CarSideA" + i, carWall, r.MinX - t, r.MinX, E.ElevatorLayout.CarMinZ, zb + t, 0f, ch).GetComponent<Renderer>());
                art.Walls.Add(Slab("CarSideB" + i, carWall, r.MaxX, r.MaxX + t, E.ElevatorLayout.CarMinZ, zb + t, 0f, ch).GetComponent<Renderer>());
                art.Walls.Add(Slab("CarBack" + i, carWall, r.MinX, r.MaxX, zb, zb + t, 0f, ch).GetComponent<Renderer>());
                art.Walls.Add(Slab("JambA" + i, carWall, r.MinX, r.MinX + j, z1, z2, 0f, ch).GetComponent<Renderer>());
                art.Walls.Add(Slab("JambB" + i, carWall, r.MaxX - j, r.MaxX, z1, z2, 0f, ch).GetComponent<Renderer>());

                // 문 짝은 문틀 안쪽 면보다 얇게 — 열려 줄어들 때 문틀과 겹쳐 깜빡이지 않는다.
                float zl0 = z1 + 0.08f, zl1 = z2 - 0.08f;
                art.LeafA = Slab("DoorA" + i, door, r.MinX + j, r.CenterX, zl0, zl1, 0f, DoorHeight).transform;
                art.LeafB = Slab("DoorB" + i, door, r.CenterX, r.MaxX - j, zl0, zl1, 0f, DoorHeight).transform;
                art.Sign = ElevatorSignFace.Create("Sign" + i, root.transform);
            }
            // 처음엔 문이 닫힌 그림.
            for (int i = 0; i < cars.Length; i++) PlaceLeaves(i, cars[i], 0f);
        }

        public void Dispose()
        {
            if (root != null) ElevatorDestroy.Kill(root);
            foreach (var m in owned) if (m != null) ElevatorDestroy.Kill(m);
            owned.Clear();
        }
    }
}
