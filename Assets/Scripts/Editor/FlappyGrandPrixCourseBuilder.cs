using System.Collections.Generic;
using System.Linq;
using LOP.MapTools;
using UnityEditor;
using UnityEngine;
using GP = LOP.MapTools.GrandPrixCourse;

namespace LOP.EditorTools
{
    /// <summary>
    /// 맵 씬의 코스를 <b>광산 그랑프리</b>로 굽는다. 모양·박자는 전부 <see cref="GrandPrixCourse"/>가 정하고 여기서는 그 숫자를
    /// 콜라이더와 움직임 표시(<see cref="LOP.FlappyCycleMover"/>·<see cref="LOP.FlappyPathMover"/>·<see cref="LOP.FlappyRockfall"/>)로 세운다.
    /// 옷은 <see cref="FlappyGrandPrixDressing"/>이 입힌다 — 판정용 상자는 그림이 없다.
    ///
    /// <para>옛 광산 굽기(<see cref="FlappyMineCourseBuilder"/>)·전통 굽기와 같은 <c>ComposedMap</c>을 갈아 끼운다.</para>
    /// </summary>
    public static class FlappyGrandPrixCourseBuilder
    {
        private const string UndoName = "Build grand prix course";
        /// <summary>바닥·천장을 출발 뒤·결승 뒤로 더 뻗는 길이(m).</summary>
        internal const float EndMargin = 40f;
        //  통로 곡선을 꺾은선으로 줄일 때 허용하는 어긋남(m) — 그림도 같은 점을 쓰므로 판정과 그림은 늘 같다.
        private const float CurveTolerance = 0.01f;
        private const float SampleStep = 0.1f;
        private const float RailStep = 0.5f;
        private const float SpawnWindow = 3.75f;
        //  판정 상자의 깊이(z). 새는 z 0 평면에서만 난다.
        private const float Depth = 2.5f;
        internal const float PipeReach = 26f, PadDepth = 16f, DrillReach = 18f;

        //  깊은 낙하(사용자 결정 12-27): 날갯짓을 오래 참을수록 게이지가 빨리 찬다. 막 떨어지면 초당 0.05칸, 0.8초 이어 떨어지면 2.2칸 —
        //  10 m쯤 한 번에 떨어지면 거의 한 칸이다. 안전하게 날기만 해도 차던 연속 날갯짓 보상은 이 맵에서 뺀다.
        internal static readonly (float start, float full, float ramp) DeepDive = (0.05f, 2.2f, 0.8f);

        internal static void ApplyRules(GameObject composed)
            => FlappyClassicCourseBuilder.ApplyMapRules(composed, chaser: false, manualDash: true, moteCharge: false, diveCharge: true,
                                                        deepDive: DeepDive, comboReward: false, firstGateLow: GP.Pipes()[0].Low);

        [MenuItem("LOP/Debug/Flappy 광산 그랑프리 굽기")]
        public static void BuildFromMenu() => Debug.Log(Build(save: true));

