using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;
using Object = UnityEngine.Object;

namespace LOP
{
    /// <summary>
    /// 광산 그랑프리의 살아 있는 그림: 굴착기가 덮치기 직전의 빨간 등·우르르·바퀴 떨림, 덮친 순간의 쿵(흔들림·먼지), 승강기·낙석의 경고등,
    /// 열차 꼬리의 바람 줄, 기관차의 증기, 굴러가는 수레바퀴와 줄을 타는 도르래, 제자리에서 도는 바퀴, 들썩이는 관중, 펄럭이는 결승 천.
    ///
    /// <para><b>그림·소리만이다.</b> 박자는 시뮬과 같은 식을 내 예측 틱으로 읽는다 — 판정이 그 틱으로 서 있으므로 등이 꺼지는 순간이 곧 움직이는 순간이다.
    /// 맵 그림과의 약속은 이름 앞머리뿐이다(굽기 <c>FlappyGrandPrixDressing</c>). 그런 이름이 없는 맵에서는 아무 일도 하지 않는다.</para>
    /// </summary>
    public class FlappyGrandPrixFx : ITickable, IDisposable
    {
        /// <summary>"Crowd_…" 관중 한 명 · "Beacon_…" 경고등 · "Spin_이름_±도/초_번호" 제자리에서 도는 장식 · "DrillSpin_이름_±도/초" 제 축으로 도는 드릴 날
        /// · "Wave_both|left_이름" 물결치는 천(양쪽 또는 왼쪽만 묶임) · "Smoke_이름" 증기가 나오는 굴뚝 끝
        /// · "Roll_반지름" 달린 거리만큼 구르는 바퀴 · "Tilt_이름" 길의 기울기를 따라 눕는 도르래(둘 다 <see cref="FlappyPathMover"/>의 자식).</summary>
        public const string RollPrefix = "Roll_", TiltPrefix = "Tilt_", WavePrefix = "Wave_", SmokePrefix = "Smoke_", CrowdPrefix = "Crowd_", BeaconPrefix = "Beacon_", SpinPrefix = "Spin_", DrillPrefix = "DrillSpin_";
        /// <summary>"Beacon_Exit_달리는 것의 이름_거리" — 그런 이름의 <see cref="FlappyPathMover"/>가 등 오른쪽 이 거리 안에서 다가오면 깜박인다.</summary>
        public const string ExitLamp = "Exit_";
        /// <summary>경고등이 켜졌을 때만 보이는 빛무리(경고등의 자식).</summary>
        public const string GlowName = "Glow";
        /// <summary>움직이기 몇 초 전부터 등이 깜박이나. 굴착기가 멈칫하는 시간(0.9초)의 뒤쪽 절반이다.</summary>
        internal const float AlarmSeconds = 0.45f;
        private const float ViewHalf = 26f;          // 화면 밖(카메라에서 이보다 먼 것)은 건너뛴다
        private const float SlamRange = 17f;         // 이 안에서 덮쳐야 흔들리고 소리가 난다
        private const float SlamTrauma = 0.5f;
        private const float BlinkHz = 7f, CrowdHz = 1.6f, CrowdHop = 0.16f;
        private const int WindLines = 18, WideEvery = 3, Chevrons = 3, LinePixels = 16;   // 셋에 하나는 굵고 옅은 띠 — 바람이 부는 자리가 한눈에 보이게
        /// <summary>움직이기 직전 바퀴 그림이 좌우로 떠는 폭(m, 한쪽). 판정은 안 떨므로 눈에 띌 만큼만 — 크면 안 닿았는데 맞은 것처럼 보인다.</summary>
        internal const float ShakeAmplitude = 0.08f;
        private const float ShakeHz = 14f;
        private static readonly Color DustColor = new Color(0.86f, 0.72f, 0.55f, 0.9f), BeaconOff = new Color(0.48f, 0.16f, 0.19f), BeaconOn = new Color(1.6f, 0.28f, 0.24f),
            BulbOn = new Color(1.6f, 0.95f, 0.8f);   // 빨간 띠 위의 전구 — 가운데가 하얗게 달아야 띠에 묻히지 않는다
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        private readonly Func<long> currentTick;
        private readonly Func<double> secondsPerTick;
        private readonly Func<float?> viewX;
        private readonly Action<float> addTrauma;
        private readonly Action<Vector3> dust;
        private readonly IFlappyAudio audio;
        private readonly Func<bool> mapArrived;

