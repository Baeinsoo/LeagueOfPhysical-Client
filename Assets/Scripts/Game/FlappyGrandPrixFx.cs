using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;
using Object = UnityEngine.Object;

namespace LOP
{
    /// <summary>
    /// 광산 그랑프리의 살아 있는 그림: 굴착기가 덮치기 직전의 빨간 등·우르르·바퀴 떨림, 틈에 서서 다음에 갈 쪽을 알려 주는 화살표, 덮친 순간의 쿵(흔들림·먼지), 승강기·낙석의 경고등,
    /// 열차 꼬리의 바람 줄, 도는 도르래, 들썩이는 관중.
    ///
    /// <para><b>그림·소리만이다.</b> 박자는 시뮬과 같은 식을 내 예측 틱으로 읽는다 — 판정이 그 틱으로 서 있으므로 등이 꺼지는 순간이 곧 움직이는 순간이다.
    /// 맵 그림과의 약속은 이름 앞머리 셋뿐이다(굽기 <c>FlappyGrandPrixDressing</c>). 그런 이름이 없는 맵에서는 아무 일도 하지 않는다.</para>
    /// </summary>
    public class FlappyGrandPrixFx : ITickable, IDisposable
    {
        /// <summary>"Crowd_…" 관중 한 명 · "Beacon_…" 경고등 · "Spin_이름_±도/초_번호" 제자리에서 도는 장식.</summary>
        public const string CrowdPrefix = "Crowd_", BeaconPrefix = "Beacon_", SpinPrefix = "Spin_";
        /// <summary>움직이기 몇 초 전부터 등이 깜박이나. 굴착기가 멈칫하는 시간(0.9초)의 뒤쪽 절반이다.</summary>
        internal const float AlarmSeconds = 0.45f;
        private const float ViewHalf = 26f;          // 화면 밖(카메라에서 이보다 먼 것)은 건너뛴다
        private const float SlamRange = 17f;         // 이 안에서 덮쳐야 흔들리고 소리가 난다
        private const float SlamTrauma = 0.5f;
        private const float BlinkHz = 7f, CrowdHz = 1.6f, CrowdHop = 0.16f;
        private const int WindLines = 12;
        /// <summary>움직이기 직전 바퀴 그림이 좌우로 떠는 폭(m, 한쪽). 판정은 안 떨므로 눈에 띌 만큼만 — 크면 안 닿았는데 맞은 것처럼 보인다.</summary>
        internal const float ShakeAmplitude = 0.08f;
        private const float ShakeHz = 14f;
        private const int ArrowCount = 3;
        /// <summary>화살표가 한 칸 켜지는 간격. 세 칸이 굴착기가 멈칫하는 0.9초를 똑같이 나눈다.</summary>
        private const float ArrowStepSeconds = 0.3f;
        private const float ArrowSpacing = 0.95f, ArrowZ = 1f;   // 새보다 뒤
        private static readonly Color DustColor = new Color(0.86f, 0.72f, 0.55f, 0.9f), BeaconOff = new Color(0.48f, 0.16f, 0.19f), BeaconOn = new Color(1.6f, 0.28f, 0.24f);
        private static readonly Color ArrowOff = new Color(1f, 1f, 1f, 0.28f), ArrowOn = new Color(1f, 0.85f, 0.2f, 1f), ArrowGo = new Color(1f, 0.32f, 0.22f, 1f);
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        private readonly Func<long> currentTick;
        private readonly Func<double> secondsPerTick;
        private readonly Func<float?> viewX;
        private readonly Action<float> addTrauma;
        private readonly Action<Vector3> dust;
        private readonly IFlappyAudio audio;
        private readonly Func<bool> mapArrived;

