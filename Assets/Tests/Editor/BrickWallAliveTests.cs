using System.Collections.Generic;
using LOP.TriGrab;
using LOP.TriGrab.Brick;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>벽 허물기 생기 연출(시안 v6) — 막판 긴장·추월·잔해·쳐다보기·깡충·끝 연출. 그림·소리만 바뀐다.</summary>
    public class BrickWallAliveTests
    {
        private sealed class Store : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; } = "me";
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private sealed class Sound : IBrickWallSound
        {
            public int Crowd, Heart, Up, Down;
            public void PlayComboTier(int combo) { }
            public void PlayBolt() { }
            public void PlayCountBeat() { }
            public void PlayGo() { }
            public void PlayRank(bool up) { if (up) Up++; else Down++; }
            public void PlayHeart() => Heart++;
            public void PlayCrowd() => Crowd++;
            public void PlayTick(int combo) { }
        }

        private static BrickWallClientState StateWith(int n, int mySeat, bool start = true, System.Func<long> gameplayStart = null)
        {
            var state = new BrickWallClientState(new Store(), gameplayStart);
            var m = new BrickMatch(42, 40);
            for (int i = 0; i < n; i++) m.AddPlayer(i == mySeat ? "me" : "p" + i);
            if (start) m.Start(0);
            state.Apply(BrickWallWire.ToWire(m, 1));
            return state;
        }

        private static Camera MyCamera(GameObject go, int seat, int n, float aspect, float tension)
        {
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = BrickWallCameraPose.FieldOfView;
            cam.aspect = aspect;
            BrickWallCameraPose.Place(seat, n, 0f, 0f, tension, out var pos, out var rot);
            cam.transform.SetPositionAndRotation(pos, rot);
            return cam;
        }

        private static void Finish(BrickPlayer p, long tick)
        {
            p.Idx = p.Queue.Count;
            p.DoneTick = tick;
        }

        // ---------------------------------------------------------------- 막판 긴장

        [Test]
        public void 막판은_판_중_미완주_남은_3개_이하일_때만()
        {
            var p = new BrickPlayer();
            for (int i = 0; i < 5; i++) p.Queue.Add(new BrickCell());
            p.Idx = 1;
            Assert.IsFalse(BrickWallAlive.IsTense(p, BrickPhase.Live), "남은 4 — 아직");
            p.Idx = 2;
            Assert.IsTrue(BrickWallAlive.IsTense(p, BrickPhase.Live), "양성: 남은 3");
            p.Idx = 4;
            Assert.IsTrue(BrickWallAlive.IsTense(p, BrickPhase.Live), "남은 1");
            Assert.IsFalse(BrickWallAlive.IsTense(p, BrickPhase.Waiting), "판 전");
            Assert.IsFalse(BrickWallAlive.IsTense(p, BrickPhase.Over), "판 끝");
            Finish(p, 10);
            Assert.IsFalse(BrickWallAlive.IsTense(p, BrickPhase.Live), "다 허물었다");
            Assert.IsFalse(BrickWallAlive.IsTense(null, BrickPhase.Live));
        }

        [Test]
        public void 심장_박자는_남은_3_2_1에_0_6_0_5_0_42초()
        {
            Assert.AreEqual(0.6f, BrickWallAlive.HeartInterval(3), 1e-6f);
            Assert.AreEqual(0.5f, BrickWallAlive.HeartInterval(2), 1e-6f);
            Assert.AreEqual(0.42f, BrickWallAlive.HeartInterval(1), 1e-6f);

            var t = new BrickTension();
            var beats = new List<float>();
            float now = 0f;
            for (int i = 0; i < 120; i++, now += 0.01f) if (t.Step(true, 3, now, 0.01f)) beats.Add(now);
            Assert.GreaterOrEqual(beats.Count, 2);
            Assert.AreEqual(0f, beats[0], 1e-4f, "막판이 되자마자 첫 박");
            Assert.AreEqual(0.6f, beats[1] - beats[0], 0.011f);
            Assert.Greater(t.Value, 0.9f, "긴장이 1 가까이 올랐다");

            var t1 = new BrickTension();
            beats.Clear();
            now = 0f;
            for (int i = 0; i < 100; i++, now += 0.01f) if (t1.Step(true, 1, now, 0.01f)) beats.Add(now);
            Assert.AreEqual(0.42f, beats[1] - beats[0], 0.011f);

            var calm = new BrickTension();
            for (int i = 0; i < 100; i++) Assert.IsFalse(calm.Step(false, 3, i * 0.01f, 0.01f), "막판이 아니면 박자 없음");
            Assert.AreEqual(0f, calm.Value);
        }

        [Test]
        public void 마지막_3개는_판_중_딱_3이_됐을_때_한_번()
        {
            Assert.IsTrue(BrickWallAlive.ShouldSayLastThree(false, 3, true));
            Assert.IsFalse(BrickWallAlive.ShouldSayLastThree(true, 3, true), "판당 한 번");
            Assert.IsFalse(BrickWallAlive.ShouldSayLastThree(false, 4, true));
            Assert.IsFalse(BrickWallAlive.ShouldSayLastThree(false, 2, true));
            Assert.IsFalse(BrickWallAlive.ShouldSayLastThree(false, 3, false), "판 밖");
        }

        [Test]
        public void 막판_박수와_가장자리_어둠은_긴장과_박자를_따른다()
        {
            Assert.AreEqual(0.11f, BrickWallAlive.Clap(0f, 1f), 1e-5f);
            Assert.AreEqual(0f, BrickWallAlive.Clap(0.15f, 1f), 1e-6f);
            Assert.AreEqual(0f, BrickWallAlive.Clap(0f, 0.2f), 1e-6f, "긴장이 낮으면 박수 없음");
            Assert.AreEqual(0.4f, BrickWallAlive.VignetteAlpha(1f, 0f), 1e-5f, ".18 + .22 × 박자");
            Assert.AreEqual(0.18f, BrickWallAlive.VignetteAlpha(1f, 1f), 1e-5f);
            Assert.AreEqual(0f, BrickWallAlive.VignetteAlpha(0f, 0f), 1e-6f);
            Assert.Greater(BrickWallAlive.VignetteWeight(new Vector2(0.01f, 0.5f)), 0.5f, "양성: 가장자리엔 칠한다");
            Assert.AreEqual(0f, BrickWallAlive.VignetteWeight(new Vector2(0.5f, 0.5f)), "가운데는 0");
        }

        [TestCase(4, 0, 2532f / 1170f)]
        [TestCase(4, 2, 16f / 9f)]
        [TestCase(8, 3, 2532f / 1170f)]
        [TestCase(8, 7, 16f / 9f)]
        public void 막판에_다가간_카메라도_얼굴판과_판_넷이_겹치지_않고_가장자리_어둠_밖이다(int n, int seat, float aspect)
        {
            var go = new GameObject("TestCam");
            try
            {
                var cam = MyCamera(go, seat, n, aspect, 1f);
                BrickWallCameraPose.Place(seat, n, 0f, 0f, 0f, out var calmPos, out _);
                Assert.Greater(Vector3.Distance(calmPos, cam.transform.position), 0.3f, "양성: 실제로 다가갔다");
                var face = BrickWallPopLayout.FaceRect(cam, seat, n);
                Vector2 brick = cam.WorldToViewportPoint(BrickWallLayout.BottomBrickFront(seat, n));
                var panels = new List<Rect>();
                BrickWallPopLayout.PanelRects(brick, aspect, panels);
                var all = new List<Rect>(panels) { face };
                foreach (var p in panels) Assert.IsFalse(p.Overlaps(face), $"판 {p}이 얼굴판 {face}과 겹친다");
                foreach (var r in all)
                {
                    float band = BrickWallAlive.VignetteBand;
                    Assert.GreaterOrEqual(r.xMin, band, $"{r}가 가장자리 어둠 띠에 걸친다");
                    Assert.LessOrEqual(r.xMax, 1f - band, $"{r}");
                    Assert.GreaterOrEqual(r.yMin, band, $"{r}");
                    Assert.LessOrEqual(r.yMax, 1f - band, $"{r}");
                    Assert.AreEqual(0f, BrickWallAlive.VignetteWeight(r.min) + BrickWallAlive.VignetteWeight(r.max), $"{r} 모서리에 어둠이 칠해진다");
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // ---------------------------------------------------------------- 추월

        [Test]
        public void 추월은_판_시작_1초_뒤_내_등수가_실제로_바뀔_때만()
        {
            var t = new BrickOvertakeTracker();
            Assert.AreEqual(0, t.Update(3, true, 0.1, false), "처음 본 등수(0→3)는 추월 아님");
            Assert.AreEqual(0, t.Update(1, true, 0.5, false), "판 시작 1초 안 — 자리 잡는 중");
            Assert.AreEqual(0, t.Update(1, true, 2.0, false), "같은 등수 — 없음");
            Assert.AreEqual(-1, t.Update(2, true, 2.1, false), "내림 — 추월당함");
            Assert.AreEqual(1, t.Update(1, true, 2.2, false), "오름 — 추월!");
            Assert.AreEqual(0, t.Update(1, true, 2.3, false));
            Assert.AreEqual(0, t.Update(3, false, 9.0, false), "판 밖");
            Assert.AreEqual(0, t.Update(1, true, 9.1, true), "내가 이미 다 허물었다");
            Assert.AreEqual("추월!", BrickWallAlive.OvertakeUpText);
            Assert.AreEqual("추월당함", BrickWallAlive.OvertakeDownText);
        }

        [Test]
        public void 추월_알림은_서버가_확정한_등수로만_센다_예측이_거절돼도_쌍이_안_뜬다()
        {
            var state = StateWith(3, 0);
            var scratch = new List<BrickPlayer>();
            var t = new BrickOvertakeTracker();
            // 서버: 내(0번)가 3명 중 자리 순서로 앞서 있고, 다른 둘이 나보다 적게 남음 → 내 서버 등수 3
            state.Match.Players[1].Idx = 3;
            state.Match.Players[2].Idx = 2;
            Assert.AreEqual(3, UI.BrickWallHudViewModel.ServerRank(state.Match, "me", scratch));
            Assert.AreEqual(0, t.Update(3, true, 5.0, false));
            // 예측 쓸기로 내가 앞섰다(예측 Me만 바뀜) — 서버 등수는 그대로라 알림 0번
            state.Me.Idx = 9;
            var predicted = new List<BrickPlayer>();
            BrickWallViewPlayers.Collect(state, predicted);
            predicted.Sort(UI.BrickWallHudViewModel.CompareRank);
            Assert.AreEqual("me", predicted[0].EntityId, "예측 순위표에선 내가 1등");
            Assert.AreEqual(3, UI.BrickWallHudViewModel.ServerRank(state.Match, "me", scratch));
            Assert.AreEqual(0, t.Update(UI.BrickWallHudViewModel.ServerRank(state.Match, "me", scratch), true, 5.1, false), "예측만으로는 추월! 없음");
            // 서버가 확정 → "추월!" 한 번
            state.Match.Players[0].Idx = 9;
            Assert.AreEqual(1, UI.BrickWallHudViewModel.ServerRank(state.Match, "me", scratch));
            Assert.AreEqual(1, t.Update(1, true, 5.2, false), "서버 확정 추월");
            Assert.AreEqual(0, UI.BrickWallHudViewModel.ServerRank(null, "me", scratch));
        }

        [Test]
        public void 순위_글과_순위표와_알림은_같은_서버_등수를_본다()
        {
            var state = StateWith(3, 0);
            var sound = new Sound();
            var vm = new UI.BrickWallHudViewModel(state, null, null, null, null, null, null, null, sound);
            try
            {
                // 서버: 나는 3등(다른 둘이 더 나아감). 예측만 내가 1등.
                state.Match.Players[1].Idx = 3;
                state.Match.Players[2].Idx = 2;
                state.Me.Idx = 9;
                vm.Tick(1f);
                Assert.AreEqual(3, vm.MyRank, "예측이 앞서도 등수는 서버 기준");
                Assert.AreEqual("3등", vm.RankText);
                Assert.AreEqual("me", vm.Ranks[2].EntityId, "순위표 맨 아래 줄이 나");
                Assert.IsTrue(vm.Ranks[2].Mine);
                Assert.AreEqual(0, sound.Up + sound.Down, "알림 없음");
                state.Match.Players[0].Idx = 9;
                vm.Tick(2f);
                Assert.AreEqual(1, vm.MyRank, "서버가 확정하면 1등");
                Assert.AreEqual("1등", vm.RankText);
                Assert.IsTrue(vm.Ranks[0].Mine);
            }
            finally
            {
                vm.Dispose();
            }
        }

        [Test]
        public void 연출을_끄면_막판_가장자리_어둠도_그리지_않는다()
        {
            float a = BrickWallAlive.VignetteAlpha(1f, 0f);
            Assert.Greater(a, 0f, "양성: 긴장이 있으면 어둠이 있다");
            Assert.AreEqual(a, UI.BrickWallHudViewModel.ShownVignette(true, a));
            Assert.AreEqual(0f, UI.BrickWallHudViewModel.ShownVignette(false, a));
        }

        [Test]
        public void 마지막_3개는_되감겨_다시_4개_이상이_되면_다시_말한다()
        {
            bool said = false;
            Assert.IsTrue(BrickWallAlive.ShouldSayLastThree(said, 3, true));
            said = true;
            said = BrickWallAlive.ResetLastThree(said, 3);
            Assert.IsTrue(said, "3에 머물면 그대로");
            said = BrickWallAlive.ResetLastThree(said, 2);
            Assert.IsTrue(said);
            said = BrickWallAlive.ResetLastThree(said, 4);
            Assert.IsFalse(said, "되감겨 4개");
            Assert.IsTrue(BrickWallAlive.ShouldSayLastThree(said, 3, true), "다시 3 → 두 번째도 알린다");
        }

        [Test]
        public void 순위_글은_같은_등수에서_같은_문자열_인스턴스다()
        {
            Assert.AreEqual("2등", UI.BrickWallHudViewModel.RankLabel(2));
            Assert.AreSame(UI.BrickWallHudViewModel.RankLabel(2), UI.BrickWallHudViewModel.RankLabel(2));
            Assert.AreEqual("", UI.BrickWallHudViewModel.RankLabel(0));
        }

        [Test]
        public void 순위는_완주자_완주_틱_먼저_그다음_남은_수_같으면_자리()
        {
            var state = StateWith(4, 0);
            var players = new List<BrickPlayer>();
            BrickWallViewPlayers.Collect(state, players);
            Finish(players[2], 90);
            Finish(players[3], 80);
            players[0].Idx = 5;
            players[1].Idx = 5;
            Assert.AreEqual(3, BrickWallAlive.FinaleSeat(players), "1등 = 먼저 완주한 자리(자리 순서 목록에서)");
            players.Sort(UI.BrickWallHudViewModel.CompareRank);
            CollectionAssert.AreEqual(new[] { 3, 2, 0, 1 }, players.ConvertAll(p => p.Seat));
            Assert.AreEqual(-1, BrickWallAlive.FinaleSeat(new List<BrickPlayer>()), "선수가 없으면 끝 카메라 없음");
        }

        [Test]
        public void 순위표_줄은_바뀐_자리로_미끄러져_간다()
        {
            var slide = new BrickRankSlide();
            Assert.AreEqual(0f, slide.Step("a", 2, 0.016f), "처음 본 줄은 제자리");
            float first = slide.Step("a", 0, 0.016f);
            Assert.Greater(first, 1.5f, "한 프레임 뒤엔 아직 원래 자리 근처");
            float later = first;
            for (int i = 0; i < 10; i++) later = slide.Step("a", 0, 0.016f);
            Assert.Less(later, first, "다가간다");
            for (int i = 0; i < 60; i++) later = slide.Step("a", 0, 0.016f);
            Assert.AreEqual(0f, later, "다 닿으면 제자리");
        }

        // ---------------------------------------------------------------- 잔해

        [Test]
        public void 잔해는_자리당_48개_넘으면_가장_오래된_것을_다시_쓴다()
        {
            var state = StateWith(2, 0);
            var fx = new BrickWallAliveFx(state);
            try
            {
                fx.Start();
                float now = 0f;
                var root = GameObject.Find("BrickWallAlive");
                Assert.IsNotNull(root);
                for (int i = 0; i < 40; i++)
                {
                    fx.OnFx(new BrickWallFxEvent { Kind = BrickWallFxKind.Break, EntityId = "me", Mine = true, Dir = i % 4 });
                    for (int f = 0; f < 18; f++, now += 1f / 60f) fx.Refresh(now, 1f / 60f, double.NaN);   //  0.3초 간격
                    Assert.AreEqual(Mathf.Min(2 * (i + 1), BrickWallAlive.RubbleMax), fx.RubbleCount("me"), $"{i}번째 깨짐");
                    Assert.LessOrEqual(root.GetComponentsInChildren<MeshRenderer>(true).Length, BrickWallAlive.RubbleMax, "물체 수가 늘지 않는다");
                }
                fx.OnFx(new BrickWallFxEvent { Kind = BrickWallFxKind.Break, EntityId = "p1", Dir = 0 });
                Assert.AreEqual(2, fx.RubbleCount("p1"), "자리마다 따로");
            }
            finally
            {
                fx.Dispose();
            }
        }

        [TestCase(4, 0, 2532f / 1170f, 0f)]
        [TestCase(4, 0, 2532f / 1170f, 1f)]
        [TestCase(8, 3, 16f / 9f, 1f)]
        public void 잔해는_떨어지는_동안에도_얼굴판과_판_넷을_가리지_않는다(int n, int seat, float aspect, float tension)
        {
            var state = StateWith(n, seat);
            var fx = new BrickWallAliveFx(state);
            var go = new GameObject("TestCam");
            try
            {
                fx.Start();
                var cam = MyCamera(go, seat, n, aspect, tension);
                float now = 0f;
                int seen = 0;
                for (int i = 0; i < 30; i++)
                {
                    fx.OnFx(new BrickWallFxEvent { Kind = BrickWallFxKind.Break, EntityId = "me", Mine = true, Dir = i % 4 });
                    for (int f = 0; f < 36; f++, now += 1f / 60f)
                    {
                        fx.Refresh(now, 1f / 60f, double.NaN);
                        foreach (var t in fx.RubbleOf("me"))
                        {
                            seen++;
                            var r = Bounds(cam, t.position, Mathf.Max(t.lossyScale.x, Mathf.Max(t.lossyScale.y, t.lossyScale.z)));
                            Assert.IsFalse(BrickWallPopLayout.Blocked(r, cam, seat, n), $"{i} {f}: 잔해 {r}가 얼굴판·판을 가린다");
                        }
                    }
                }
                Assert.Greater(seen, 1000, "양성: 잔해가 실제로 보였다");
            }
            finally
            {
                fx.Dispose();
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>잔해(정이십면체 — 꼭짓점이 반지름 = 가장 큰 배율 위) 하나가 화면에서 차지하는 네모. 원근 몫으로 10% 넉넉히.</summary>
        private static Rect Bounds(Camera cam, Vector3 center, float radius)
        {
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            var right = cam.transform.right * radius * 1.1f;
            var up = cam.transform.up * radius * 1.1f;
            foreach (var p in new[] { center + right, center - right, center + up, center - up })
            {
                Vector2 v = cam.WorldToViewportPoint(p);
                min = Vector2.Min(min, v);
                max = Vector2.Max(max, v);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        // ---------------------------------------------------------------- 캐릭터 반응

        [Test]
        public void 콤보_5부터_깡충_10부터_더_높이()
        {
            Assert.AreEqual(0f, BrickWallAlive.ComboHop(4, true, 0.15f), "4 — 아직");
            Assert.AreEqual(0.065f, BrickWallAlive.ComboHop(5, true, 0.15f), 1e-5f);
            Assert.AreEqual(0.11f, BrickWallAlive.ComboHop(10, true, 0.15f), 1e-5f);
            Assert.AreEqual(0f, BrickWallAlive.ComboHop(10, false, 0.15f), "틀림");
            Assert.AreEqual(0f, BrickWallAlive.ComboHop(10, true, 0.3f), "0.3초에 끝");
        }

        [Test]
        public void 쳐다보는_각도는_어느_자리에서든_1_3_라디안_안이고_그쪽을_향한다()
        {
            for (int n = 2; n <= 8; n++)
                for (int a = 0; a < n; a++)
                    for (int b = 0; b < n; b++)
                    {
                        float yaw = BrickWallAlive.LookYaw(a, b, n);
                        Assert.LessOrEqual(Mathf.Abs(yaw), BrickWallAlive.LookMax + 1e-5f, $"{n}명 {a}→{b}");
                        if (a == b) { Assert.AreEqual(0f, yaw); continue; }
                        //  돌린 앞이 처음 앞보다 그 탑 쪽에 가깝다.
                        var frame = BrickWallLayout.FrameRotation(a, n);
                        var forward = frame * Vector3.back;
                        var turned = frame * (Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f) * Vector3.back);
                        var to = (BrickWallSeats.TowerPos(b, n) - BrickWallSeats.BodyPos(a, n)).normalized;
                        Assert.GreaterOrEqual(Vector3.Dot(turned, to), Vector3.Dot(forward, to) - 1e-4f, $"{n}명 {a}→{b} 그쪽으로 돈다");
                    }
            Assert.Greater(Mathf.Abs(BrickWallAlive.LookYaw(0, 1, 4)), 0.3f, "양성: 옆 자리를 보면 실제로 돈다");
            Assert.AreEqual(0f, BrickWallAlive.LookWeight(0f, 1.2f));
            Assert.AreEqual(1f, BrickWallAlive.LookWeight(0.6f, 1.2f), 1e-5f);
            Assert.AreEqual(0f, BrickWallAlive.LookWeight(1.3f, 1.2f));
        }

        [Test]
        public void 판_중_남이_완주하면_못_끝낸_선수들이_쳐다보고_다시_치면_돌아온다()
        {
            //  셋이면 맞은편 자리가 없다 — 정면(각도 0)으로 보는 경우가 없어 "돌았다"를 잴 수 있다.
            var state = StateWith(3, 0);
            var view = new BrickWallHammerView(state, null, null, new ActorRegistry());
            try
            {
                view.Start();
                view.Refresh(1f, 10d, 10d);
                Finish(state.Match.Get("p1"), 20);
                view.Refresh(1.02f, 20d, 20d);
                view.Refresh(1.6f, 30d, 30d);
                float me = view.LookYawOf("me"), p2 = view.LookYawOf("p2");
                Assert.AreNotEqual(0f, me, "내 몸도 완주한 쪽을 본다");
                Assert.AreNotEqual(0f, p2);
                foreach (float y in new[] { me, p2 }) Assert.LessOrEqual(Mathf.Abs(y), BrickWallAlive.LookMax + 1e-5f);
                Assert.AreEqual(0f, view.LookYawOf("p1"), "완주한 본인은 안 돌아본다");

                Assert.AreEqual(BrickSwipeResult.Hit, BrickMatch.ApplySwipe(state.Me, state.Me.Current.Answer, 31));
                view.Refresh(1.62f, 32d, 32d);
                Assert.AreEqual(0f, view.LookYawOf("me"), "치면 제 탑으로 돌아온다");
                view.Refresh(3.5f, 80d, 80d);
                Assert.AreEqual(0f, view.LookYawOf("p2"), "1.2초 뒤 되돌아온다");
            }
            finally
            {
                view.Dispose();
            }
        }

        // ---------------------------------------------------------------- 끝 연출

        [Test]
        public void 끝_연출은_1등_자리로_가고_결과_화면_전에_자리_잡는다()
        {
            float grace = BrickConfig.EndGraceTicks * BrickConfig.TickSeconds;
            Assert.LessOrEqual(BrickWallAlive.FinaleSettleSeconds, grace - 1f, "카메라·스포트라이트가 결과 화면(3초) 전에 다 끝난다 — 1초 여유");

            var state = StateWith(4, 0);
            var sound = new Sound();
            var fx = new BrickWallAliveFx(state, sound: sound);
            try
            {
                fx.Start();
                fx.Refresh(1f, 0.02f, 50d);
                Finish(state.Match.Get("p2"), 40);
                state.Match.Restore(BrickPhase.Over, state.Match.StartTick, state.Match.EndTick, state.Match.Version + 1);
                fx.Refresh(2f, 0.02f, 60d);
                Assert.AreEqual(2, fx.FinaleSeat, "1등(완주한 p2) 자리");
                Assert.IsTrue(fx.SpotlightOn);
                Assert.AreEqual(1, sound.Crowd, "환호 한 번");
                Assert.AreEqual(new Vector2(BrickWallAlive.SpotlightConeAlpha, BrickWallAlive.SpotlightDiscAlpha), fx.SpotlightAlpha(2f + grace), "결과 화면 전에 다 켜졌다");
                Assert.Less(fx.SpotlightAlpha(2.1f).x, BrickWallAlive.SpotlightConeAlpha, "천천히 켜진다");
                Assert.LessOrEqual(fx.SpotlightAlpha(2f + 10f).x, 0.3f + 1e-5f, "약하게");
            }
            finally
            {
                fx.Dispose();
            }

            //  판이 끝난 뒤 들어온 사람: 끝 연출 없음.
            var late = StateWith(4, 0);
            late.Match.Restore(BrickPhase.Over, late.Match.StartTick, late.Match.EndTick, late.Match.Version + 1);
            var lateFx = new BrickWallAliveFx(late);
            try
            {
                lateFx.Start();
                lateFx.Refresh(1f, 0.02f, 50d);
                lateFx.Refresh(2f, 0.02f, 60d);
                Assert.AreEqual(-1, lateFx.FinaleSeat);
                Assert.IsFalse(lateFx.SpotlightOn);
            }
            finally
            {
                lateFx.Dispose();
            }
        }

        [Test]
        public void 판이_끝나면_깃발줄과_장대를_거둬_1등_탑을_가리지_않는다()
        {
            //  실제 판(12-06): 장식은 내 자리 쪽만 비워 두어, 끝 카메라가 간 1등 자리 앞을 깃발·장대가 가렸다.
            var state = StateWith(4, 0);
            var decor = new BrickWallArenaDecor(state);
            var fx = new BrickWallAliveFx(state, decor: decor);
            try
            {
                decor.Start();
                fx.Start();
                decor.Refresh();
                fx.Refresh(1f, 0.02f, 50d);
                int Shown(string name)
                {
                    int c = 0;
                    foreach (var r in decor.Root.GetComponentsInChildren<Renderer>(true))
                        if (r.name == name && r.enabled && r.gameObject.activeInHierarchy) c++;
                    return c;
                }
                Assert.Greater(Shown("Pennants"), 0, "양성 대조: 판 중엔 깃발이 있다");
                Assert.Greater(Shown("Pole"), 0, "양성 대조: 판 중엔 장대가 있다");
                Finish(state.Match.Get("p2"), 40);
                state.Match.Restore(BrickPhase.Over, state.Match.StartTick, state.Match.EndTick, state.Match.Version + 1);
                fx.Refresh(2f, 0.02f, 60d);
                decor.Refresh();
                Assert.AreEqual(0, Shown("Pennants"), "깃발 거둠");
                Assert.AreEqual(0, Shown("Pole"), "장대 거둠");
            }
            finally
            {
                fx.Dispose();
                decor.Dispose();
            }
        }

        [TestCase(2, 0, 1)]
        [TestCase(4, 0, 2)]
        [TestCase(4, 1, 2)]
        [TestCase(8, 3, 7)]
        [TestCase(8, 3, 6)]
        public void 끝_카메라는_옮겨_가는_동안_경기장_가운데를_가로지르지_않는다(int n, int mySeat, int firstSeat)
        {
            //  실제 판(12-06): 건너편 1등에게 곧게 옮겨 가자 0.3초쯤 카메라가 가운데 트로피 바로 위에서 바닥을 내려다봤다.
            float minR = float.MaxValue, minUp = 1f;
            for (int i = 0; i <= 30; i++)
            {
                BrickWallCameraPose.PlaceFinale(mySeat, firstSeat, n, BrickWallAlive.FinaleCameraSeconds * i / 30f, out var p, out var r);
                minR = Mathf.Min(minR, new Vector2(p.x, p.z).magnitude);
                minUp = Mathf.Min(minUp, Vector3.Dot(r * Vector3.forward, Vector3.down) < 0.8f ? 1f : 0f);
            }
            Assert.Greater(minR, BrickWallSeats.TowerRadius(n), "카메라는 탑들 바깥을 돈다");
            Assert.AreEqual(1f, minUp, "바닥을 곧장 내려다보지 않는다");
        }

        [TestCase(4, 0, 2)]
        [TestCase(4, 1, 1)]
        [TestCase(8, 3, 6)]
        public void 끝_카메라는_0_9초에_1등_탑_앞에_닿아_머문다(int n, int mySeat, int firstSeat)
        {
            BrickWallCameraPose.PlaceFinale(mySeat, firstSeat, n, 0f, out var p0, out _);
            BrickWallCameraPose.Place(mySeat, n, 0f, out var calm, out _);
            Assert.Less(Vector3.Distance(p0, calm), 1e-4f, "처음은 평소 자리");
            BrickWallCameraPose.PlaceFinale(mySeat, firstSeat, n, BrickWallAlive.FinaleCameraSeconds, out var p1, out var r1);
            BrickWallCameraPose.PlaceFinale(mySeat, firstSeat, n, 2.9f, out var p2, out _);
            Assert.Less(Vector3.Distance(p1, p2), 1e-4f, "0.9초 뒤엔 머문다");
            var go = new GameObject("TestCam");
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.fieldOfView = BrickWallCameraPose.FieldOfView;
                cam.aspect = 2532f / 1170f;
                cam.transform.SetPositionAndRotation(p1, r1);
                var v = cam.WorldToViewportPoint(BrickWallSeats.TowerPos(firstSeat, n) + Vector3.up * BrickWallLayout.PedestalH);
                Assert.Greater(v.z, 0f);
                Assert.That(v.x, Is.InRange(0.3f, 0.7f), "1등 탑이 화면 가운데");
                Assert.That(v.y, Is.InRange(0.3f, 0.7f));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // ---------------------------------------------------------------- 관중

        [Test]
        public void 관중_파도는_출발_자리에서_양쪽으로_돌고_시간이_다하면_멎는다()
        {
            Assert.AreEqual(0f, BrickWallAlive.WaveLift(1f, 0f, -0.1f, 5f), "시작 전");
            Assert.AreEqual(0f, BrickWallAlive.WaveLift(1f, 0f, 5f, 5f), "끝");
            float at = 1f;   //  1초 뒤 머리 = ±2.6 라디안
            Assert.Greater(BrickWallAlive.WaveLift(2.6f, 0f, at, 5f), 0.3f, "한쪽 머리");
            Assert.Greater(BrickWallAlive.WaveLift(-2.6f, 0f, at, 5f), 0.3f, "반대쪽 머리");
            Assert.Less(BrickWallAlive.WaveLift(0f, 0f, at, 5f), 0.01f, "지나간 자리는 내려왔다");

            var state = StateWith(4, 0);
            var decor = new BrickWallArenaDecor(state);
            try
            {
                decor.Start();
                decor.Refresh();
                Assert.Greater(decor.GroupCount, 10);
                decor.StartWave(2, 4, BrickWallAlive.WaveFinaleSeconds, 10f);   //  내 맞은편 자리(뿌리 안 각도 π)
                int far = 0, near = 0;
                for (int g = 0; g < decor.GroupCount; g++)
                {
                    float a = Mathf.Abs(Mathf.Atan2(Mathf.Sin(decor.GroupAngle(g) - Mathf.PI), Mathf.Cos(decor.GroupAngle(g) - Mathf.PI)));
                    float lift = decor.LiftOf(g, 10f);
                    if (a < 0.15f) { near++; Assert.Greater(lift, 0.3f, $"출발 자리 묶음 {g}"); }
                    if (a > 1.2f) { far++; Assert.Less(lift, 0.01f, $"먼 묶음 {g}"); }
                }
                Assert.Greater(near, 0);
                Assert.Greater(far, 0);
                decor.Clap = 0.11f;
                Assert.AreEqual(0.11f, decor.LiftOf(0, 100f), 1e-5f, "박수는 모두 함께");
            }
            finally
            {
                decor.Dispose();
            }
        }

        [Test]
        public void 입장이_시작될_때_관중_환호_한_번_늦게_들어오면_없음()
        {
            const long g = 1000;   //  출발 틱 — 입장은 g−150부터 130틱
            var state = StateWith(3, 0, start: false, gameplayStart: () => g);
            var sound = new Sound();
            var fx = new BrickWallAliveFx(state, sound: sound);
            try
            {
                fx.Start();
                fx.Refresh(0f, 0.02f, g - 300);
                Assert.AreEqual(0, sound.Crowd, "입장 전");
                fx.Refresh(0.1f, 0.02f, g - 140);
                Assert.AreEqual(1, sound.Crowd, "입장 시작");
                fx.Refresh(0.2f, 0.02f, g - 100);
                fx.Refresh(0.3f, 0.02f, g - 300);
                fx.Refresh(0.4f, 0.02f, g - 140);
                Assert.AreEqual(1, sound.Crowd, "판당 한 번");
            }
            finally
            {
                fx.Dispose();
            }

            var lateState = StateWith(3, 0, start: false, gameplayStart: () => g);
            var lateSound = new Sound();
            var late = new BrickWallAliveFx(lateState, sound: lateSound);
            try
            {
                late.Start();
                late.Refresh(0f, 0.02f, g - 80);   //  입장 도중에 처음 봄
                late.Refresh(0.1f, 0.02f, g - 60);
                late.Refresh(0.2f, 0.02f, g + 200);
                Assert.AreEqual(0, lateSound.Crowd, "입장을 처음부터 못 본 사람은 환호 없음");
            }
            finally
            {
                late.Dispose();
            }
        }

        [Test]
        public void 막판이_되면_심장_소리가_나고_긴장이_오른다()
        {
            var state = StateWith(2, 0);
            var sound = new Sound();
            var fx = new BrickWallAliveFx(state, sound: sound);
            try
            {
                fx.Start();
                for (int i = 0; i < 30; i++) fx.Refresh(i * 0.02f, 0.02f, 10d);
                Assert.AreEqual(0, sound.Heart, "남은 40 — 아직");
                Assert.AreEqual(0f, fx.Tension);
                state.Me.Idx = state.Me.Queue.Count - 2;
                for (int i = 0; i < 60; i++) fx.Refresh(1f + i * 0.02f, 0.02f, 10d);
                Assert.AreEqual(3, sound.Heart, "남은 2 — 0.5초마다(1.2초에 세 번)");
                Assert.Greater(fx.Tension, 0.9f);
            }
            finally
            {
                fx.Dispose();
            }
        }

        // ---------------------------------------------------------------- 불씨

        [Test]
        public void 콤보_10부터_깨질_때_망치_자리에_불씨가_오른다()
        {
            var state = StateWith(2, 0);
            var view = new BrickWallTowersView(state);
            try
            {
                view.Start();
                view.Refresh(0f, 0f);
                var me = state.Me;
                Assert.AreEqual(BrickSwipeResult.Hit, BrickMatch.ApplySwipe(me, me.Current.Answer, 5));
                view.Refresh(0.1f, 0f);
                int plain = view.Pieces.LiveOf(BrickWallFx.Kind.Puff);
                me.Streak = 9;
                Assert.AreEqual(BrickSwipeResult.Hit, BrickMatch.ApplySwipe(me, me.Current.Answer, 6));
                view.Refresh(0.2f, 0f);
                Assert.AreEqual(plain * 2 + 3, view.Pieces.LiveOf(BrickWallFx.Kind.Puff), "먼지 + 내 불씨 셋");
                var face = BrickWallLayout.BrickW * 0.5f;
                var toFrame = Matrix4x4.TRS(BrickWallSeats.TowerPos(0, 2), BrickWallLayout.FrameRotation(0, 2), Vector3.one).inverse;
                foreach (var p in view.Pieces.Pieces(BrickWallFx.Kind.Puff))
                    Assert.Greater(Mathf.Abs(toFrame.MultiplyPoint3x4(p.T.position).x) - BrickWallFx.Radius(p), face - 0.05f, "옆면 바깥에서 오른다");
            }
            finally
            {
                view.Dispose();
            }
        }

        [Test]
        public void 장식을_다시_지어도_관중_재질이_새지_않고_숨긴_깃발이_돌아오지_않는다()
        {
            var state = StateWith(4, 0);
            var decor = new BrickWallArenaDecor(state);
            try
            {
                decor.Start();
                decor.Refresh();
                int Crowd() { int c = 0; foreach (var m in Resources.FindObjectsOfTypeAll<Material>()) if (m.name.StartsWith("BrickWall_Crowd")) c++; return c; }
                int before = Crowd();
                Assert.Greater(before, 0, "준비: 관중 재질이 있다");
                decor.FlagsHidden = true;
                typeof(BrickWallArenaDecor).GetField("builtFor", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(decor, -1);
                decor.Refresh();
                Assert.AreEqual(before, Crowd(), "다시 지어도 재질이 늘지 않는다");
                foreach (Transform c in decor.Root.transform)
                    if (c.name == "Pennants" || c.name == "Pole") Assert.IsFalse(c.gameObject.activeSelf, c.name + " 숨김 유지");
            }
            finally
            {
                decor.Dispose();
            }
        }
    }
}