        private sealed class Beacon { public MeshRenderer Renderer, Glow; public Color On; public int Slot; public FlappyCycleMover Mover; public FlappyRockfall Rockfall; public string Coming; public float Lead; public bool? Lit; }
        private readonly List<Beacon> beacons = new List<Beacon>();
        private readonly List<(Transform t, Vector3 home, float beat)> crowd = new List<(Transform, Vector3, float)>();
        private readonly List<(Transform t, float speed)> spins = new List<(Transform, float)>(), drillSpins = new List<(Transform, float)>();
        private readonly List<FlappyCycleMover> diggers = new List<FlappyCycleMover>();
        private readonly Dictionary<FlappyCycleMover, List<(Transform t, Vector3 home)>> wheelLooks = new Dictionary<FlappyCycleMover, List<(Transform, Vector3)>>();
        private sealed class Runner { public FlappyPathMover Mover; public string Name; public float[] Travelled; public readonly List<(Transform t, float radius)> Wheels = new List<(Transform, float)>(); public readonly List<Transform> Tilts = new List<Transform>(); }
        private readonly Dictionary<FlappyPathMover, Runner> runners = new Dictionary<FlappyPathMover, Runner>();
        private readonly List<FlappyPathMover> windy = new List<FlappyPathMover>();
        private readonly Dictionary<FlappyCycleMover, bool> wasMoving = new Dictionary<FlappyCycleMover, bool>(), wasAlarmed = new Dictionary<FlappyCycleMover, bool>();
        private readonly List<SpriteRenderer> lines = new List<SpriteRenderer>();
        private sealed class Cloth { public Transform T; public Mesh Mesh; public Vector3[] Home, Now; public float X0, Width; public bool BothEnds; }
        private readonly List<Cloth> cloths = new List<Cloth>();
        private readonly List<Transform> chimneys = new List<Transform>();
        private readonly List<SpriteRenderer> puffs = new List<SpriteRenderer>();
        private const int PuffsPerChimney = 5;
        private const float PuffSeconds = 0.9f, WaveHeight = 0.13f;
        private Texture2D puffTexture;
        private Sprite puffSprite;
        private MaterialPropertyBlock block;
        private GameObject root;
        private Texture2D lineTexture;
        private Sprite lineSprite;
        private Transform probe;             // 찾아 둔 것 중 하나 — 사라졌으면 맵이 다시 올라온 것이다
        private float clock, nextSearchAt;
        private int searches;
        private const int MaxSearches = 6;   // 맵은 따로 올라온다 — 1초 간격으로 몇 번만 찾고 그만둔다

        [VContainer.Inject]
        public FlappyGrandPrixFx(GameFramework.Runner.IRunner runner, EntityRenderClock renderClock, FlappyCameraShake shake, FlappyBurstFx burst, IFlappyAudio audio)
            : this(() => runner.tickUpdater?.tick ?? 0, () => renderClock.SecondsPerTick, () => Camera.main != null ? Camera.main.transform.position.x : (float?)null,
                   shake.AddTrauma, at => burst.Burst(at, DustColor, 9, 3.4f, 0.55f, 0.3f), audio, FlappyMapArrival.Arrived)
        {
        }

        internal FlappyGrandPrixFx(Func<long> currentTick, Func<double> secondsPerTick, Func<float?> viewX, Action<float> addTrauma, Action<Vector3> dust, IFlappyAudio audio, Func<bool> mapArrived = null)
        {
            this.currentTick = currentTick;
            this.secondsPerTick = secondsPerTick;
            this.viewX = viewX;
            this.addTrauma = addTrauma;
            this.dust = dust;
            this.audio = audio;
            this.mapArrived = mapArrived ?? (() => true);
        }