        private sealed class Beacon { public MeshRenderer Renderer; public int Slot; public FlappyCycleMover Mover; public FlappyRockfall Rockfall; public bool? Lit; }
        private readonly List<Beacon> beacons = new List<Beacon>();
        private readonly List<(Transform t, Vector3 home, float beat)> crowd = new List<(Transform, Vector3, float)>();
        private readonly List<(Transform t, float speed)> spins = new List<(Transform, float)>();
        private readonly List<FlappyCycleMover> diggers = new List<FlappyCycleMover>();
        private sealed class Gap { public FlappyCycleMover Mover; public Transform Main; public Vector3 FromMain; public SpriteRenderer[] Arrows; public readonly List<(Transform t, Vector3 home)> Drawn = new List<(Transform, Vector3)>(); }
        private readonly List<Gap> gaps = new List<Gap>();
        private readonly List<SpriteRenderer> arrows = new List<SpriteRenderer>();
        private readonly List<FlappyPathMover> windy = new List<FlappyPathMover>();
        private readonly Dictionary<FlappyCycleMover, bool> wasMoving = new Dictionary<FlappyCycleMover, bool>(), wasAlarmed = new Dictionary<FlappyCycleMover, bool>();
        private readonly List<SpriteRenderer> lines = new List<SpriteRenderer>();
        private MaterialPropertyBlock block;
        private GameObject root;
        private Texture2D lineTexture, arrowTexture;
        private Sprite lineSprite, arrowSprite;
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
        internal IReadOnlyList<SpriteRenderer> Arrows => arrows;
        internal int LitArrows { get { int n = 0; foreach (var a in arrows) { if (a.enabled && a.color != ArrowOff) { n++; } } return n; } }
        internal int VisibleWindLines { get { int n = 0; foreach (var l in lines) { if (l.enabled) { n++; } } return n; } }

        /// <summary>
        /// 박자 안의 이 순간: 지금 움직이는 중인가, 아니면 다음 움직임까지 몇 초 남았나. 표가 끝난 뒤(또는 첫 점 앞)는 다음 바퀴의 첫 움직임까지 센다.
        /// 움직임이 없는 표면 남은 시간은 무한대.
        /// </summary>
        internal static bool MovingAt(Vector2[] keys, float period, double s, out float untilMove) => MovingAt(keys, period, s, out untilMove, out _);

