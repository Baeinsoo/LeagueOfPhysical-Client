using LOP.TriGrab;
using LOP.TriGrab.Brick;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>장독 와장창의 경기장 장식·입장 연출·카메라 길. 탑과 망치 그림은 <see cref="BrickJarViewTests"/>.</summary>
    public class BrickWallViewTests
    {
        private sealed class Store : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; } = "me";
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private static BrickWallClientState StateWith(int n, int mySeat)
        {
            var state = new BrickWallClientState(new Store());
            var m = new BrickMatch(42, 40);
            for (int i = 0; i < n; i++) m.AddPlayer(i == mySeat ? "me" : "p" + i);
            m.Start(0);
            state.Apply(BrickWallWire.ToWire(m, 1));
            return state;
        }

        [TestCase(4, 0, 2532f / 1170f)]
        [TestCase(4, 1, 2532f / 1170f)]
        [TestCase(4, 3, 16f / 9f)]
        [TestCase(8, 5, 2532f / 1170f)]
        [TestCase(8, 2, 16f / 9f)]
        public void 경기장_장식은_카메라와_내_탑_사이를_비운다(int n, int seat, float aspect)
        {
            var state = StateWith(n, seat);
            Assert.AreEqual(seat, state.Me.Seat);
            var decor = new BrickWallArenaDecor(state);
            var camGo = new GameObject("TestCam");
            try
            {
                decor.Start();
                decor.Refresh();
                var cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = BrickWallCameraPose.FieldOfView;
                cam.aspect = aspect;
                BrickWallCameraPose.Place(seat, n, Vector2.zero, 0f, 0f, out var pos, out var rot);
                cam.transform.SetPositionAndRotation(pos, rot);

                //  내 탑(받침대 바닥 ~ 다섯 층 꼭대기, 작은 장독까지)이 화면에서 차지하는 네모와 가장 가까운 깊이.
                var frame = Matrix4x4.TRS(BrickWallSeats.TowerPos(seat, n), BrickWallLayout.FrameRotation(seat, n), Vector3.one);
                float hx = BrickJarShape.SmallX + BrickJarShape.SmallRadius, hz = BrickJarShape.JarRadius, top = BrickJarShape.Pedestal + 5 * BrickJarShape.JarHeight;
                var min = new Vector2(1e9f, 1e9f);
                var max = new Vector2(-1e9f, -1e9f);
                float nearest = 1e9f;
                foreach (float x in new[] { -hx, hx })
                    foreach (float y in new[] { 0f, top })
                        foreach (float z in new[] { -hz, hz })
                        {
                            var vp = cam.WorldToViewportPoint(frame.MultiplyPoint3x4(new Vector3(x, y, z)));
                            Assert.Greater(vp.z, 0f);
                            min = Vector2.Min(min, vp);
                            max = Vector2.Max(max, vp);
                            nearest = Mathf.Min(nearest, vp.z);
                        }
                min -= Vector2.one * 0.03f;
                max += Vector2.one * 0.03f;

                int checkedVerts = 0, onScreen = 0;
                foreach (var f in decor.Root.GetComponentsInChildren<MeshFilter>())
                {
                    var l2w = f.transform.localToWorldMatrix;
                    foreach (var v in f.sharedMesh.vertices)
                    {
                        var vp = cam.WorldToViewportPoint(l2w.MultiplyPoint3x4(v));
                        checkedVerts++;
                        if (vp.z > 0f && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f) onScreen++;
                        bool inFront = vp.z > 0f && vp.z < nearest;
                        bool overTower = vp.x > min.x && vp.x < max.x && vp.y > min.y && vp.y < max.y;
                        Assert.IsFalse(inFront && overTower, $"{f.name} 정점이 내 탑 앞을 가린다 (화면 {vp})");
                    }
                }
                //  양성 대조: 장식은 실제로 있고, 화면에도 보인다(건너편 관중석·깃발).
                Assert.Greater(decor.CrowdCount, 100);
                Assert.Greater(checkedVerts, 1000);
                Assert.Greater(onScreen, 100, "장식이 화면 안에 보인다");
            }
            finally
            {
                decor.Dispose();
                Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void 경기장_장식은_한_번만_짓고_Dispose하면_남지_않는다()
        {
            var state = StateWith(4, 0);
            var decor = new BrickWallArenaDecor(state);
            decor.Start();
            var root = decor.Root;
            decor.Refresh();
            int children = root.transform.childCount;
            decor.Refresh();
            Assert.AreEqual(children, root.transform.childCount, "프레임마다 새로 짓지 않는다");
            decor.Cheer(1f);
            decor.Dispose();
            Assert.IsTrue(root == null, "뿌리가 지워진다");
        }

        /// <summary>출발 틱을 아는 클라 상태(월드가 알려 주는 출발 틱). live면 서버가 판을 연 뒤다.</summary>
        private static BrickWallClientState IntroState(int n, int mySeat, long gameplayStart, bool live = false)
        {
            var state = new BrickWallClientState(new Store(), () => gameplayStart);
            var m = new BrickMatch(42, 40);
            for (int i = 0; i < n; i++) m.AddPlayer(i == mySeat ? "me" : "p" + i);
            if (live) m.Start(BrickConfig.MatchStartTick(gameplayStart));
            state.Apply(BrickWallWire.ToWire(m, 1));
            return state;
        }

        [Test]
        public void 입장_진행도는_카운트다운_3초_앞_2_6초_구간이고_밖은_0과_1로_묶인다()
        {
            Assert.AreEqual(150, BrickWallIntro.CountdownTicks, "카운트다운 3초");
            Assert.AreEqual(2.6f, BrickWallIntro.Seconds, 1e-5f);
            long open = BrickConfig.MatchStartTick(1000);   //  1130 — 입장 850~980, 카운트다운 980~1130
            Assert.AreEqual(0f, BrickWallIntro.IntroProgress(0L, open));
            Assert.AreEqual(0f, BrickWallIntro.IntroProgress(849L, open), "구간 전");
            Assert.AreEqual(0f, BrickWallIntro.IntroProgress(850L, open), 1e-6f, "시작");
            Assert.AreEqual(0.5f, BrickWallIntro.IntroProgress(915L, open), 1e-6f, "가운데");
            Assert.AreEqual(1f, BrickWallIntro.IntroProgress(980L, open), 1e-6f, "끝");
            Assert.AreEqual(1f, BrickWallIntro.IntroProgress(5000L, open), "구간 뒤");
            Assert.AreEqual(0.25f, BrickWallIntro.IntroProgress(882.5, open), 1e-6f, "소수 틱은 부드럽게");
            Assert.AreEqual(0f, BrickWallIntro.IntroProgress(100L, long.MaxValue), "판 여는 틱을 모르면 입장 전");
        }

        [Test]
        public void 입장이_끝나는_틱에_3_2_1이_시작하고_판_여는_틱에_쾅()
        {
            const double dt = BrickConfig.TickSeconds;
            long g = 1000, open = BrickConfig.MatchStartTick(g);
            long introEnd = open - BrickWallIntro.CountdownTicks;
            Assert.AreEqual(1f, BrickWallIntro.IntroProgress(introEnd, open), 1e-6f);
            Assert.Less(BrickWallIntro.IntroProgress(introEnd - 1, open), 1f);
            var before = LOP.UI.RaceCountdown.At(open, dt, introEnd * dt - 0.001, true);
            Assert.AreEqual(LOP.UI.CountdownKind.Waiting, before.Kind, "입장 중엔 숫자가 없다");
            var three = LOP.UI.RaceCountdown.At(open, dt, introEnd * dt + 0.001, true);
            Assert.AreEqual(LOP.UI.CountdownKind.Number, three.Kind);
            Assert.AreEqual(3, three.Number, "입장이 끝나자마자 3");
            Assert.AreEqual(LOP.UI.CountdownKind.Number, LOP.UI.RaceCountdown.At(open, dt, open * dt - 0.001, true).Kind);
            Assert.AreEqual(LOP.UI.CountdownKind.Go, LOP.UI.RaceCountdown.At(open, dt, open * dt + 0.001, true).Kind, "판 여는 틱에 쾅");
        }

        [Test]
        public void 늦게_들어오면_입장을_건너뛰고_입장_도중이면_이어서_그린다()
        {
            var live = IntroState(2, 0, 1000, live: true);
            Assert.AreEqual(1f, BrickWallIntro.Progress(live, 2000.0), "판이 열린 뒤 들어옴 — 건너뜀");
            Assert.AreEqual(1f, BrickWallIntro.Progress(live, double.NaN), "틱을 몰라도 열린 판이면 건너뜀");
            var liveUnknown = IntroState(2, 0, long.MaxValue, live: false);
            liveUnknown.Apply(LiveWire(5));
            Assert.AreEqual(BrickPhase.Live, liveUnknown.Match.Phase, "준비: 서버는 이미 열었다");
            Assert.AreEqual(1f, BrickWallIntro.Progress(liveUnknown, 300.0), "출발 틱을 모른 채 다시 붙음 — 입장 안 보임");

            var waiting = IntroState(2, 0, 1000);
            Assert.AreEqual(0.5f, BrickWallIntro.Progress(waiting, 915.0), 1e-6f, "입장 도중 — 처음부터가 아니라 그 자리부터");
            Assert.AreEqual(1f, BrickWallIntro.Progress(waiting, 1100.0), "카운트다운 중 들어옴 — 입장 끝");
            var unknown = IntroState(2, 0, long.MaxValue);
            Assert.AreEqual(0f, BrickWallIntro.Progress(unknown, 50.0), "출발 틱 전 대기 — 입장 전");
            Assert.AreEqual(1f, BrickWallIntro.Progress(null, 50.0));
        }

        private static BrickWallStateToC LiveWire(int tick)
        {
            var m = new BrickMatch(42, 40);
            m.AddPlayer("me");
            m.AddPlayer("p1");
            m.Start(0);
            return BrickWallWire.ToWire(m, tick);
        }

        [Test]
        public void 탑은_자리_순서대로_0_55_더하기_0_16i초에_떨어지기_시작해_0_38초_뒤_닿는다()
        {
            Assert.AreEqual(8f, BrickWallIntro.DropHeight, 1e-5f, "시안 16의 반");
            float lastLand = -1f;
            for (int i = 0; i < 9; i++)
            {
                float start = 0.55f + i * 0.16f, land = start + 0.38f;
                float P(float seconds) => seconds / BrickWallIntro.Seconds;
                Assert.AreEqual(BrickWallIntro.DropHeight, BrickWallIntro.DropOffset(i, P(start - 0.01f)), 1e-4f, $"{i}: 떨어지기 전엔 하늘");
                Assert.AreEqual(BrickWallIntro.DropHeight * 0.25f, BrickWallIntro.DropOffset(i, P(start + 0.19f)), 1e-3f, $"{i}: 반쯤 — 떨어지듯 빨라진다");
                Assert.Greater(BrickWallIntro.DropOffset(i, P(land - 0.01f)), 0f, $"{i}: 닿기 직전");
                Assert.AreEqual(0f, BrickWallIntro.DropOffset(i, P(land + 0.001f)), 1e-4f, $"{i}: 닿았다");
                Assert.Greater(land, lastLand, "자리 순서대로");
                Assert.LessOrEqual(land, BrickWallIntro.Seconds, $"{i}: 입장 안에 닿는다");
                lastLand = land;
                Assert.AreEqual(0f, BrickWallIntro.DropOffset(i, 1f), "입장 끝(또는 건너뜀)엔 제자리");
            }
        }

        [TestCase(4, 0)] [TestCase(4, 3)] [TestCase(8, 5)] [TestCase(2, 1)]
        public void 입장_카메라는_넓게_돌다가_끝에_평소_자세와_같아진다(int n, int seat)
        {
            BrickWallCameraPose.Place(seat, n, Vector2.zero, 0f, 0f, out var pos, out var rot);
            BrickWallCameraPose.PlaceIntro(seat, n, 1f, out var endPos, out var endRot);
            Assert.Less(Vector3.Distance(pos, endPos), 1e-4f, "끝 자리 = 평소 자리");
            Assert.Less(Quaternion.Angle(rot, endRot), 0.01f, "끝 방향 = 평소 방향");

            BrickWallCameraPose.PlaceIntro(seat, n, 0f, out var startPos, out var startRot);
            Assert.AreEqual(BrickWallIntro.OrbitHeight, startPos.y, 1e-4f, "높이 시안 14의 반");
            float r = new Vector2(startPos.x, startPos.z).magnitude;
            Assert.AreEqual(BrickWallSeats.TowerRadius(n) + BrickWallIntro.OrbitExtraRadius, r, 1e-3f, "넓게");
            Assert.Greater(Vector3.Distance(startPos, pos), 5f, "양성: 시작은 평소 자리와 멀다");
            Assert.Greater(Vector3.Dot(startRot * Vector3.forward, -startPos.normalized), 0.5f, "원 가운데를 본다");
            float prevH = float.MaxValue;
            for (float p = 0f; p <= 1.0001f; p += 0.1f)
            {
                BrickWallCameraPose.PlaceIntro(seat, n, p, out var at, out _);
                Assert.LessOrEqual(at.y, prevH + 1e-4f, "내려오기만 한다");
                prevH = at.y;
            }
        }

        [Test]
        public void 입장_이름표는_탑이_닿을_즈음_튀어나오고_제목은_처음과_끝에_흐려진다()
        {
            float P(float seconds) => seconds / BrickWallIntro.Seconds;
            for (int i = 0; i < 4; i++)
            {
                float at = 0.55f + i * 0.16f + 0.3f;
                Assert.AreEqual(0f, BrickWallIntro.ChipScale(i, P(at - 0.01f)), $"{i}: 아직");
                Assert.AreEqual(0.5f, BrickWallIntro.ChipScale(i, P(at + 0.0001f)), 0.01f, $"{i}: 0.5배로 나온다");
                Assert.AreEqual(1.15f, BrickWallIntro.ChipScale(i, P(at + 0.12f)), 0.01f, $"{i}: 튄다");
                Assert.AreEqual(1f, BrickWallIntro.ChipScale(i, P(at + 0.3f)), 1e-5f, $"{i}: 가라앉는다");
            }
            Assert.AreEqual(0f, BrickWallIntro.TitleAlpha(0f), 1e-5f);
            Assert.AreEqual(1f, BrickWallIntro.TitleAlpha(0.5f), 1e-5f);
            Assert.AreEqual(0f, BrickWallIntro.TitleAlpha(1f), 1e-5f);
            Assert.AreEqual(0.6f, BrickWallIntro.TitleScale(0f), 1e-5f);
            Assert.AreEqual(1f, BrickWallIntro.TitleScale(0.5f), 1e-5f);
        }
    }
}