        internal int LitBeacons { get { int n = 0; foreach (var b in beacons) { if (b.Lit == true) { n++; } } return n; } }
        internal int VisiblePuffs { get { int n = 0; foreach (var p in puffs) { if (p.enabled) { n++; } } return n; } }
        internal int VisibleWindLines { get { int n = 0; foreach (var l in lines) { if (l.enabled) { n++; } } return n; } }

        /// <summary>
        /// 박자 안의 이 순간: 지금 움직이는 중인가, 아니면 다음 움직임까지 몇 초 남았나. 표가 끝난 뒤(또는 첫 점 앞)는 다음 바퀴의 첫 움직임까지 센다.
        /// 움직임이 없는 표면 남은 시간은 무한대.
        /// </summary>
        internal static bool MovingAt(Vector2[] keys, float period, double s, out float untilMove)
        {
            untilMove = float.PositiveInfinity;
            for (int lap = 0; lap < 2; lap++)
            {
                for (int i = 1; i < keys.Length; i++)
                {
                    if (Mathf.Approximately(keys[i].y, keys[i - 1].y)) { continue; }
                    float from = keys[i - 1].x + lap * period, to = keys[i].x + lap * period;
                    if (s >= from && s < to) { untilMove = 0f; return true; }
                    if (from > s) { untilMove = (float)(from - s); return false; }
                }
            }
            return false;
        }

        public void Tick() => Tick(Time.deltaTime);

        internal void Tick(float deltaTime)
        {
            clock += deltaTime;
            if (probe == null && Search() == false) { return; }
            float? view = viewX();
            double spt = secondsPerTick();
            if (view == null || spt <= 0d) { return; }
            long tick = currentTick();

            UpdateBeacons(view.Value, tick, (float)spt);
            UpdateDiggers(view.Value, tick, (float)spt);
            UpdateWind(view.Value);
            UpdateRunners(view.Value);
            UpdateSmoke(view.Value);
            UpdateCloths(view.Value);
            foreach (var (t, home, beat) in crowd)
            {
                if (Mathf.Abs(t.position.x - view.Value) > ViewHalf) { continue; }
                float hop = Mathf.Abs(Mathf.Sin((clock * CrowdHz + beat) * Mathf.PI));
                t.localPosition = home + Vector3.up * (hop * CrowdHop);
            }
            foreach (var (t, speed) in spins)
            {
                if (Mathf.Abs(t.position.x - view.Value) <= ViewHalf + 8f) { t.localRotation = Quaternion.Euler(0f, 0f, Mathf.Repeat(clock * speed, 360f)); }
            }
            foreach (var (t, speed) in drillSpins)
            {
                if (Mathf.Abs(t.position.x - view.Value) <= ViewHalf + 8f) { t.localRotation = Quaternion.Euler(0f, Mathf.Repeat(clock * speed, 360f), 0f); }
            }
        }

        private bool Search()
        {
            if (searches > 0 && ReferenceEquals(probe, null) == false)
            {
                Forget();   // 맵이 다시 올라왔다(라운드마다) — 처음부터 다시 찾는다
            }
            if (searches >= MaxSearches || clock < nextSearchAt) { return false; }
            nextSearchAt = clock + 1f;
            if (mapArrived() == false) { return false; }   // 맵을 받는 중 — 횟수를 세지 않는다
            searches++;
            foreach (var line in Object.FindObjectsByType<FlappyCorridorLine>(FindObjectsSortMode.None))
            {
                foreach (Transform t in line.GetComponentsInChildren<Transform>()) { Take(t); }
            }
            foreach (var m in Object.FindObjectsByType<FlappyCycleMover>(FindObjectsSortMode.None))
            {
                if (beacons.Count > 0 && m.Wheels.Length > 0) { diggers.Add(m); wheelLooks[m] = LooksOf(m); }
            }
            foreach (var m in Object.FindObjectsByType<FlappyPathMover>(FindObjectsSortMode.None)) { if (m.TailWind && m.Path != null) { windy.Add(m); } }
            return probe != null;
        }