        public static string Build(bool save)
        {
            var composed = GameObject.Find("ComposedMap");
            if (composed == null)
            {
                return "[광산 그랑프리] 씬에 ComposedMap이 없다 — 맵 씬(Assets/Art/Scenes/FlappyRaceMap.unity)을 먼저 열어라.";
            }
            //  마커(FinishLine·SpawnPoint)를 먼저 빼낸다 — ComposedMap 자식이라 그냥 지우면 같이 사라진다.
            FlappyClassicCourseBuilder.RescueMarkers(composed.transform);
            Undo.RegisterFullObjectHierarchyUndo(composed, UndoName);
            for (int i = composed.transform.childCount - 1; i >= 0; i--)
            {
                Undo.DestroyObjectImmediate(composed.transform.GetChild(i).gameObject);
            }

            BuildCourse(composed.transform);

            ApplyRules(composed);
            FlappyClassicCourseBuilder.PlaceSpawns((float)GP.Floor(0), (float)GP.Ceil(0), SpawnWindow, GP.Pipes()[0].Low + SpawnWindow * 0.5f);
            FlappyClassicCourseBuilder.PlaceFinish(GP.Length, x => (float)GP.Mid(x));
            BuildCorridorLine(composed);

            string dressed = FlappyGrandPrixDressing.Dress(composed.transform);
            FlappyClassicCourseBuilder.SetClassicBackdropActive(false, UndoName);
            FlappyClassicCourseBuilder.SetFinishMarkerVisible(false, UndoName);
            FlappyMineCourseBuilder.BakeSections(composed.transform, GP.Sections.Select(s => new MineSection(s.Name, s.X, s.Act)).ToList());

            Physics.SyncTransforms();
            if (save) { FlappyClassicCourseBuilder.EditorSceneManagerSave(); }
            return $"[광산 그랑프리] 길이 {GP.Length:F0} m · 콜라이더 {composed.GetComponentsInChildren<Collider>().Length}개"
                 + $" · 박자 {composed.GetComponentsInChildren<LOP.FlappyCycleMover>().Length} · 길 {composed.GetComponentsInChildren<LOP.FlappyPathMover>().Length}"
                 + $" · 낙석 {composed.GetComponentsInChildren<LOP.FlappyRockfall>().Length} · {dressed}{Strays(composed)}";
        }

        //  맵 씬의 뿌리는 "---이름---" 묶음과 ComposedMap뿐이다. 다른 모드의 실행 중 그림이 열린 씬에 흘러들어 같이 저장된 적이 두 번 있다.
        private static string Strays(GameObject composed)
        {
            string[] names = composed.scene.GetRootGameObjects().Where(g => g != composed && g.name.StartsWith("---") == false).Select(g => g.name).ToArray();
            return names.Length == 0 ? "" : $" · ⚠ 맵 것이 아닌 물체가 씬에 섞여 있다: {string.Join(", ", names)}";
        }

        /// <summary>판정이 있는 것 전부를 <paramref name="root"/> 아래에 세운다(그림 없음).</summary>
        internal static void BuildCourse(Transform root)
        {
            Corridor(root);
            Pipes(root);
            Pads(root);
            Rockfalls(root);
            Train(root);
            Diggers(root);
            Shafts(root);
            Tubs(root);
        }

        // ── 통로 ──
        internal static List<Vector2> FloorLine() => Simplify(GP.Floor);
        internal static List<Vector2> CeilingLine() => Simplify(GP.Ceil);

        private static void Corridor(Transform root)
        {
            Transform rock = Child(root, "Rock", Vector3.zero);
            List<Vector2> floor = FloorLine(), ceiling = CeilingLine();
            for (int i = 0; i + 1 < floor.Count; i++)
            {
                Slab(rock, $"Floor_{i}", FlappyMineGeometry.FloorQuad(floor[i].x, floor[i].y, floor[i + 1].x, floor[i + 1].y, FlappyClassicCourseBuilder.WallThickness));
            }
            for (int i = 0; i + 1 < ceiling.Count; i++)
            {
                Slab(rock, $"Ceiling_{i}", FlappyMineGeometry.CeilingQuad(ceiling[i].x, ceiling[i].y, ceiling[i + 1].x, ceiling[i + 1].y, FlappyClassicCourseBuilder.WallThickness));
            }
        }

        private static List<Vector2> Simplify(System.Func<double, double> f)
        {
            int n = Mathf.RoundToInt((GP.Length + EndMargin * 2f) / SampleStep);
            var all = new List<Vector2>(n + 1);
            for (int i = 0; i <= n; i++)
            {
                float x = -EndMargin + i * SampleStep;
                all.Add(new Vector2(x, (float)f(x)));
            }
            var keep = new SortedSet<int> { 0, n };
            var stack = new Stack<(int a, int b)>();
            stack.Push((0, n));
            while (stack.Count > 0)
            {
                (int a, int b) = stack.Pop();
                int worst = -1;
                float off = CurveTolerance;
                for (int i = a + 1; i < b; i++)
                {
                    float d = Mathf.Abs(all[i].y - Mathf.Lerp(all[a].y, all[b].y, (i - a) / (float)(b - a)));
                    if (d > off) { off = d; worst = i; }
                }
                if (worst < 0) { continue; }
                keep.Add(worst);
                stack.Push((a, worst));
                stack.Push((worst, b));
            }
            return keep.Select(i => all[i]).ToList();
        }

