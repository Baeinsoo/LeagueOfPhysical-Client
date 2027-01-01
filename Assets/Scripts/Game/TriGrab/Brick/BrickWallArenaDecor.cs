using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 장독 와장창 경기장 장식: 장소(<see cref="BrickStagePlace"/>)와 들썩이는 관중.
    /// 맵 23(원판)과 같은 맵 씬을 쓰므로 씬이 아니라 이 뷰가 만들고, 원판용 바닥·울타리·벽 그림은 숨긴다(콜라이더는 그대로).
    /// 내 자리 쪽(카메라 쪽)은 비워 내 탑을 가리지 않는다. 판정·위치에는 아무 영향이 없다.
    /// 관중은 둘레를 부채꼴로 나눠 묶는다 — 막판 박수(<see cref="Clap"/>)와 파도(<see cref="StartWave"/>)가 자리마다 다르게 들썩이게.
    /// 부채꼴 안에서도 이웃끼리 다른 박자로 들썩인다(두 패로 나눔).
    /// </summary>
    public class BrickWallArenaDecor : IStartable, IDisposable
    {
        /// <summary>코트 바닥 높이. 맵 씬 바닥(윗면 0) 바로 위.</summary>
        public const float CourtY = 0.01f;

        /// <summary>관중 묶음 수 = 둘레를 나눈 부채꼴 수. 파도(폭 약 0.24 라디안)가 묶음 하나보다 넓게.</summary>
        private const int CrowdGroups = 30;
        private const float CrowdSpacing = 0.39f, CrowdGap = BrickStagePlace.CameraGap + 0.04f;
        private const float SearchEvery = 0.5f, SearchFor = 30f;

        private static readonly string[] CrowdPalette = { "#6a5a9a", "#8a4f7d", "#4f6f9a", "#9a7a4f", "#5a8a7a", "#7a5a5a", "#c06a4a", "#5a5a8a" };
        /// <summary>원판 판(맵 23)의 그림 — 이 판에선 경기장을 가린다.</summary>
        private static readonly string[] RingDressing = { "Floor", "FloorRim", "InnerFence", "OuterWall", "ArenaLook" };

        private readonly BrickWallClientState state;
        private readonly List<Transform> groups = new List<Transform>();
        private readonly List<Transform> beats = new List<Transform>();
        private readonly List<float> beatPhases = new List<float>();
        private readonly List<float> phases = new List<float>();
        private readonly List<float> angles = new List<float>();
        private readonly List<Mesh> meshes = new List<Mesh>();
        private readonly BrickStagePlace place = new BrickStagePlace();
        private readonly List<Renderer> hidden = new List<Renderer>();
        private readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        private GameObject root;
        private KnockbackLateUpdateDriver driver;
        private int builtFor = -1, facingSeat = -1;
        private float excite, nextSearch, startTime;
        private bool dressingDone;
        private float waveStart = -100f, waveOrigin, waveDuration;

        public BrickWallArenaDecor(BrickWallClientState state)
        {
            this.state = state;
        }

        /// <summary>장식 전체의 뿌리(시험용).</summary>
        public GameObject Root => root;

        /// <summary>관중 수(시험용).</summary>
        public int CrowdCount { get; private set; }

        /// <summary>관중을 들썩이게 한다(완주 등). 시간이 지나면 가라앉는다.</summary>
        public void Cheer(float amount) => excite = Mathf.Min(1.5f, excite + amount);

        /// <summary>들썩임을 적어도 이만큼으로(막판 심장 박자 0.55, 남이 막판 0.3, 판 끝 1.5 — 시안).</summary>
        public void CheerAtLeast(float amount) => excite = Mathf.Max(excite, Mathf.Min(1.5f, amount));

        /// <summary>끝 카메라가 자리 <paramref name="seat"/>의 탑을 볼 때 그 앞을 막는 것을 거둔다.</summary>
        public void ClearViewOf(int seat, int n)
        {
            if (n > 0) place.ClearViewOf(AngleOf(seat, n));
        }

        //  장식 뿌리는 내 자리 쪽을 +z로 돌려 두었다 — 자리 각도에서 내 자리 각도를 빼면 뿌리 안 각도.
        private float AngleOf(int seat, int n) => Wrap((seat - Mathf.Max(0, facingSeat)) * 2f * Mathf.PI / n);

        /// <summary>막판 박수 높이(m) — 생기 연출이 매 프레임 넣는다(<see cref="BrickWallAlive.Clap"/>).</summary>
        public float Clap { get; set; }

        /// <summary>관중 파도: 자리 <paramref name="seat"/> 쪽 관중석에서 양쪽으로 퍼지며 돈다(<see cref="BrickWallAlive.WaveLift"/>). 새 파도가 앞 파도를 갈아 끼운다.</summary>
        public void StartWave(int seat, int n, float duration, float now)
        {
            if (n <= 0) return;
            waveOrigin = AngleOf(seat, n);
            waveStart = now;
            waveDuration = duration;
        }

        /// <summary>묶음 <paramref name="g"/>(부채꼴)의 지금 들썩 높이(m, 시험용 — 쉼 들썩·환호 빼고 박수·파도만).</summary>
        public float LiftOf(int g, float now)
            => g < 0 || g >= angles.Count ? 0f : Clap + BrickWallAlive.WaveLift(angles[g], waveOrigin, now - waveStart, waveDuration);

        /// <summary>관중 묶음 수(시험용).</summary>
        public int GroupCount => groups.Count;

        /// <summary>묶음의 가운데 각도(장식 뿌리 안, 시험용).</summary>
        public float GroupAngle(int g) => angles[g];

        public void Start()
        {
            root = new GameObject("BrickWallArena");
            startTime = Time.time;
            driver = KnockbackLateUpdateDriver.Create("BrickWallArenaDriver", Refresh);
        }

        /// <summary>한 프레임(LateUpdate가 부른다 — 시험에서도 직접 부른다).</summary>
        public void Refresh()
        {
            if (root == null || state.Match == null) return;
            int n = state.Match.Players.Count;
            int seat = state.Me != null ? state.Me.Seat : 0;
            bool rebuilt = n != builtFor;
            if (rebuilt) Build(n);
            if (rebuilt || seat != facingSeat)
            {
                facingSeat = seat;
                //  장식의 +z를 내 자리 쪽으로 — 비워 둔 부채꼴이 늘 카메라 쪽에 온다.
                root.transform.rotation = Quaternion.LookRotation(BrickWallLayout.RadialOf(seat, Mathf.Max(1, n)), Vector3.up);
            }
            Animate(Time.time, Time.deltaTime);
            if (!dressingDone && Time.time >= nextSearch) HideRingDressing();
        }

        private void Build(int n)
        {
            Clear();
            builtFor = n;
            place.Build(root.transform, n);
            BuildCrowd(root.transform, BrickWallSeats.TowerRadius(Mathf.Max(1, n)) + BrickStagePlace.StandStart);
        }

        private void BuildCrowd(Transform t, float r0)
        {
            //  부채꼴마다 두 패(이웃끼리 다른 패) — 패마다 들썩 박자가 다르다.
            var people = new BrickWallLook.Builder[CrowdGroups * 2];
            for (int i = 0; i < people.Length; i++) people[i] = new BrickWallLook.Builder();
            uint seed = 977u;
            int count = 0;
            for (int k = 0; k < BrickStagePlace.StandRows; k++)
            {
                float r = r0 + (k + 0.5f) * BrickStagePlace.StandStep;
                int cnt = Mathf.FloorToInt(Mathf.PI * 2f * r / CrowdSpacing);
                for (int i = 0; i < cnt; i++)
                {
                    float a = i / (float)cnt * Mathf.PI * 2f + k * 0.2f;
                    if (Mathf.Abs(Wrap(a)) < CrowdGap || Mathf.Abs(Wrap(a - BrickStagePlace.GateAngle)) < BrickStagePlace.GateHalfAngle) continue;
                    float scale = 0.85f + Rand(ref seed) * 0.3f;
                    float roll = Rand(ref seed);
                    var pose = roll < 0.55f ? BrickWallLook.CheerPose.ArmsDown : roll < 0.85f ? BrickWallLook.CheerPose.ArmsUp : BrickWallLook.CheerPose.OneUp;
                    float propRoll = Rand(ref seed);
                    var prop = pose == BrickWallLook.CheerPose.ArmsUp && propRoll < 0.22f ? BrickWallLook.CheerProp.Placard
                        : pose != BrickWallLook.CheerPose.ArmsDown && propRoll < 0.5f ? BrickWallLook.CheerProp.Stick
                        : BrickWallLook.CheerProp.None;
                    var at = new Vector3(Mathf.Sin(a) * r, BrickStagePlace.RowHeight(k), Mathf.Cos(a) * r);
                    int g = SectorOf(Wrap(a));
                    BrickWallLook.AddSpectator(people[g * 2 + (i + k) % 2], at, -at, scale, pose, prop);
                    count++;
                }
            }
            CrowdCount = count;
            for (int g = 0; g < CrowdGroups; g++)
            {
                if (people[g * 2].Count == 0 && people[g * 2 + 1].Count == 0) continue;
                var group = CardRushDraw.Node("Crowd" + g, t).transform;
                groups.Add(group);
                phases.Add(Rand(ref seed) * Mathf.PI * 2f);
                angles.Add(-Mathf.PI + (g + 0.5f) * 2f * Mathf.PI / CrowdGroups);
                var mat = CrowdMaterial(g);
                for (int h = 0; h < 2; h++)
                {
                    if (people[g * 2 + h].Count == 0) continue;
                    var beat = CardRushDraw.Node("Beat" + h, group).transform;
                    beats.Add(beat);
                    beatPhases.Add(Rand(ref seed) * Mathf.PI * 2f + h * 2.2f);
                    BrickWallLook.MeshObject("People", beat, Own(people[g * 2 + h].Build("BrickWall_Crowd")), mat, Vector3.zero, Quaternion.identity, Vector3.one);
                }
            }
        }

        private static readonly string[] PlacardColors = { "#fff4d6", "#ffd6e0", "#d6f0ff", "#e6ffd6" };
        private static readonly string[] StickColors = { "#fff07a", "#7df9ff", "#ff8ad8", "#b6ff7a" };

        //  부채꼴 하나의 관중 재질: 정점 영역으로 옷·피부·머리카락·플래카드·응원봉 색을 고른다. 멀어서 윤곽선은 그리지 않는다.
        private Material CrowdMaterial(int g)
        {
            if (materials.TryGetValue("crowd" + g, out var cached)) return cached;
            var m = BrickWallLook.Toon("BrickWall_Crowd" + g, Color.white);
            m.SetShaderPassEnabled("SRPDefaultUnlit", false);
            if (m.HasProperty("_UseRegions")) m.SetFloat("_UseRegions", 1f);
            var top = BrickWallLook.Hex(CrowdPalette[g % CrowdPalette.Length]);
            var skin = BrickWallLook.Hex("#e8d5c4") * (0.75f + 0.25f * (g % 4) / 3f);
            skin.a = 1f;
            var hair = BrickWallLook.Hex(g % 3 == 0 ? "#4a3428" : g % 3 == 1 ? "#2a2030" : "#6a4a2a");
            SetColor(m, "_TopColor", top);
            SetColor(m, "_SleeveColor", top * 0.85f);
            SetColor(m, "_SkinColor", skin);
            SetColor(m, "_HairColor", hair);
            SetColor(m, "_BottomColor", BrickWallLook.Hex(PlacardColors[g % PlacardColors.Length]));
            SetColor(m, "_ShoeColor", BrickWallLook.Hex(StickColors[(g * 3) % StickColors.Length]));
            materials["crowd" + g] = m;
            return m;
        }

        private static void SetColor(Material m, string prop, Color c)
        {
            c.a = 1f;
            if (m.HasProperty(prop)) m.SetColor(prop, c);
        }

        /// <summary>뿌리 안 각도(-π~π) → 부채꼴 번호.</summary>
        private static int SectorOf(float a) => Mathf.Clamp(Mathf.FloorToInt((a + Mathf.PI) / (2f * Mathf.PI) * CrowdGroups), 0, CrowdGroups - 1);

        private void Animate(float now, float dt)
        {
            excite = Mathf.Max(0f, excite - dt * 0.6f);
            float ex = Mathf.Min(1f, excite);
            //  박수·파도는 부채꼴째, 쉼 들썩·환호는 패마다 다른 박자로.
            for (int g = 0; g < groups.Count; g++) groups[g].localPosition = new Vector3(0f, LiftOf(g, now), 0f);
            for (int b = 0; b < beats.Count; b++)
            {
                float ph = beatPhases[b];
                float rate = 1f + 0.18f * Mathf.Sin(ph * 3.1f);
                float jump = 0.02f * Mathf.Sin(now * 3f * rate + ph) + ex * 0.15f * Mathf.Abs(Mathf.Sin(now * 11f * rate + ph));
                beats[b].localPosition = new Vector3(0f, jump, 0f);
            }
            place.Animate(now);
        }

        //  원판 판의 울타리·벽은 그림만 끈다(콜라이더는 건드리지 않는다). 맵 씬이 늦게 열릴 수 있어 찾을 때까지 가끔 본다.
        private void HideRingDressing()
        {
            nextSearch = Time.time + SearchEvery;
            if (Time.time - startTime > SearchFor) dressingDone = true;
            for (int s = 0; s < SceneManager.sceneCount; s++)
            {
                var scene = SceneManager.GetSceneAt(s);
                if (!scene.isLoaded) continue;
                foreach (var go in scene.GetRootGameObjects())
                {
                    if (Array.IndexOf(RingDressing, go.name) < 0) continue;
                    foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                    {
                        if (!r.enabled) continue;
                        r.enabled = false;
                        hidden.Add(r);
                        dressingDone = true;
                    }
                }
            }
        }

        private Mesh Own(Mesh mesh)
        {
            meshes.Add(mesh);
            return mesh;
        }

        private void Clear()
        {
            if (root != null)
            {
                for (int i = root.transform.childCount - 1; i >= 0; i--) BrickWallLook.Kill(root.transform.GetChild(i).gameObject);
            }
            foreach (var m in meshes) BrickWallLook.Kill(m);
            meshes.Clear();
            groups.Clear();
            beats.Clear();
            beatPhases.Clear();
            phases.Clear();
            angles.Clear();
            CrowdCount = 0;
        }

        private static float Wrap(float a) => Mathf.Atan2(Mathf.Sin(a), Mathf.Cos(a));

        private static float Rand(ref uint s)
        {
            s = s * 1664525u + 1013904223u;
            return ((s >> 8) & 0xFFFF) / 65536f;
        }

        public void Dispose()
        {
            foreach (var r in hidden)
            {
                if (r != null) r.enabled = true;
            }
            hidden.Clear();
            Clear();
            if (driver != null) BrickWallLook.Kill(driver.gameObject);
            if (root != null) BrickWallLook.Kill(root);
            foreach (var m in materials.Values) BrickWallLook.Kill(m);
            materials.Clear();
            place.Dispose();
        }
    }
}