        private void Take(Transform t)
        {
            if (t.name.StartsWith(CrowdPrefix, StringComparison.Ordinal))
            {
                crowd.Add((t, t.localPosition, crowd.Count * 0.37f % 1f));
                probe = t;
            }
            else if (t.name.StartsWith(SpinPrefix, StringComparison.Ordinal) || t.name.StartsWith(DrillPrefix, StringComparison.Ordinal))
            {
                string[] parts = t.name.Split('_');
                if (parts.Length > 2 && float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float speed))
                {
                    (t.name.StartsWith(DrillPrefix, StringComparison.Ordinal) ? drillSpins : spins).Add((t, speed));
                    probe = t;
                }
            }
            else if (t.name.StartsWith(WavePrefix, StringComparison.Ordinal) && t.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null && filter.sharedMesh.isReadable)
            {
                //  맵의 메시를 고치지 않게 복사본을 물결치게 한다.
                Mesh mesh = Object.Instantiate(filter.sharedMesh);
                filter.sharedMesh = mesh;
                Vector3[] home = mesh.vertices;
                cloths.Add(new Cloth { T = t, Mesh = mesh, Home = home, Now = (Vector3[])home.Clone(), X0 = mesh.bounds.min.x, Width = Mathf.Max(0.01f, mesh.bounds.size.x),
                    BothEnds = t.name.StartsWith(WavePrefix + "both", StringComparison.Ordinal) });
                probe = t;
            }
            else if (t.name.StartsWith(RollPrefix, StringComparison.Ordinal) || t.name.StartsWith(TiltPrefix, StringComparison.Ordinal))
            {
                var mover = t.GetComponentInParent<FlappyPathMover>();
                if (mover == null || mover.Path == null) { return; }
                if (runners.TryGetValue(mover, out Runner runner) == false) { runners[mover] = runner = new Runner { Mover = mover, Name = mover.name, Travelled = Travelled(mover.Path) }; }
                if (t.name.StartsWith(TiltPrefix, StringComparison.Ordinal)) { runner.Tilts.Add(t); }
                else if (float.TryParse(t.name.Substring(RollPrefix.Length), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float radius) && radius > 0f) { runner.Wheels.Add((t, radius)); }
                probe = t;
            }
            else if (t.name.StartsWith(SmokePrefix, StringComparison.Ordinal))
            {
                chimneys.Add(t);
                probe = t;
            }
            else if (t.name.StartsWith(BeaconPrefix, StringComparison.Ordinal) && t.TryGetComponent(out MeshRenderer r))
            {
                int slot = Array.FindIndex(r.sharedMaterials, m => m != null && m.name.StartsWith("Beacon", StringComparison.Ordinal));
                if (slot < 0) { return; }
                Transform glow = t.Find(GlowName);
                string[] exit = t.name.StartsWith(BeaconPrefix + ExitLamp, StringComparison.Ordinal) ? t.name.Split('_') : null;
                float lead = 0f;
                if (exit != null && (exit.Length < 4 || float.TryParse(exit[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lead) == false)) { exit = null; }
                beacons.Add(new Beacon { Coming = exit != null ? exit[2] + "_" : null, Lead = lead, Renderer = r, Glow = glow != null ? glow.GetComponent<MeshRenderer>() : null, Slot = slot, On = r.sharedMaterials[slot].name == "BeaconBulb" ? BulbOn : BeaconOn, Mover = t.GetComponentInParent<FlappyCycleMover>(), Rockfall = t.GetComponentInParent<FlappyRockfall>() });
                probe = t;
            }
        }