        private static void Slab(Transform parent, string name, Vector2[] polygon)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, worldPositionStays: false);
            go.layer = LayerMask.NameToLayer("Default");
            var c = go.AddComponent<MeshCollider>();
            c.sharedMesh = FlappyClassicCourseBuilder.PrismMesh(name, polygon, -Depth * 0.5f, Depth * 0.5f);
            c.convex = true;
        }

        // ── 파이프 ──
        private static void Pipes(Transform root)
        {
            foreach (GP.Pipe p in GP.Pipes())
            {
                Transform t = Child(root, $"Pipe_{p.X:F1}", new Vector3(p.X, 0f, 0f));
                if (p.HasLow)
                {
                    Box(t, "Low", -GP.PipeHalf, p.Low - PipeReach, GP.PipeHalf, p.Low);
                }
                Box(t, "High", -GP.PipeHalf, p.High, GP.PipeHalf, p.High + PipeReach);
            }
        }

        // ── 꺼지는 발판 ──
        private static void Pads(Transform root)
        {
            int i = 0;
            foreach (GP.Pad p in GP.Pads())
            {
                LOP.FlappyCycleMover m = Cycle(root, $"Pad_{i++}", new Vector3((p.X0 + p.X1) * 0.5f, p.Top, 0f), GP.PadPeriod, p.Phase, GP.PadKeys);
                m.Solid = true;
                float half = (p.X1 - p.X0) * 0.5f;
                Box(m.Body, "Deck", -half, -PadDepth, half, 0f);
            }
        }

        // ── 낙석 ──
        private static void Rockfalls(Transform root)
        {
            foreach (GP.Chute c in GP.Chutes)
            {
                float top = (float)GP.Ceil(c.X), size = c.Radius * 2f;
                Transform marker = Child(root, $"Rockfall_{c.X:F1}", new Vector3(c.X, top, 0f));
                var r = marker.gameObject.AddComponent<LOP.FlappyRockfall>();
                r.Period = c.Period;
                r.Speed = c.Speed;
                r.Size = size;
                r.Drop = top - (float)GP.Floor(c.X) + size;
                r.HiddenRise = c.Radius + 1.5f;
                r.Phase = (c.Period - c.FallAt) / c.Period * 360f;
                r.Rock = Child(marker, "Rock", new Vector3(0f, r.HiddenRise, 0f));
                Ball(r.Rock, "Ball", c.Radius, Vector3.zero);
            }
        }

        // ── 폭주 열차 ──
        private static void Train(Transform root)
        {
            LOP.FlappyRailPath rail = Path(root, "TrainRail", GP.TrainStartX - 5f, GP.TrainStartX + GP.TrainLoop + 5f, GP.Rail);
            for (int t = 0; t < GP.TrainCount; t++)
            {
                for (int c = 0; c <= GP.CarsPerTrain; c++)
                {
                    float length = c == 0 ? GP.LocoLength : GP.CarLength, height = c == 0 ? GP.LocoHeight : GP.CarHeight;
                    double offset = GP.TrainCenterAtZero(t, c) - GP.TrainStartX;
                    LOP.FlappyPathMover m = Runner(root, c == 0 ? $"Loco_{t}" : $"Car_{t}_{c}", rail, GP.TrainStartX, GP.TrainLoop,
                        (float)(((offset % GP.TrainLoop) + GP.TrainLoop) % GP.TrainLoop), GP.TrainSpeed, GP.TrainGapSeconds);
                    m.Axle = length * 0.5f - 0.6f;
                    if (c == GP.CarsPerTrain)
                    {
                        m.TailWind = true;
                        m.RearOffset = length * 0.5f;
                        m.WindFromX = GP.WindFromX;
                        m.WindToX = GP.WindToX;
                    }
                    Box(m.transform, "Hull", -length * 0.5f, 0f, length * 0.5f, height);
                }
            }
        }

        // ── 초대형 굴착기(원뿔 드릴) ──
        private static void Diggers(Transform root)
        {
            int i = 0;
            foreach (GP.Digger d in GP.Diggers())
            {
                LOP.FlappyCycleMover m = Cycle(root, $"Digger_{i++}", Vector3.zero, GP.BitePeriod, 0f, GP.BiteKeys);
                var drills = new List<Transform> { Drill(m.Body, "Drill", d.Main, GP.BigDrill) };
                for (int k = 0; k < d.Jaws.Length; k++) { drills.Add(Drill(m.Body, $"Jaw_{k}", d.Jaws[k], GP.SmallDrill)); }
                //  제 축으로 도는 원뿔은 옆모습이 안 변한다 — 판정은 돌리지 않고 그림만 돈다(FlappyGrandPrixFx).
                m.Wheels = drills.ToArray();
                m.WheelSpeeds = new float[drills.Count];
            }
        }

        /// <summary>드릴 하나. 돌려주는 것은 몸통 어귀(끝에서 Length 뒤)이고, 그 밑의 "Shape"는 끝이 원점·몸통이 +y인 틀이다.</summary>
        private static Transform Drill(Transform body, string name, GP.Drill d, GP.DrillSize s)
        {
            Transform root = Child(body, name, new Vector3(d.X, d.Y + (d.FromAbove ? s.Length : -s.Length), 0f));
            Transform shape = Child(root, "Shape", new Vector3(0f, d.FromAbove ? -s.Length : s.Length, 0f));
            shape.localRotation = Quaternion.Euler(0f, 0f, d.FromAbove ? 0f : 180f);
            Ball(shape, "Tip", s.Tip, Vector3.up * s.Tip);
            //  비스듬한 두 옆면. 상자의 바깥 면이 곧 옆선이고, 안쪽으로 두께를 준다(반대쪽 옆선을 넘지 않을 만큼).
            var side = new Vector2(s.Half - s.Tip, s.Length - s.Tip);
            float tilt = Mathf.Atan2(side.x, side.y), lean = tilt * Mathf.Rad2Deg, thick = 1.8f * s.Tip * Mathf.Cos(tilt) / Mathf.Cos(2f * tilt);
            for (int k = -1; k <= 1; k += 2)
            {
                Transform t = Child(shape, k < 0 ? "SideL" : "SideR", new Vector3(k * s.Tip, s.Tip, 0f));
                t.localRotation = Quaternion.Euler(0f, 0f, -k * lean);
                Box(t, "Face", k < 0 ? 0f : -thick, 0f, k < 0 ? thick : 0f, side.magnitude);
            }
            Box(shape, "Body", -s.Body, s.Length, s.Body, DrillReach);
            return root;
        }

        // ── 추락 승강기 ──
        private static void Shafts(Transform root)
        {
            foreach (GP.Shaft s in GP.Shafts)
            {
                LOP.FlappyCycleMover m = Cycle(root, $"Shaft_{s.X:F0}", new Vector3(s.X, 0f, 0f), s.Period, s.PhaseSeconds, s.Keys);
                for (int k = 0; k < GP.SlabCount; k++)
                {
                    Transform cage = Child(m.Body, $"Cage_{k}", new Vector3(0f, (float)GP.SlabY(s, k), 0f));
                    Box(cage, "Box", -s.HalfWidth, GP.SlabBottom, s.HalfWidth, GP.SlabTop);
                }
            }
        }

        // ── 광차 비탈 ──
        private static void Tubs(Transform root)
        {
            for (int i = 0; i < GP.TubCount; i++)
            {
                int n = i;
                LOP.FlappyRailPath path = Path(root, $"TubPath_{i}", GP.TubStartX - 1f, GP.TubStartX + GP.TubLoop + 1f, x => GP.TubY(n, x));
                LOP.FlappyPathMover m = Runner(root, GP.TubHangs(i) ? $"TubHanging_{i}" : $"Tub_{i}", path, GP.TubStartX, GP.TubLoop,
                    i * GP.TubGap, GP.TubSpeed, GP.TubLoop / -GP.TubSpeed);
                if (GP.TubHangs(i) == false)
                {
                    m.Axle = GP.CarAxle;
                    Box(m.transform, "Hull", -GP.CarLength * 0.5f, 0f, GP.CarLength * 0.5f, GP.CarHeight);
                    continue;
                }
                //  바구니 그림을 따라 위가 넓은 통 + 밧줄과 걸이. 통 위 틈으로 새가 끼어들지 못하게 줄까지 막는다.
                Box(m.transform, "Bucket", -1f, -1.4f, 1f, -0.3f);
                Box(m.transform, "BucketRim", -1.28f, -0.3f, 1.28f, 0.65f);
                Box(m.transform, "Rope", -0.5f, 0.65f, 0.5f, GP.BasketDrop + 0.3f);
            }
        }

        // ── 카메라 ──
        private static void BuildCorridorLine(GameObject composed)
        {
            var line = composed.GetComponent<LOP.FlappyCorridorLine>();
            if (line == null) { line = Undo.AddComponent<LOP.FlappyCorridorLine>(composed); }
            Undo.RecordObject(line, UndoName);
            var points = new List<Vector2>();
            var extra = new List<float>();
            for (float x = -EndMargin; x <= GP.Length + EndMargin; x += 1f)
            {
                points.Add(new Vector2(x, (float)GP.CameraY(x)));
                extra.Add((float)GP.CameraExtra(x));
            }
            line.Points = points.ToArray();
            line.ExtraDistances = extra.ToArray();
            line.PaintedAir = true;
            EditorUtility.SetDirty(line);
        }

        // ── 도우미 ──
        private static LOP.FlappyCycleMover Cycle(Transform root, string name, Vector3 position, float period, float phase, (float t, float y)[] keys)
        {
            Transform t = Child(root, name, position);
            var m = t.gameObject.AddComponent<LOP.FlappyCycleMover>();
            m.Period = period;
            m.PhaseSeconds = phase;
            m.Keys = keys.Select(k => new Vector2(k.t, k.y)).ToArray();
            m.Body = Child(t, "Body", Vector3.zero);
            return m;
        }

        private static LOP.FlappyPathMover Runner(Transform root, string name, LOP.FlappyRailPath path, float startX, float loop, float offset, float speed, float pattern)
        {
            Transform t = Child(root, name, Vector3.zero);
            var m = t.gameObject.AddComponent<LOP.FlappyPathMover>();
            m.Path = path;
            m.StartX = startX;
            m.LoopLength = loop;
            m.Offset = offset;
            m.Speed = speed;
            m.PatternSeconds = pattern;
            t.position = new Vector3(startX + offset, path.HeightAt(startX + offset), 0f);
            return m;
        }

        private static LOP.FlappyRailPath Path(Transform root, string name, float from, float to, System.Func<double, double> y)
        {
            var p = Child(root, name, Vector3.zero).gameObject.AddComponent<LOP.FlappyRailPath>();
            p.StartX = from;
            p.Step = RailStep;
            p.Heights = Enumerable.Range(0, Mathf.CeilToInt((to - from) / RailStep) + 1).Select(i => (float)y(from + i * RailStep)).ToArray();
            return p;
        }

        internal static Transform Child(Transform parent, string name, Vector3 localPosition)
        {
            var go = new GameObject(name) { layer = LayerMask.NameToLayer("Default") };
            go.transform.SetParent(parent, worldPositionStays: false);
            go.transform.localPosition = localPosition;
            return go.transform;
        }

        private static Transform Part(Transform parent, string name) => Child(parent, name, Vector3.zero);

        private static void Box(Transform parent, string name, float x0, float y0, float x1, float y1)
        {
            var c = Part(parent, name).gameObject.AddComponent<BoxCollider>();
            c.center = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, 0f);
            c.size = new Vector3(x1 - x0, y1 - y0, Depth);
        }

        private static void Ball(Transform parent, string name, float radius, Vector3 at)
        {
            Child(parent, name, at).gameObject.AddComponent<SphereCollider>().radius = radius;
        }
    }
}