        /// <param name="direction">지금(멈춰 있으면 다음에) 움직이는 쪽: 1 위, −1 아래, 움직임이 없으면 0.</param>
        internal static bool MovingAt(Vector2[] keys, float period, double s, out float untilMove, out int direction)
        {
            untilMove = float.PositiveInfinity;
            direction = 0;
            for (int lap = 0; lap < 2; lap++)
            {
                for (int i = 1; i < keys.Length; i++)
                {
                    if (Mathf.Approximately(keys[i].y, keys[i - 1].y)) { continue; }
                    float from = keys[i - 1].x + lap * period, to = keys[i].x + lap * period;
                    direction = keys[i].y > keys[i - 1].y ? 1 : -1;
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
            UpdateGaps(view.Value, tick, (float)spt);
            UpdateWind(view.Value);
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
                if (beacons.Count > 0 && m.Wheels.Length > 0) { diggers.Add(m); AddGap(m); }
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
            else if (t.name.StartsWith(SpinPrefix, StringComparison.Ordinal))
            {
                string[] parts = t.name.Split('_');
                if (parts.Length > 2 && float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float speed))
                {
                    spins.Add((t, speed));
                    probe = t;
                }
            }
            else if (t.name.StartsWith(BeaconPrefix, StringComparison.Ordinal) && t.TryGetComponent(out MeshRenderer r))
            {
                int slot = Array.FindIndex(r.sharedMaterials, m => m != null && m.name == "Beacon");
                if (slot < 0) { return; }
                beacons.Add(new Beacon { Renderer = r, Slot = slot, Mover = t.GetComponentInParent<FlappyCycleMover>(), Rockfall = t.GetComponentInParent<FlappyRockfall>() });
                probe = t;
            }
        }

        private void UpdateBeacons(float view, long tick, float spt)
        {
            bool blink = Mathf.Repeat(clock * BlinkHz, 1f) < 0.55f;
            foreach (Beacon b in beacons)
            {
                if (Mathf.Abs(b.Renderer.transform.position.x - view) > ViewHalf) { continue; }
                bool on;
                if (b.Rockfall != null)
                {
                    FlappyRockfall r = b.Rockfall;
                    on = blink && FlappyRockfallWarnFx.WarnLevel(r.Period, r.Speed, r.Drop, r.Phase, tick, spt, FlappyRockfallWarnFx.WarnSeconds) > 0f;
                }
                else
                {
                    on = b.Mover != null && (Moving(b.Mover, tick, spt, out float until) || (until <= AlarmSeconds && blink));
                }
                if (b.Lit == on) { continue; }
                b.Lit = on;
                block ??= new MaterialPropertyBlock();
                block.SetColor(BaseColor, on ? BeaconOn : BeaconOff);
                b.Renderer.SetPropertyBlock(block, b.Slot);
            }
        }

        private void UpdateDiggers(float view, long tick, float spt)
        {
            foreach (FlappyCycleMover m in diggers)
            {
                float x = m.Wheels[0].position.x;
                bool moving = Moving(m, tick, spt, out float until), alarmed = moving == false && until <= AlarmSeconds;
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

        //  틈은 큰 바퀴(첫째)와 그 바로 맞은편 바퀴의 끝과 끝 사이다. 맵에 따로 적지 않고 판정 공에서 잰다.
        private void AddGap(FlappyCycleMover m)
        {
            Transform main = m.Wheels[0], facing = null;
            for (int i = 1; i < m.Wheels.Length; i++)
            {
                if (facing == null || Mathf.Abs(m.Wheels[i].position.x - main.position.x) < Mathf.Abs(facing.position.x - main.position.x)) { facing = m.Wheels[i]; }
            }
            if (facing == null) { return; }
            float toward = Mathf.Sign(facing.position.y - main.position.y);
            float middle = (main.position.y + toward * Reach(main) + facing.position.y - toward * Reach(facing)) * 0.5f;
            var gap = new Gap { Mover = m, Main = main, FromMain = new Vector3(0f, middle - main.position.y, ArrowZ - main.position.z), Arrows = new SpriteRenderer[ArrowCount] };
            for (int i = 0; i < ArrowCount; i++) { arrows.Add(gap.Arrows[i] = Arrow()); }
            foreach (Transform wheel in m.Wheels)
            {
                foreach (MeshRenderer r in wheel.GetComponentsInChildren<MeshRenderer>())
                {
                    if (r.GetComponentInChildren<Collider>() == null) { gap.Drawn.Add((r.transform, r.transform.localPosition)); }
                }
            }
            gaps.Add(gap);
        }

        private static float Reach(Transform wheel)
        {
            float reach = 0f;
            foreach (SphereCollider c in wheel.GetComponentsInChildren<SphereCollider>())
            {
                reach = Mathf.Max(reach, Vector3.Distance(wheel.position, c.transform.TransformPoint(c.center)) + c.radius * Mathf.Abs(c.transform.lossyScale.x));
            }
            return reach;
        }

        private void UpdateGaps(float view, long tick, float spt)
        {
            foreach (Gap g in gaps)
            {
                bool seen = Mathf.Abs(g.Main.position.x - view) <= ViewHalf;
                bool moving = Moving(g.Mover, tick, spt, out float until, out int direction);
                int lit = moving ? ArrowCount : Mathf.Clamp(ArrowCount - Mathf.CeilToInt(until / ArrowStepSeconds - 0.001f), 0, ArrowCount);
                for (int i = 0; i < ArrowCount; i++)
                {
                    SpriteRenderer a = g.Arrows[i];
                    a.enabled = seen && direction != 0;
                    if (a.enabled == false) { continue; }
                    //  첫 칸이 꼬리, 끝 칸이 머리 — 가는 쪽으로 차오른다.
                    a.transform.SetPositionAndRotation(g.Main.position + g.FromMain + Vector3.up * (direction * (i - (ArrowCount - 1) * 0.5f) * ArrowSpacing), Quaternion.Euler(0f, 0f, direction > 0 ? 0f : 180f));
                    a.color = i >= lit ? ArrowOff : moving ? ArrowGo : ArrowOn;
                }

                float strength = seen && moving == false && until <= AlarmSeconds ? 1f - 0.5f * until / AlarmSeconds : 0f;
                Vector3 shake = Vector3.right * (Mathf.Sin(clock * ShakeHz * 2f * Mathf.PI) * ShakeAmplitude * strength);
                foreach (var (t, home) in g.Drawn) { t.localPosition = home + t.parent.InverseTransformVector(shake); }
            }
        }

        private static bool Moving(FlappyCycleMover m, long tick, float spt, out float until)
            => MovingAt(m.Keys, m.Period, FlappyCycleCurve.SecondsInCycle(m.Period, m.PhaseSeconds, tick, spt), out until);

        private static bool Moving(FlappyCycleMover m, long tick, float spt, out float until, out int direction)
            => MovingAt(m.Keys, m.Period, FlappyCycleCurve.SecondsInCycle(m.Period, m.PhaseSeconds, tick, spt), out until, out direction);

        //  바람 줄은 판정과 같은 띠(FlappyTailWind)에만 그린다 — 줄이 보이는 곳이 곧 빨라지는 곳이다.
        private void UpdateWind(float view)
        {
            int used = 0;
            foreach (FlappyPathMover m in windy)
            {
                float rear = m.transform.position.x - m.RearOffset;
                if (rear < m.WindFromX || rear > m.WindToX || Mathf.Abs(rear - view) > ViewHalf + FlappyTailWind.Length) { continue; }
                for (int i = 0; i < WindLines; i++, used++)
                {
                    SpriteRenderer line = Line(used);
                    float behind = Mathf.Repeat(i * 0.77f + clock * 7f + i * i * 0.13f, FlappyTailWind.Length);
                    float x = rear - behind;
                    FlappyTailWind.Band(behind, out float low, out float high);
                    float above = Mathf.Lerp(low + 0.25f, high - 0.25f, i * 0.618f % 1f);
                    float slope = Mathf.Atan2(m.Path.HeightAt(x + 0.5f) - m.Path.HeightAt(x - 0.5f), 1f) * Mathf.Rad2Deg;
                    line.transform.SetPositionAndRotation(new Vector3(x, m.Path.HeightAt(x) + above, 0.4f), Quaternion.Euler(0f, 0f, slope));
                    line.transform.localScale = new Vector3(1.5f, 0.075f, 1f);
                    float fade = Mathf.Min(1f, behind / 0.8f);
                    line.color = new Color(1f, 1f, 1f, 0.85f * fade * FlappyTailWind.Strength(Mathf.Max(0.01f, behind), above));
                    line.enabled = true;
                }
            }
            for (int i = used; i < lines.Count; i++) { lines[i].enabled = false; }
        }

        private SpriteRenderer Line(int i)
        {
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
                r.transform.SetParent(Root(), false);
                r.sprite = lineSprite;
                lines.Add(r);
            }
            return lines[i];
        }

        private Transform Root()
        {
            if (root == null) { root = new GameObject("FlappyGrandPrixFx"); }
            return root.transform;
        }

        //  위를 보는 꺾쇠(∧) 하나, 가로 2 m. 어두운 테두리를 둘러 밝은 등불 앞에서도 읽힌다.
        private SpriteRenderer Arrow()
        {
            if (arrowSprite == null)
            {
                const int w = 128, h = 80;
                arrowTexture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "FlappyGapArrow" };
                var edge = new Color(0.10f, 0.07f, 0.16f);
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        float side = Mathf.Abs(x + 0.5f - w * 0.5f);
                        float off = Mathf.Abs(y + 0.5f - (54f - side * 0.55f)) * 0.876f;   // 꺾쇠 한가운데 선까지의 거리(px)
                        float end = side - 46f;
                        float outside = Mathf.Max(off - 9f, end);
                        Color c = Color.Lerp(Color.white, edge, Mathf.Clamp01(outside + 0.5f));
                        c.a = Mathf.Clamp01(6.5f - outside);
                        arrowTexture.SetPixel(x, y, c);
                    }
                }
                arrowTexture.Apply();
                arrowSprite = Sprite.Create(arrowTexture, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 64f);
            }
            var r = new GameObject("GapArrow").AddComponent<SpriteRenderer>();
            r.transform.SetParent(Root(), false);
            r.sprite = arrowSprite;
            r.enabled = false;   // 자리를 잡기 전엔 안 보인다
            return r;
        }

        private void Forget()
        {
            foreach (SpriteRenderer a in arrows) { if (a != null) { Remove(a.gameObject); } }
            arrows.Clear(); gaps.Clear();
            beacons.Clear(); crowd.Clear(); spins.Clear(); diggers.Clear(); windy.Clear(); wasMoving.Clear(); wasAlarmed.Clear();
            probe = null;
            searches = 0;
            nextSearchAt = 0f;
        }

        public void Dispose()
        {
            foreach (Object o in new Object[] { root, lineSprite, lineTexture, arrowSprite, arrowTexture }) { if (o != null) { Remove(o); } }
            lines.Clear();
            Forget();
        }

        private static void Remove(Object o)
        {
            if (UnityEngine.Application.isPlaying) { Object.Destroy(o); } else { Object.DestroyImmediate(o); }
        }
    }
}