        /// <summary>모든 경고가 함께 깜박이는 박자 — 경고등과 낙석의 붉은 띠가 같이 읽는다.</summary>
        internal static bool Blink(long tick, float secondsPerTick) => (float)(tick * (double)secondsPerTick * BlinkHz % 1.0) < 0.55f;

        private void UpdateBeacons(float view, long tick, float spt)
        {
            bool blink = Blink(tick, spt);
            foreach (Beacon b in beacons)
            {
                if (Mathf.Abs(b.Renderer.transform.position.x - view) > ViewHalf) { continue; }
                bool on;
                if (b.Rockfall != null)
                {
                    FlappyRockfall r = b.Rockfall;
                    on = blink && FlappyRockfallWarnFx.WarnLevel(r.Period, r.Speed, r.Drop, r.Phase, tick, spt, FlappyRockfallWarnFx.WarnSeconds) > 0f;
                }
                else if (b.Coming != null) { on = blink && Approaching(b); }
                else
                {
                    on = b.Mover != null && (Moving(b.Mover, tick, spt, out float until) || (until <= AlarmSeconds && blink));
                }
                if (b.Lit == on) { continue; }
                b.Lit = on;
                block ??= new MaterialPropertyBlock();
                block.SetColor(BaseColor, on ? b.On : BeaconOff);
                b.Renderer.SetPropertyBlock(block, b.Slot);
                if (b.Glow != null) { b.Glow.enabled = on; }
            }
        }

        private bool Approaching(Beacon b)
        {
            float lamp = b.Renderer.transform.position.x;
            foreach (Runner r in runners.Values)
            {
                float ahead = r.Mover.transform.position.x - lamp;
                if (ahead > 0f && ahead < b.Lead && r.Mover.Speed < 0f && r.Name.StartsWith(b.Coming, StringComparison.Ordinal)) { return true; }
            }
            return false;
        }

        private void UpdateDiggers(float view, long tick, float spt)
        {
            foreach (FlappyCycleMover m in diggers)
            {
                float x = m.Wheels[0].position.x;
                bool moving = Moving(m, tick, spt, out float until), alarmed = moving == false && until <= AlarmSeconds;
                Shake(m, alarmed && Mathf.Abs(x - view) <= ViewHalf ? 1f - 0.5f * until / AlarmSeconds : 0f);
                //  처음 본 순간은 기억만 한다 — 판에 막 들어왔을 때 헛 쿵이 나지 않게.
                bool known = wasMoving.TryGetValue(m, out bool moved);
                wasAlarmed.TryGetValue(m, out bool warned);
                wasMoving[m] = moving;
                wasAlarmed[m] = alarmed;
                float far = Mathf.Abs(x - view);
                if (known == false || far > SlamRange) { continue; }
                if (alarmed && warned == false) { audio?.Play(FlappySfx.Rumble); }
                if (moved && moving == false)
                {
                    addTrauma(SlamTrauma * (1f - 0.5f * far / SlamRange));
                    audio?.Play(FlappySfx.CrashFar);
                    foreach (Transform wheel in m.Wheels) { dust(new Vector3(wheel.position.x, wheel.position.y, -1.2f)); }
                }
            }
        }

        //  판정 공이 없는 그림만 고른다 — 공이 달린 것을 흔들면 판정이 떤다.
        private static List<(Transform, Vector3)> LooksOf(FlappyCycleMover m)
        {
            var looks = new List<(Transform, Vector3)>();
            foreach (Transform wheel in m.Wheels)
            {
                foreach (MeshRenderer r in wheel.GetComponentsInChildren<MeshRenderer>())
                {
                    if (r.transform.parent.GetComponent<MeshRenderer>() != null) { continue; }   // 그림에 딸린 그림(빛무리)은 부모를 따라 떤다
                    if (r.GetComponentInChildren<Collider>() == null) { looks.Add((r.transform, r.transform.localPosition)); }
                }
            }
            return looks;
        }

