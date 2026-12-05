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

    /// <summary>한 칸의 이번 프레임 모습 — 상태와 틱만으로 정해지는 순수 결과.</summary>
    public readonly struct ElevatorCarLook
    {
        public readonly bool ShowSign;
        public readonly string Main;
        public readonly ElevatorSignTone Tone;
        /// <summary>칸 벽을 빨갛게 — 정원 초과 결과로 닫혀 운행하는 동안만.</summary>
        public readonly bool RedWall;
        public readonly bool Shut;
        public readonly float Open;
        /// <summary>문 앞 "문 닫힘 s.s" 글. 열려 있을 때만(아니면 null).</summary>
        public readonly string Countdown;
        public readonly bool CountdownRed;

        public ElevatorCarLook(bool showSign, string main, ElevatorSignTone tone, bool redWall, bool shut, float open, string countdown, bool countdownRed)
        {
            ShowSign = showSign; Main = main; Tone = tone; RedWall = redWall; Shut = shut; Open = open; Countdown = countdown; CountdownRed = countdownRed;
        }
    }

    /// <summary>
    /// 복도·바닥·벽·두 엘리베이터 칸·문 짝·표시판. 코드로 짓는다(씬에 올린 것 없음). 서버가 판정하는 콜라이더와 같은 자리에 그린다.
    /// 문 그림: 열리는 틱부터 10틱에 걸쳐 열린다(그동안 콜라이더는 이미 열려 있어 막 열린 문을 몸이 지날 수 있다).
    /// 닫을 때는 닫히는 틱 10틱 전부터 닫히기 시작해 닫히는 틱(콜라이더가 막는 틱)에 완전히 닫힌다.
    /// </summary>
    public sealed class ElevatorHallView : ITickable, IDisposable
    {
        public const int DoorBlendTicks = 10;
        /// <summary>문 닫힘 글이 빨개지는 남은 틱(2초).</summary>
        public const long CountdownRedTicks = 100;
        public const float ShakeSeconds = 0.4f;
        private const float ShakeAmplitude = 0.08f;
        private const float DoorHeight = E.ElevatorArena.CarWallHeight;
        private const float SignScale = 0.8f;
        private static readonly Vector3 SignOffset = new Vector3(0f, 2.75f, E.ElevatorLayout.CarMaxZ - 0.4f);
        private static readonly Vector3 CountdownOffset = new Vector3(0f, 1.1f, E.ElevatorLayout.DoorLineZ - 0.8f);

        private static readonly Color GroundColor = new Color(0.11f, 0.12f, 0.15f);
        private static readonly Color HallFloorColor = new Color(0.81f, 0.83f, 0.85f);
        private static readonly Color GridColor = new Color(0.72f, 0.74f, 0.78f);
        private static readonly Color WallColor = new Color(0.40f, 0.42f, 0.48f);
        private static readonly Color CarWallColor = new Color(0.33f, 0.35f, 0.40f);
        private static readonly Color CarFloorOpen = new Color(0.60f, 0.64f, 0.71f);
        private static readonly Color CarFloorShut = new Color(0.17f, 0.18f, 0.23f);
        private static readonly Color DoorColor = new Color(0.42f, 0.46f, 0.52f);
        private static readonly Color RedColor = new Color(1f, 0.42f, 0.42f);
        private static readonly Color CountdownNormal = new Color(1f, 1f, 1f);

        private sealed class CarArt
        {
            public Transform Group;
            public Renderer Floor;
            public readonly List<Renderer> Walls = new List<Renderer>();
            public Transform LeafA, LeafB;
            public ElevatorSignFace Sign, Countdown;
            public float ShownOpen = -1f;
            public bool Tinted, ShownRed, ShownShut;
            public long Key = long.MinValue;
            public ElevatorCarLook Look;
            public float ShakeStart = -10f;
            public float ShownShake = float.NaN;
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

        /// <summary>그 칸 주변을 잠깐 흔든다(정원 초과 연출). 판정 콜라이더는 그대로고 그림만 흔들린다.</summary>
        public void ShakeCar(int index, float startTime) => cars[index].ShakeStart = startTime;

        public float CarShakeStart(int index) => cars[index].ShakeStart;

        /// <summary>
        /// 문이 얼마나 열려 보이나(0 닫힘 ~ 1 활짝). <see cref="DoorBlendTicks"/>틱 동안 열리고 닫히는 틱에 맞춰 닫힌다.
        /// </summary>
        public static float DoorOpenness(int car, double renderTick, long startTick)
        {
            if (startTick < 0 || renderTick < startTick || renderTick >= startTick + E.ElevatorConfig.MatchTicks) return 0f;
            double t = renderTick - startTick - E.ElevatorCycle.OffsetTicks(car);
            if (t < 0d) return 0f;
            if (!E.ElevatorCycle.Opens(car, (int)(t / E.ElevatorConfig.CycleTicks), startTick)) return 0f;
            double p = t % E.ElevatorConfig.CycleTicks;
            if (p >= E.ElevatorConfig.OpenTicks) return 0f;
            if (p < DoorBlendTicks) return (float)(p / DoorBlendTicks);
            if (p > E.ElevatorConfig.OpenTicks - DoorBlendTicks) return (float)((E.ElevatorConfig.OpenTicks - p) / DoorBlendTicks);
            return 1f;
        }

        /// <summary>글이 바뀔 수 있는 순간을 가르는 값 — 판본, 라이브 여부, 칸 단계, 화면에 보이는 0.1초 값.</summary>
        public static long LookKey(int index, int version, bool live, long startTick, double renderTick)
        {
            long tick = (long)Math.Floor(renderTick);
            var phase = !live || startTick < 0 ? E.ElevatorCarPhase.Closed : E.ElevatorCycle.PhaseAt(index, tick, startTick);
            long toClose = phase == E.ElevatorCarPhase.Open ? E.ElevatorCycle.TicksToClose(index, tick, startTick) : -1;
            long tenths = toClose < 0 ? 0 : (toClose * 2 + 5) / 10 + 1;
            return ((long)version << 10) | (live ? 1L << 9 : 0L) | ((long)phase << 7) | tenths;
        }

        /// <summary>이번 프레임 칸의 모습. 문 열림은 프레임마다 달라 <see cref="DoorOpenness"/>로 따로 구하고 여기엔 같이 담아 준다.</summary>
        public static ElevatorCarLook Decide(int index, E.ElevatorCar car, int capacity, bool live, long startTick, double renderTick)
        {
            long tick = (long)Math.Floor(renderTick);
            bool started = live && startTick >= 0;
            var phase = started ? E.ElevatorCycle.PhaseAt(index, tick, startTick) : E.ElevatorCarPhase.Closed;
            long toClose = started ? E.ElevatorCycle.TicksToClose(index, tick, startTick) : -1;
            float open = started ? DoorOpenness(index, renderTick, startTick) : 0f;
            if (!live) return new ElevatorCarLook(false, "", ElevatorSignTone.Normal, false, true, open, null, false);

            var (text, tone) = ElevatorSignText.For(car, capacity, phase, toClose);
            bool red = phase == E.ElevatorCarPhase.Closed && car.LastResult == E.ElevatorCloseResult.Overload;
            string countdown = phase == E.ElevatorCarPhase.Open && toClose >= 0 ? ElevatorSignText.DoorCountdown(toClose) : null;
            return new ElevatorCarLook(true, text, tone, red, phase != E.ElevatorCarPhase.Open, open, countdown, toClose >= 0 && toClose < CountdownRedTicks);
        }

        public void Tick()
        {
            if (root == null) Build();
            double render = ElevatorRenderTick.Local(runner);
            if (double.IsNaN(render)) return;

            var s = state.State;
            // 첫 소식 전(판본 -1)이나 대기 중에는 판 시작 틱이 없다 — 표시판을 비운다.
            bool live = s.Version >= 0 && s.Phase != E.ElevatorPhase.Waiting;
            for (int i = 0; i < cars.Length; i++) Update(i, cars[i], s, render, live);
        }

        private void Update(int index, CarArt art, E.ElevatorMatchState s, double render, bool live)
        {
            long start = live ? s.StartTick : -1;
            float open = DoorOpenness(index, render, start);
            if (!Mathf.Approximately(open, art.ShownOpen))
            {
                art.ShownOpen = open;
                PlaceLeaves(index, art, open);
            }

            // 글은 화면에 보이는 값이 바뀔 때만 다시 만든다(틱마다 문자열을 새로 만들지 않는다).
            long key = LookKey(index, s.Version, live, start, render);
            if (key != art.Key)
            {
                art.Key = key;
                art.Look = Decide(index, s.Cars[index], s.Capacity, live, start, render);
            }
            var look = art.Look;

            if (look.RedWall != art.ShownRed || look.Shut != art.ShownShut || !art.Tinted)
            {
                art.ShownRed = look.RedWall;
                art.ShownShut = look.Shut;
                art.Tinted = true;
                CardRushDraw.Tint(art.Floor, block, look.Shut ? CarFloorShut : CarFloorOpen, 1f);
                foreach (var w in art.Walls) CardRushDraw.Tint(w, block, look.RedWall ? RedColor : CarWallColor, 1f);
            }

            float age = Time.unscaledTime - art.ShakeStart;
            float shake = age >= 0f && age < ShakeSeconds ? Mathf.Sin(age * 90f) * ShakeAmplitude * (1f - age / ShakeSeconds) : 0f;
            if (shake != art.ShownShake)
            {
                art.ShownShake = shake;
                art.Group.localPosition = new Vector3(shake, 0f, 0f);
            }

            var rect = E.ElevatorLayout.Car(index);
            if (art.Sign != null)
            {
                if (look.ShowSign)
                    art.Sign.ShowSign(new Vector3(rect.CenterX + shake, 0f, 0f) + SignOffset, ElevatorCameraFit.View, SignScale,
                                      look.Main, look.Tone, null, look.RedWall);
                else art.Sign.Hide();
            }
            if (art.Countdown != null)
            {
                if (look.Countdown != null)
                    art.Countdown.ShowPop(new Vector3(rect.CenterX, 0f, 0f) + CountdownOffset, ElevatorCameraFit.View, 0.6f,
                                          look.Countdown, look.CountdownRed ? ElevatorSignFace.OverColor : CountdownNormal, 1f);
                else art.Countdown.Hide();
            }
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

        private static GameObject Slab(Transform parent, string name, Material m, float minX, float maxX, float minZ, float maxZ, float minY, float maxY)
            => CardRushDraw.Box(name, parent,
                new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, (minZ + maxZ) * 0.5f),
                new Vector3(maxX - minX, maxY - minY, maxZ - minZ), m);

        // 면이 같은 평면에서 겹치면 깜빡인다 — 벽 조각은 서로·문틀·칸 옆벽과 부피가 겹치지 않게 맞닿기만 하게 자른다.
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
            var rt = root.transform;

            Slab(rt, "Ground", ground, -30f, 30f, -20f, 22f, -0.3f, -0.1f);
            Slab(rt, "HallFloor", floor, x0, x1, z0, z1, -0.1f, 0f);
            // 격자선은 바닥 윗면(0)보다 살짝 띄운다.
            for (float x = x0 + 2f; x < x1; x += 2f) Slab(rt, "Grid", grid, x - 0.015f, x + 0.015f, z0, z1, 0.002f, 0.008f);

            // 앞(남쪽) 벽은 낮게 — 높으면 앞줄 출발 자리의 몸이 가려진다.
            Slab(rt, "WallSouth", wall, x0 - t, x1 + t, z0 - t, z0, 0f, 0.4f);
            Slab(rt, "WallWest", wall, x0 - t, x0, z0, z1, 0f, wh);
            Slab(rt, "WallEast", wall, x1, x1 + t, z0, z1, 0f, wh);

            var c0 = E.ElevatorLayout.Car(0);
            var c1 = E.ElevatorLayout.Car(1);
            float j = E.ElevatorLayout.Jamb;
            // 위 벽은 칸 옆벽(바깥 두께 t)과 문틀 바깥에서 끊는다.
            Slab(rt, "WallTopLeft", wall, x0 - t, c0.MinX - t, z1, z2, 0f, wh);
            Slab(rt, "WallTopMid", wall, c0.MaxX + t, c1.MinX - t, z1, z2, 0f, wh);
            Slab(rt, "WallTopRight", wall, c1.MaxX + t, x1 + t, z1, z2, 0f, wh);

            for (int i = 0; i < cars.Length; i++)
            {
                var art = cars[i];
                var r = E.ElevatorLayout.Car(i);
                float zb = E.ElevatorLayout.CarMaxZ;
                art.Group = new GameObject("Car" + i).transform;
                art.Group.SetParent(rt, false);
                var g = art.Group;
                art.Floor = Slab(g, "CarFloor" + i, carFloor, r.MinX, r.MaxX, E.ElevatorLayout.CarMinZ, zb, -0.1f, 0f).GetComponent<Renderer>();
                art.Walls.Add(Slab(g, "CarSideA" + i, carWall, r.MinX - t, r.MinX, E.ElevatorLayout.CarMinZ, zb + t, 0f, ch).GetComponent<Renderer>());
                art.Walls.Add(Slab(g, "CarSideB" + i, carWall, r.MaxX, r.MaxX + t, E.ElevatorLayout.CarMinZ, zb + t, 0f, ch).GetComponent<Renderer>());
                art.Walls.Add(Slab(g, "CarBack" + i, carWall, r.MinX, r.MaxX, zb, zb + t, 0f, ch).GetComponent<Renderer>());
                art.Walls.Add(Slab(g, "JambA" + i, carWall, r.MinX, r.MinX + j, z1, z2, 0f, ch).GetComponent<Renderer>());
                art.Walls.Add(Slab(g, "JambB" + i, carWall, r.MaxX - j, r.MaxX, z1, z2, 0f, ch).GetComponent<Renderer>());

                // 문 짝은 문틀 면보다 얇게 — 열려 줄어들 때 앞뒤 면이 벽과 겹쳐 깜빡이지 않는다.
                float zl0 = z1 + 0.08f, zl1 = z2 - 0.08f;
                art.LeafA = Slab(g, "DoorA" + i, door, r.MinX + j, r.CenterX, zl0, zl1, 0f, DoorHeight).transform;
                art.LeafB = Slab(g, "DoorB" + i, door, r.CenterX, r.MaxX - j, zl0, zl1, 0f, DoorHeight).transform;
                art.Sign = ElevatorSignFace.Create("Sign" + i, rt);
                art.Countdown = ElevatorSignFace.Create("Countdown" + i, rt, true);
            }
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
