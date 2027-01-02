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

        private const float SearchEvery = 0.5f, SearchFor = 30f;

        /// <summary>원판 판(맵 23)의 그림 — 이 판에선 경기장을 가린다.</summary>
        private static readonly string[] RingDressing = { "Floor", "FloorRim", "InnerFence", "OuterWall", "ArenaLook" };

        private readonly BrickWallClientState state;
        private readonly BrickStageCrowd crowd = new BrickStageCrowd();
        private readonly BrickStagePlace place = new BrickStagePlace();
        private readonly List<Renderer> hidden = new List<Renderer>();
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
        public int CrowdCount => crowd.Count;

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

        /// <summary>경기장 조명을 자리 <paramref name="seat"/>의 탑으로 모은다.</summary>
        public void LightUp(int seat, int n, float seconds, float now)
        {
            if (n <= 0) return;
            float a = AngleOf(seat, n), r = BrickWallSeats.TowerRadius(n);
            place.Focus(new Vector3(Mathf.Sin(a) * r, CourtY, Mathf.Cos(a) * r), seconds, now);
        }

        /// <summary>조명이 지금 비추는 자리(월드, 시험용).</summary>
        public Vector3 LampAim(int lamp) => root.transform.TransformPoint(place.LampAim(lamp));

        /// <summary>묶음 <paramref name="g"/>(부채꼴)의 지금 들썩 높이(m, 시험용 — 쉼 들썩·환호 빼고 박수·파도만).</summary>
        public float LiftOf(int g, float now) => g < 0 || g >= crowd.GroupCount ? 0f : Clap + WaveAt(crowd.GroupAngle(g), now);

        private float WaveAt(float angle, float now) => BrickWallAlive.WaveLift(angle, waveOrigin, now - waveStart, waveDuration);

        /// <summary>관중 묶음 수(시험용).</summary>
        public int GroupCount => crowd.GroupCount;

        /// <summary>묶음의 가운데 각도(장식 뿌리 안, 시험용).</summary>
        public float GroupAngle(int g) => crowd.GroupAngle(g);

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
            crowd.Build(root.transform, BrickWallSeats.TowerRadius(Mathf.Max(1, n)) + BrickStagePlace.StandStart, BrickWallStageLighting.HighFx);
        }

        private void Animate(float now, float dt)
        {
            excite = Mathf.Max(0f, excite - dt * 0.6f);
            crowd.Animate(now, Mathf.Min(1f, excite), Clap, angle => WaveAt(angle, now));
            var camera = Camera.main;
            place.Animate(now, camera != null ? camera.transform.position : (Vector3?)null);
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

        private void Clear()
        {
            if (root != null)
            {
                for (int i = root.transform.childCount - 1; i >= 0; i--) BrickWallLook.Kill(root.transform.GetChild(i).gameObject);
            }
            crowd.Clear();
        }

        private static float Wrap(float a) => Mathf.Atan2(Mathf.Sin(a), Mathf.Cos(a));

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
            crowd.Dispose();
            place.Dispose();
        }
    }
}