        private void Shake(FlappyCycleMover m, float strength)
        {
            Vector3 shake = Vector3.right * (Mathf.Sin(clock * ShakeHz * 2f * Mathf.PI) * ShakeAmplitude * strength);
            foreach (var (t, home) in wheelLooks[m]) { t.localPosition = home + t.parent.InverseTransformVector(shake); }
        }

        private static bool Moving(FlappyCycleMover m, long tick, float spt, out float until)
            => MovingAt(m.Keys, m.Period, FlappyCycleCurve.SecondsInCycle(m.Period, m.PhaseSeconds, tick, spt), out until);

        //  바람 줄은 판정과 같은 띠(FlappyTailWind)에만 그린다 — 줄이 보이는 곳이 곧 빨라지는 곳이다.
        private void UpdateWind(float view)
        {
            int used = 0, arrows = 0;
            foreach (FlappyPathMover m in windy)
            {
                float rear = m.transform.position.x - m.RearOffset;
                if (rear < m.WindFromX || rear > m.WindToX || Mathf.Abs(rear - view) > ViewHalf + FlappyTailWind.Length) { continue; }
                //  » 표시가 열차 쪽으로 흐른다 — 대시 버튼과 같은 모양이라 "여기 들어가면 빨라진다"로 읽힌다.
                for (int i = 0; i < Chevrons; i++, arrows++)
                {
                    float behind = FlappyTailWind.Length - Mathf.Repeat(clock * 5f + i * FlappyTailWind.Length / Chevrons, FlappyTailWind.Length);
                    float x = rear - behind;
                    FlappyTailWind.Band(behind, out float low, out float high);
                    float slope = Mathf.Atan2(m.Path.HeightAt(x + 0.5f) - m.Path.HeightAt(x - 0.5f), 1f) * Mathf.Rad2Deg;
                    SpriteRenderer arrow = Chevron(arrows);
                    arrow.transform.SetPositionAndRotation(new Vector3(x, m.Path.HeightAt(x) + (low + high) * 0.5f, 0.38f), Quaternion.Euler(0f, 0f, slope));
                    float edge = Mathf.Min(1f, Mathf.Min(behind / 1.2f, (FlappyTailWind.Length - behind) / 1.8f));
                    arrow.color = new Color(0.72f, 0.95f, 1f, 0.75f * edge);
                    arrow.enabled = true;
                }
                for (int i = 0; i < WindLines; i++, used++)
                {
                    SpriteRenderer line = Line(used);
                    float behind = Mathf.Repeat(i * 0.77f + clock * 7f + i * i * 0.13f, FlappyTailWind.Length);
                    float x = rear - behind;
                    FlappyTailWind.Band(behind, out float low, out float high);
                    float above = Mathf.Lerp(low + 0.25f, high - 0.25f, i * 0.618f % 1f);
                    float slope = Mathf.Atan2(m.Path.HeightAt(x + 0.5f) - m.Path.HeightAt(x - 0.5f), 1f) * Mathf.Rad2Deg;
                    line.transform.SetPositionAndRotation(new Vector3(x, m.Path.HeightAt(x) + above, 0.4f), Quaternion.Euler(0f, 0f, slope));
                    bool wide = i % WideEvery == 0;
                    line.transform.localScale = wide ? new Vector3(3.4f, 0.5f * LinePixels, 1f) : new Vector3(1.9f, 0.09f * LinePixels, 1f);   // (길이, 두께) m
                    float fade = Mathf.Min(1f, behind / 0.8f);
                    line.color = (wide ? new Color(0.6f, 0.9f, 1f, 0.3f) : new Color(1f, 1f, 1f, 0.8f)) * new Color(1f, 1f, 1f, 0.9f * fade * FlappyTailWind.Strength(Mathf.Max(0.01f, behind), above));
                    line.enabled = true;
                }
            }
            for (int i = used; i < lines.Count; i++) { lines[i].enabled = false; }
            for (int i = arrows; i < chevrons.Count; i++) { chevrons[i].enabled = false; }
        }

