using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 벽 허물기 경기장 장식(시안 v5): 나무 코트 바닥, 가운데 우승컵 받침, 계단식 관중석과 들썩이는 관중, 깃발 줄.
    /// 맵 23(원판)과 같은 맵 씬을 쓰므로 씬이 아니라 이 뷰가 만들고, 원판용 울타리·벽 그림은 숨긴다(콜라이더는 그대로).
    /// 내 자리 쪽(카메라 쪽)은 관중·깃발을 비워 내 탑을 가리지 않는다. 판정·위치에는 아무 영향이 없다.
    /// 관중은 둘레를 부채꼴로 나눠 묶는다 — 막판 박수(<see cref="Clap"/>)와 파도(<see cref="StartWave"/>)가 자리마다 다르게 들썩이게.
    /// </summary>
    public class BrickWallArenaDecor : IStartable, IDisposable
    {
        /// <summary>코트 바닥 높이. 맵 씬 바닥(윗면 0) 바로 위.</summary>
        public const float CourtY = 0.01f;
        /// <summary>카메라 쪽을 비우는 반각(라디안, 내 자리 방향 기준) — 시안 값 그대로.</summary>
        public const float CrowdGap = 0.55f, PoleGap = 1.3f, StringGap = 1.45f;

        /// <summary>관중 묶음 수 = 둘레를 나눈 부채꼴 수. 파도(폭 약 0.24 라디안)가 묶음 하나보다 넓게.</summary>
        private const int CrowdGroups = 30;
        private const float StandStep = 0.75f, StandRise = 0.35f, CrowdSpacing = 0.39f;
        private const int Poles = 10, PennantsPerString = 9;
        private const float PoleHeight = 3.2f, StringSag = 0.55f;
        private const float SearchEvery = 0.5f, SearchFor = 30f;

        private static readonly string[] CrowdPalette = { "#6a5a9a", "#8a4f7d", "#4f6f9a", "#9a7a4f", "#5a8a7a", "#7a5a5a", "#c06a4a", "#5a5a8a" };
        private static readonly string[] FlagColors = { "#ff4d6d", "#ffd23f", "#4cc9f0", "#90be6d", "#c77dff" };
        /// <summary>원판 판(맵 23)의 그림 — 이 판에선 코트를 가린다.</summary>
        private static readonly string[] RingDressing = { "InnerFence", "OuterWall", "ArenaLook" };

        private readonly BrickWallClientState state;
        private readonly List<Transform> groups = new List<Transform>();
        private readonly List<float> phases = new List<float>();
        private readonly List<float> angles = new List<float>();
        private readonly List<Mesh> meshes = new List<Mesh>();
        private readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        private readonly List<Renderer> hidden = new List<Renderer>();
        private readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        private GameObject root;
        private KnockbackLateUpdateDriver driver;
        private Texture2D courtTex;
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

        /// <summary>막판 박수 높이(m) — 생기 연출이 매 프레임 넣는다(<see cref="BrickWallAlive.Clap"/>).</summary>
        public float Clap { get; set; }

        /// <summary>관중 파도: 자리 <paramref name="seat"/> 쪽 관중석에서 양쪽으로 퍼지며 돈다(<see cref="BrickWallAlive.WaveLift"/>). 새 파도가 앞 파도를 갈아 끼운다.</summary>
        public void StartWave(int seat, int n, float duration, float now)
        {
            if (n <= 0) return;
            //  장식 뿌리는 내 자리 쪽을 +z로 돌려 두었다 — 자리 각도에서 내 자리 각도를 빼면 뿌리 안 각도.
            int me = facingSeat >= 0 ? facingSeat : 0;
            waveOrigin = Wrap((seat - me) * 2f * Mathf.PI / n);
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
            courtTex = BrickWallLook.CourtTexture();
            owned.Add(courtTex);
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
            float rt = BrickWallSeats.TowerRadius(Mathf.Max(1, n));
            var t = root.transform;

            BrickWallLook.MeshObject("Court", t, Own(BrickWallLook.DiscMesh(rt + 3f)), Toon("#d8c8d0", courtTex), new Vector3(0f, CourtY, 0f), Quaternion.identity, Vector3.one);
            BrickWallLook.MeshObject("Apron", t, Own(BrickWallLook.RingMesh(rt + 3f, rt + 4.1f, 72)), Toon("#2b2342"), new Vector3(0f, CourtY + 0.002f, 0f), Quaternion.identity, Vector3.one);
            BrickWallLook.MeshObject("Line", t, Own(BrickWallLook.RingMesh(rt - 0.725f, rt - 0.6f, 72)), Unlit("#5a4d85"), new Vector3(0f, CourtY + 0.004f, 0f), Quaternion.identity, Vector3.one);

            //  가운데: 우승컵 받침
            BrickWallLook.MeshObject("Mid", t, Own(BrickWallLook.CylinderMesh(0.6f, 0.75f, 0.275f, 28)), Toon("#4a3f6e"), new Vector3(0f, CourtY + 0.1375f, 0f), Quaternion.identity, Vector3.one);
            BrickWallLook.MeshObject("MidBand", t, Own(BrickWallLook.CylinderMesh(0.625f, 0.625f, 0.04f, 28)), Toon("#ff9f1c"), new Vector3(0f, CourtY + 0.28f, 0f), Quaternion.identity, Vector3.one);
            BrickWallLook.MeshObject("CupStem", t, Own(BrickWallLook.CylinderMesh(0.04f, 0.125f, 0.25f, 10)), Toon("#c9a25a"), new Vector3(0f, CourtY + 0.425f, 0f), Quaternion.identity, Vector3.one);
            BrickWallLook.MeshObject("Cup", t, Own(BrickWallLook.CylinderMesh(0.225f, 0.1f, 0.3f, 16)), Toon("#c9a25a"), new Vector3(0f, CourtY + 0.65f, 0f), Quaternion.identity, Vector3.one);

            //  관중석: 계단 네 칸
            float r0 = rt + 4.1f;
            var profile = new List<Vector2> { new Vector2(r0, 0f) };
            for (int k = 0; k < 4; k++)
            {
                profile.Add(new Vector2(r0 + k * StandStep, StandRise * (k + 1)));
                profile.Add(new Vector2(r0 + (k + 1) * StandStep, StandRise * (k + 1)));
            }
            profile.Add(new Vector2(r0 + 4 * StandStep, 0f));
            BrickWallLook.MeshObject("Stands", t, Own(BrickWallLook.LatheMesh(profile.ToArray())), Toon("#3b3157"), new Vector3(0f, CourtY, 0f), Quaternion.identity, Vector3.one);

            BuildCrowd(t, r0);
            BuildFlags(t, rt);
        }

        private void BuildCrowd(Transform t, float r0)
        {
            var bodies = new BrickWallLook.Builder[CrowdGroups];
            var heads = new BrickWallLook.Builder[CrowdGroups];
            for (int g = 0; g < CrowdGroups; g++)
            {
                bodies[g] = new BrickWallLook.Builder();
                heads[g] = new BrickWallLook.Builder();
            }
            uint seed = 977u;
            int count = 0;
            for (int k = 0; k < 4; k++)
            {
                float r = r0 + k * StandStep + StandStep * 0.5f;
                int cnt = Mathf.FloorToInt(Mathf.PI * 2f * r / CrowdSpacing);
                for (int i = 0; i < cnt; i++)
                {
                    float a = i / (float)cnt * Mathf.PI * 2f + k * 0.2f;
                    if (Mathf.Abs(Wrap(a)) < CrowdGap) continue;
                    float scale = 0.85f + Rand(ref seed) * 0.3f;
                    int g = SectorOf(Wrap(a));
                    BrickWallLook.AddSpectator(bodies[g], heads[g], new Vector3(Mathf.Sin(a) * r, CourtY + StandRise * (k + 1), Mathf.Cos(a) * r), scale);
                    count++;
                }
            }
            CrowdCount = count;
            for (int g = 0; g < CrowdGroups; g++)
            {
                if (bodies[g].Count == 0) continue;
                var group = CardRushDraw.Node("Crowd" + g, t).transform;
                groups.Add(group);
                phases.Add(Rand(ref seed) * Mathf.PI * 2f);
                angles.Add(-Mathf.PI + (g + 0.5f) * 2f * Mathf.PI / CrowdGroups);
                BrickWallLook.MeshObject("Bodies", group, Own(bodies[g].Build("BrickWall_CrowdBodies")), Toon(CrowdPalette[g % CrowdPalette.Length], null, false), Vector3.zero, Quaternion.identity, Vector3.one);
                var skin = BrickWallLook.Hex("#e8d5c4") * (0.75f + 0.25f * (g % 4) / 3f);
                skin.a = 1f;
                BrickWallLook.MeshObject("Heads", group, Own(heads[g].Build("BrickWall_CrowdHeads")), Toon("#" + ColorUtility.ToHtmlStringRGB(skin), null, false), Vector3.zero, Quaternion.identity, Vector3.one);
            }
        }

        /// <summary>뿌리 안 각도(-π~π) → 부채꼴 번호.</summary>
        private static int SectorOf(float a) => Mathf.Clamp(Mathf.FloorToInt((a + Mathf.PI) / (2f * Mathf.PI) * CrowdGroups), 0, CrowdGroups - 1);

        private void BuildFlags(Transform t, float rt)
        {
            float pr = rt + 3.8f;
            var pole = Own(BrickWallLook.CylinderMesh(0.03f, 0.04f, PoleHeight, 6));
            var pennants = new BrickWallLook.Builder[FlagColors.Length];
            for (int c = 0; c < pennants.Length; c++) pennants[c] = new BrickWallLook.Builder();
            for (int i = 0; i < Poles; i++)
            {
                float a0 = i / (float)Poles * Mathf.PI * 2f + 0.31f, a1 = (i + 1) / (float)Poles * Mathf.PI * 2f + 0.31f;
                if (Mathf.Abs(Wrap(a0)) > PoleGap)
                {
                    BrickWallLook.MeshObject("Pole", t, pole, Toon("#8d82b5"), new Vector3(Mathf.Sin(a0) * pr, CourtY + PoleHeight * 0.5f, Mathf.Cos(a0) * pr), Quaternion.identity, Vector3.one);
                }
                if (Mathf.Abs(Wrap((a0 + a1) * 0.5f)) < StringGap) continue;
                var p0 = new Vector3(Mathf.Sin(a0) * pr, CourtY + PoleHeight, Mathf.Cos(a0) * pr);
                var p1 = new Vector3(Mathf.Sin(a1) * pr, CourtY + PoleHeight, Mathf.Cos(a1) * pr);
                for (int f = 1; f <= PennantsPerString; f++)
                {
                    float k = f / (PennantsPerString + 1f);
                    var at = Vector3.Lerp(p0, p1, k) + Vector3.down * (Mathf.Sin(k * Mathf.PI) * StringSag);
                    BrickWallLook.AddPennant(pennants[(i + f) % FlagColors.Length], at, p1 - p0);
                }
            }
            for (int c = 0; c < pennants.Length; c++)
            {
                if (pennants[c].Count == 0) continue;
                BrickWallLook.MeshObject("Pennants", t, Own(pennants[c].Build("BrickWall_Pennants")), Unlit(FlagColors[c]), Vector3.zero, Quaternion.identity, Vector3.one);
            }
        }

        private void Animate(float now, float dt)
        {
            excite = Mathf.Max(0f, excite - dt * 0.6f);
            float ex = Mathf.Min(1f, excite);
            for (int g = 0; g < groups.Count; g++)
            {
                float ph = phases[g];
                float jump = 0.02f * Mathf.Sin(now * 3f + ph) + ex * 0.15f * Mathf.Abs(Mathf.Sin(now * 11f + ph)) + LiftOf(g, now);
                groups[g].localPosition = new Vector3(0f, jump, 0f);
            }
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

        private Material Toon(string hex, Texture2D map = null, bool outline = true)
        {
            string key = "t" + hex + (map != null ? map.name : "") + outline;
            if (materials.TryGetValue(key, out var m)) return m;
            m = BrickWallLook.Toon("BrickWall_Arena" + hex, BrickWallLook.Hex(hex), map);
            //  멀리 있는 관중은 윤곽선 없이 실루엣으로.
            if (!outline && m.HasProperty("_OutlineWidth")) m.SetFloat("_OutlineWidth", 0f);
            materials[key] = m;
            return m;
        }

        private Material Unlit(string hex)
        {
            string key = "u" + hex;
            if (materials.TryGetValue(key, out var m)) return m;
            m = BrickWallLook.Unlit("BrickWall_Arena" + hex, BrickWallLook.Hex(hex));
            materials[key] = m;
            return m;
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
            foreach (var o in owned) BrickWallLook.Kill(o);
            owned.Clear();
        }
    }
}