        //  길의 처음부터 각 점까지 실제로 달린 거리 — 비탈에서는 가로 거리보다 길다.
        private static float[] Travelled(FlappyRailPath path)
        {
            var sum = new float[Mathf.Max(1, path.Heights.Length)];
            for (int i = 1; i < sum.Length; i++) { sum[i] = sum[i - 1] + Mathf.Sqrt(path.Step * path.Step + Mathf.Pow(path.Heights[i] - path.Heights[i - 1], 2f)); }
            return sum;
        }

        //  바퀴는 미끄러지지 않고 구른다: 달린 거리 ÷ 반지름만큼 돈다(오른쪽으로 가면 시계 방향).
        private void UpdateRunners(float view)
        {
            foreach (Runner r in runners.Values)
            {
                float x = r.Mover.transform.position.x;
                if (Mathf.Abs(x - view) > ViewHalf) { continue; }
                FlappyRailPath path = r.Mover.Path;
                float u = Mathf.Clamp((x - path.StartX) / path.Step, 0f, r.Travelled.Length - 1f);
                int i = Mathf.Min((int)u, Mathf.Max(0, r.Travelled.Length - 2));
                float metres = Mathf.Lerp(r.Travelled[i], r.Travelled[Mathf.Min(i + 1, r.Travelled.Length - 1)], u - i);
                foreach (var (t, radius) in r.Wheels) { t.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Repeat(metres / radius * Mathf.Rad2Deg, 360f)); }
                if (r.Tilts.Count == 0) { continue; }
                float slope = Mathf.Atan2(path.HeightAt(x + 0.5f) - path.HeightAt(x - 0.5f), 1f) * Mathf.Rad2Deg;
                foreach (Transform t in r.Tilts) { t.rotation = Quaternion.Euler(0f, 0f, slope); }
            }
        }

        //  묶인 쪽은 가만히 있고 풀린 쪽(양쪽이 묶였으면 가운데)이 크게 물결친다.
        private void UpdateCloths(float view)
        {
            foreach (Cloth c in cloths)
            {
                if (Mathf.Abs(c.T.position.x + c.X0 - view) > ViewHalf + 10f) { continue; }
                for (int i = 0; i < c.Home.Length; i++)
                {
                    float u = (c.Home[i].x - c.X0) / c.Width, loose = c.BothEnds ? Mathf.Sin(u * Mathf.PI) : u;
                    c.Now[i].y = c.Home[i].y + Mathf.Sin(clock * 5f - c.Home[i].x * 1.7f) * WaveHeight * loose;
                }
                c.Mesh.vertices = c.Now;
            }
        }

        //  증기는 기관차보다 느리게 따라간다 — 뒤로 눕는다. 새보다 뒤에 그려 새를 가리지 않는다.
        private void UpdateSmoke(float view)
        {
            int used = 0;
            foreach (Transform chimney in chimneys)
            {
                Vector3 at = chimney.position;
                if (Mathf.Abs(at.x - view) > ViewHalf) { continue; }
                for (int i = 0; i < PuffsPerChimney; i++, used++)
                {
                    SpriteRenderer puff = Puff(used);
                    float age = Mathf.Repeat(clock / PuffSeconds + i / (float)PuffsPerChimney, 1f);
                    puff.transform.position = new Vector3(at.x - age * 3.2f, at.y + 0.1f + age * 0.9f, at.z);
                    puff.transform.localScale = Vector3.one * Mathf.Lerp(0.35f, 1.1f, age);
                    puff.color = new Color(0.93f, 0.89f, 0.86f, 0.6f * (1f - age));
                    puff.enabled = true;
                }
            }
            for (int i = used; i < puffs.Count; i++) { puffs[i].enabled = false; }
        }

        private SpriteRenderer Puff(int i)
        {
            Root();
            if (puffSprite == null)
            {
                const int size = 32;
                puffTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FlappySteam" };
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float r = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), Vector2.one * size * 0.5f) / (size * 0.5f);
                        puffTexture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - r) * 4f)));
                    }
                }
                puffTexture.Apply();
                puffSprite = Sprite.Create(puffTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            }
            while (puffs.Count <= i)
            {
                var r = new GameObject("Steam").AddComponent<SpriteRenderer>();
                r.transform.SetParent(root.transform, false);
                r.sprite = puffSprite;
                puffs.Add(r);
            }
            return puffs[i];
        }

        private Transform Root()
        {
            if (root == null) { root = new GameObject("FlappyGrandPrixFx"); }
            return root.transform;
        }

        private readonly List<SpriteRenderer> chevrons = new List<SpriteRenderer>();
        private Texture2D chevronTexture;
        private Sprite chevronSprite;

        private SpriteRenderer Chevron(int i)
        {
            Root();
            if (chevronSprite == null)
            {
                //  » 한 개(가로 1.6 m, 세로 1.6 m). 가장자리는 한두 점에 걸쳐 옅게 해 계단이 안 보인다.
                const int size = 64;
                chevronTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FlappyWindChevron" };
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float u = (x + 0.5f) / size, v = Mathf.Abs((y + 0.5f) / size * 2f - 1f);
                        float a = 0f;
                        foreach (float tip in new[] { 0.55f, 0.95f })
                        {
                            float d = Mathf.Abs(u - (tip - 0.1f - v * 0.36f));   // 꺾인 띠 한가운데까지의 가로 거리
                            a = Mathf.Max(a, Mathf.Clamp01((0.085f - d) * size / 1.5f));
                        }
                        chevronTexture.SetPixel(x, y, new Color(1f, 1f, 1f, a * Mathf.Clamp01((0.94f - v) * size / 3f)));
                    }
                }
                chevronTexture.Apply();
                chevronSprite = Sprite.Create(chevronTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size / 1.6f);
            }
            while (chevrons.Count <= i)
            {
                var r = new GameObject("WindChevron").AddComponent<SpriteRenderer>();
                r.transform.SetParent(root.transform, false);
                r.sprite = chevronSprite;
                chevrons.Add(r);
            }
            return chevrons[i];
        }

        private SpriteRenderer Line(int i)
        {
            Root();
            if (lineSprite == null)
            {
                //  양 끝이 옅어지는 가로줄 한 칸(가로 1 m).
                lineTexture = new Texture2D(16, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FlappyWindLine" };
                for (int x = 0; x < 16; x++) { lineTexture.SetPixel(x, 0, new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Sin((x + 0.5f) / 16f * Mathf.PI) * 1.6f))); }
                lineTexture.Apply();
                lineSprite = Sprite.Create(lineTexture, new Rect(0, 0, 16, 1), new Vector2(0.5f, 0.5f), 16f);
            }
            while (lines.Count <= i)
            {
                var r = new GameObject("WindLine").AddComponent<SpriteRenderer>();
                r.transform.SetParent(root.transform, false);
                r.sprite = lineSprite;
                lines.Add(r);
            }
            return lines[i];
        }

        private void Forget()
        {
            foreach (Cloth c in cloths) { Drop(c.Mesh); }
            cloths.Clear(); chimneys.Clear();
            beacons.Clear(); crowd.Clear(); spins.Clear(); drillSpins.Clear(); diggers.Clear(); wheelLooks.Clear(); windy.Clear(); runners.Clear(); wasMoving.Clear(); wasAlarmed.Clear();
            probe = null;
            searches = 0;
            nextSearchAt = 0f;
        }

        public void Dispose()
        {
            foreach (Object o in new Object[] { root, chevronSprite, chevronTexture, lineSprite, lineTexture, puffSprite, puffTexture }) { Drop(o); }
            lines.Clear();
            chevrons.Clear();
            puffs.Clear();
            Forget();
        }

        private static void Drop(Object o)
        {
            if (o == null) { return; }
            if (UnityEngine.Application.isPlaying) { Object.Destroy(o); } else { Object.DestroyImmediate(o); }
        }
    }
}
