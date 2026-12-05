using System.Collections.Generic;
using LOP.TriGrab;
using LOP.TriGrab.Brick;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>벽 허물기 클라 — 상태 받기, 쓸기 큐, 예측 보정, 자리 식.</summary>
    public class BrickWallClientTests
    {
        private sealed class FakeStore : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; } = "me";
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private static BrickMatch ServerMatch(out BrickPlayer serverMe)
        {
            var m = new BrickMatch(42, 40);
            serverMe = m.AddPlayer("me");
            m.AddPlayer("other");
            m.Start(0);
            return m;
        }

        [TestCase(-5f, 5f, 0)]
        [TestCase(-5f, -5f, 1)]
        [TestCase(5f, 5f, 2)]
        [TestCase(5f, -5f, 3)]
        public void DirOf_FourDiagonals(float x, float y, int expected)
        {
            Assert.AreEqual(expected, BrickWallSwipeInput.DirOf(new Vector2(x, y)));
        }

        [Test]
        public void DirFromYaw_MatchesServerTable()
        {
            Assert.AreEqual(0, BrickWallSeats.DirFromYaw(0f));
            Assert.AreEqual(1, BrickWallSeats.DirFromYaw(90f));
            Assert.AreEqual(2, BrickWallSeats.DirFromYaw(180f));
            Assert.AreEqual(3, BrickWallSeats.DirFromYaw(270f));
            Assert.AreEqual(3, BrickWallSeats.DirFromYaw(-90f));
            Assert.AreEqual(0, BrickWallSeats.DirFromYaw(359.6f));
        }

        [Test]
        public void Seats_FaceTower_SeatZeroAtPlusZ()
        {
            var body = BrickWallSeats.BodyPos(0, 4);
            Assert.AreEqual(0f, body.x, 1e-4f);
            Assert.Greater(body.z, BrickWallSeats.TowerPos(0, 4).z);
            Assert.AreEqual(180f, Mathf.Abs(BrickWallSeats.BodyYaw(0, 4)), 1e-3f);
            Assert.AreEqual(3f, BrickWallSeats.TowerRadius(4), 1e-4f);
        }

        [Test]
        public void Apply_BuildsMatchFromWire()
        {
            var state = new BrickWallClientState(new FakeStore());
            var m = ServerMatch(out var s);
            m.TrySwipe("me", s.Current.Answer, 10);
            Assert.IsTrue(state.Apply(BrickWallWire.ToWire(m, 10)));
            Assert.AreEqual(2, state.Match.Players.Count);
            Assert.AreEqual(BrickPhase.Live, state.Match.Phase);
            Assert.AreEqual(10, state.ServerTick);
            Assert.AreEqual(1, state.Me.Idx);
            Assert.AreEqual("me", state.MyEntityId);
        }

        [Test]
        public void Apply_RaisesChanged_AndIgnoresStale()
        {
            var state = new BrickWallClientState(new FakeStore());
            var m = ServerMatch(out _);
            int changed = 0;
            state.Changed += () => changed++;
            Assert.IsTrue(state.Apply(BrickWallWire.ToWire(m, 20)));
            Assert.IsFalse(state.Apply(BrickWallWire.ToWire(m, 10)), "낡은 틱은 버린다");
            Assert.AreEqual(1, changed);
        }

        [Test]
        public void Predict_ThenServer_Reconciles()
        {
            var state = new BrickWallClientState(new FakeStore());
            var m = ServerMatch(out var s);
            state.Apply(BrickWallWire.ToWire(m, 5));

            //  내 화면이 서버보다 앞서 두 번 쓴다(10틱, 22틱)
            int a0 = state.Me.Current.Answer;
            state.PredictSwipe(a0, 10);
            int a1 = state.Me.Current.Answer;
            state.PredictSwipe(a1, 22);
            Assert.AreEqual(2, state.Me.Idx, "예측은 바로 보인다");

            //  서버는 첫 쓸기만 처리한 상태(틱 15) — 둘째는 다시 쓰여야 한다
            m.TrySwipe("me", a0, 10);
            state.Apply(BrickWallWire.ToWire(m, 15));
            Assert.AreEqual(2, state.Me.Idx, "서버 1 + 아직 못 본 쓸기 1");
            Assert.AreEqual(1, state.Match.Get("me").Idx, "서버 사본은 서버 그대로");

            //  서버가 둘째까지 처리한 뒤엔 중복 없이 2
            m.TrySwipe("me", a1, 22);
            state.Apply(BrickWallWire.ToWire(m, 25));
            Assert.AreEqual(2, state.Me.Idx);
        }

        // 클라가 잠깐 멈춰 쓸기가 서버에 늦게 닿는 경우: 그 사이 서버 상태의 틱(110)은 쓸기 틱(104)보다 크지만
        // 서버는 아직 그 입력을 못 봤다(InputTick 100). 깬 벽돌이 되돌아오면 안 된다. 서버가 늦게라도 받아 쓴 틱으로
        // 처리하면 그다음 상태와 예측이 그대로 맞는다.
        [Test]
        public void Predict_LateArrivingSwipe_StaysUntilServerSeesIt()
        {
            var state = new BrickWallClientState(new FakeStore());
            var m = ServerMatch(out var s);
            s.InputTick = 99;
            state.Apply(BrickWallWire.ToWire(m, 100));

            int a0 = state.Me.Current.Answer;
            state.PredictSwipe(a0, 104);
            Assert.AreEqual(1, state.Me.Idx);

            s.InputTick = 100;
            state.Apply(BrickWallWire.ToWire(m, 110));
            Assert.AreEqual(1, state.Me.Idx, "서버가 아직 못 본 쓸기는 다시 얹는다");

            m.TrySwipe("me", a0, 104);
            s.InputTick = 112;
            state.Apply(BrickWallWire.ToWire(m, 112));
            Assert.AreEqual(1, state.Me.Idx, "서버가 받아 처리한 뒤엔 중복 없이 1");
            Assert.AreEqual(104, state.Me.LastTick, "쓴 틱 그대로 - 망치를 두 번 휘두르지 않는다");
        }

        [Test]
        public void Predict_ServerJunkInserted_FixedAtNextState()
        {
            var state = new BrickWallClientState(new FakeStore());
            var m = ServerMatch(out var s);
            state.Apply(BrickWallWire.ToWire(m, 5));
            int answer = state.Me.Current.Answer;
            state.PredictSwipe(answer, 10);
            //  서버는 그 쓸기를 처리한 뒤 방해 벽돌을 끼웠다 — 클라는 모르던 일
            m.TrySwipe("me", answer, 10);
            BrickMatch.InsertJunk(s, 0);
            state.Apply(BrickWallWire.ToWire(m, 12));
            Assert.IsTrue(state.Me.Queue[state.Me.Idx + 1].Junk, "방해 벽돌(지금 칸 바로 다음)이 서버 상태로 바로 들어온다");
            Assert.AreEqual(1, state.Me.Idx);
        }

        [Test]
        public void PredictSwipe_BeforeFirstState_IsIgnored()
        {
            var state = new BrickWallClientState(new FakeStore());
            Assert.DoesNotThrow(() => state.PredictSwipe(0, 3));
            Assert.IsNull(state.Me);
        }

        [Test]
        public void SwipeQueue_TwoInOneTick_SecondNextTick()
        {
            long tick = 10;
            var fired = new List<float>();
            var input = new BrickWallSwipeInput(() => tick, yaw => fired.Add(yaw), _ => true);
            input.Swipe(1);
            input.Swipe(3);
            Assert.AreEqual(new[] { 90f }, fired.ToArray(), "첫 쓸기는 바로");
            input.Release();
            Assert.AreEqual(1, fired.Count, "같은 틱에는 하나만");
            tick = 11;
            input.Release();
            Assert.AreEqual(new[] { 90f, 270f }, fired.ToArray(), "둘째는 다음 틱에");
            tick = 12;
            input.Release();
            Assert.AreEqual(2, fired.Count, "더 보낼 게 없다");
        }

        [Test]
        public void Swipe_WhenCannotSwipe_IsDropped()
        {
            long tick = 10;
            int count = 0;
            bool can = false;
            var input = new BrickWallSwipeInput(() => tick, _ => count++, _ => can);
            input.Swipe(0);
            tick = 11;
            input.Release();
            Assert.AreEqual(0, count, "기절·완주 중엔 안 보낸다");
            can = true;
            tick = 12;
            input.Release();
            Assert.AreEqual(0, count, "버린 쓸기가 되살아나지 않는다");
        }

        private sealed class FakeRoomStore : IRoomDataStore
        {
            public Room room { get; set; }
            public Match match { get; set; }
            public void Clear() { }
        }

        private static FakeRoomStore StoreWithMap(int mapId) => new FakeRoomStore
        {
            match = new Match { rounds = new[] { new MatchRound { index = 0, mapId = mapId } } },
        };

        [Test]
        public void MapIdOf_ReadsCurrentRound()
        {
            Assert.AreEqual(24, TriGrabLifetimeScope.MapIdOf(StoreWithMap(24)));
            Assert.AreEqual(23, TriGrabLifetimeScope.MapIdOf(StoreWithMap(23)));
        }

        [Test]
        public void MapIdOf_NoRounds_LogsErrorAndReturnsZero()
        {
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("맵을 알 수 없다"));
            Assert.AreEqual(0, TriGrabLifetimeScope.MapIdOf(new FakeRoomStore { match = new Match { rounds = new MatchRound[0] } }));
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("맵을 알 수 없다"));
            Assert.AreEqual(0, TriGrabLifetimeScope.MapIdOf(null));
        }

        [Test]
        public void PredictSwipe_Ignored_NotRecorded()
        {
            var state = new BrickWallClientState(new FakeStore());
            var m = ServerMatch(out _);
            state.Apply(BrickWallWire.ToWire(m, 5));
            int wrong = (state.Me.Current.Answer + 1) % 4;
            state.PredictSwipe(wrong, 10);                       // 틀림 → 기절(40틱까지)
            int idx = state.Me.Idx;
            state.PredictSwipe(state.Me.Current.Answer, 12);     // 기절 중 → 무시
            Assert.AreEqual(idx, state.Me.Idx);
            //  서버가 기절 쓸기만 본 상태: 무시된 12틱 쓸기가 되살아나 진행하면 안 된다
            m.TrySwipe("me", wrong, 10);
            state.Apply(BrickWallWire.ToWire(m, 11));
            Assert.AreEqual(idx, state.Me.Idx);
        }

        private static BrickMatch WaitingMatch(out BrickPlayer serverMe)
        {
            var m = new BrickMatch(42, 40);
            serverMe = m.AddPlayer("me");
            m.AddPlayer("other");
            return m;
        }

        [Test]
        public void CanSwipe_WaitingState_OpensAtClientGameplayStartTick()
        {
            long start = 10;
            var state = new BrickWallClientState(new FakeStore(), () => start - BrickConfig.IntroTicks);
            var m = WaitingMatch(out _);
            state.Apply(BrickWallWire.ToWire(m, 3));
            Assert.AreEqual(BrickPhase.Waiting, state.Match.Phase);
            Assert.IsFalse(state.CanSwipe(9), "시작 틱 전");
            Assert.IsTrue(state.CanSwipe(10), "서버 Live 상태가 아직 안 와도 출발 틱부터 열린다");
        }

        [Test]
        public void PredictSwipe_WaitingState_AtStartTick_IsPredictedAndSentThroughInput()
        {
            long tick = 10;
            var fired = new List<float>();
            var state = new BrickWallClientState(new FakeStore(), () => 10 - BrickConfig.IntroTicks);
            var m = WaitingMatch(out _);
            state.Apply(BrickWallWire.ToWire(m, 3));
            var input = new BrickWallSwipeInput(() => tick, y => fired.Add(y), state.CanSwipe);
            int answer = state.Me.Current.Answer;
            input.Swipe(answer);
            Assert.AreEqual(1, fired.Count, "출발 직후 첫 쓸기가 버려지지 않고 나간다");
            state.PredictSwipe(answer, 10);
            Assert.AreEqual(1, state.Me.Idx);
            //  서버가 같은 틱에 Start하고 그 쓸기를 처리하면 같아진다
            m.Start(10);
            m.TrySwipe("me", answer, 10);
            state.Apply(BrickWallWire.ToWire(m, 12));
            Assert.AreEqual(1, state.Me.Idx);
            Assert.AreEqual(1, state.Me.Hits);
        }

        [Test]
        public void CanSwipe_WaitsForIntro_AfterGameplayStartTick()
        {
            var state = new BrickWallClientState(new FakeStore(), () => 10);
            state.Apply(BrickWallWire.ToWire(WaitingMatch(out _), 3));
            Assert.IsFalse(state.CanSwipe(10), "출발 틱엔 아직 입장 연출 중");
            Assert.IsFalse(state.CanSwipe(10 + BrickConfig.IntroTicks - 1));
            Assert.IsTrue(state.CanSwipe(10 + BrickConfig.IntroTicks), "서버가 판을 여는 틱부터");
        }

        [Test]
        public void UnsetGameplayStartTick_NoSwipe_NoPrediction_WarnStillWorks()
        {
            var state = new BrickWallClientState(new FakeStore(), () => long.MaxValue);
            state.Apply(BrickWallWire.ToWire(WaitingMatch(out _), 3));
            Assert.IsFalse(state.CanSwipe(0));
            Assert.IsFalse(state.CanSwipe(long.MaxValue - 1));
            state.PredictSwipe(state.Me.Current.Answer, long.MaxValue - 1);
            Assert.AreEqual(0, state.Me.Idx);
            var none = new BrickWallClientState(new FakeStore(), () => long.MaxValue);
            Assert.IsFalse(none.ShouldWarnNoState(100000), "출발 틱을 모르면 경고 없음");
        }

        [Test]
        public void PredictSwipe_BeforeStartTick_IsIgnored()
        {
            var state = new BrickWallClientState(new FakeStore(), () => 10 - BrickConfig.IntroTicks);
            state.Apply(BrickWallWire.ToWire(WaitingMatch(out _), 3));
            state.PredictSwipe(state.Me.Current.Answer, 9);
            Assert.AreEqual(0, state.Me.Idx);
        }

        [Test]
        public void CanSwipe_FalseAfterOver_AndAtCap_AndNoPredictionThere()
        {
            var state = new BrickWallClientState(new FakeStore(), () => 0 - BrickConfig.IntroTicks);
            var m = ServerMatch(out _);
            state.Apply(BrickWallWire.ToWire(m, 5));
            Assert.IsTrue(state.CanSwipe(BrickConfig.MatchCapTicks - 1), "양성 대조 - 상한 직전");
            Assert.IsFalse(state.CanSwipe(BrickConfig.MatchCapTicks), "상한 틱부터 못 쓴다");
            int idx = state.Me.Idx;
            state.PredictSwipe(state.Me.Current.Answer, BrickConfig.MatchCapTicks);
            Assert.AreEqual(idx, state.Me.Idx);

            m.Tick(BrickConfig.MatchCapTicks);
            Assert.AreEqual(BrickPhase.Over, m.Phase);
            state.Apply(BrickWallWire.ToWire(m, BrickConfig.MatchCapTicks));
            Assert.IsFalse(state.CanSwipe(BrickConfig.MatchCapTicks + 1), "Over 뒤엔 못 쓴다");
        }

        [Test]
        public void Apply_Over_DoesNotReplayUnconfirmedSwipes()
        {
            var state = new BrickWallClientState(new FakeStore(), () => 0 - BrickConfig.IntroTicks);
            var m = ServerMatch(out _);
            state.Apply(BrickWallWire.ToWire(m, 5));
            state.PredictSwipe(state.Me.Current.Answer, 8990);
            Assert.AreEqual(1, state.Me.Idx);
            m.Tick(BrickConfig.MatchCapTicks);
            state.Apply(BrickWallWire.ToWire(m, BrickConfig.MatchCapTicks));
            Assert.AreEqual(0, state.Me.Idx, "서버가 끝난 뒤엔 예측 쓸기가 남지 않는다");
        }

        [Test]
        public void PredictSwipe_IncomingJunkToMe_LandsInServerOrder()
        {
            var state = new BrickWallClientState(new FakeStore(), () => 0 - BrickConfig.IntroTicks);
            var m = ServerMatch(out var s);
            m.Incoming.Add(new BrickIncoming { From = "other", To = "me", Emoji = 0, LandTick = 100 });
            state.Apply(BrickWallWire.ToWire(m, 50));
            int a0 = state.Me.Queue[0].Answer, a1 = state.Me.Queue[1].Answer;
            state.PredictSwipe(a0, 98);
            state.PredictSwipe(a1, 101);

            m.TrySwipe("me", a0, 98);
            m.Tick(100);
            m.TrySwipe("me", a1, 101);
            Assert.AreEqual(s.Idx, state.Me.Idx);
            Assert.AreEqual(s.Queue.Count, state.Me.Queue.Count, "방해 벽돌이 하나 끼었다");
            for (int i = 0; i < s.Queue.Count; i++) Assert.AreEqual(s.Queue[i].Junk, state.Me.Queue[i].Junk, "자리 " + i);

            //  서버 상태가 와서 다시 맞춰도 같은 자리
            state.Apply(BrickWallWire.ToWire(m, 90));
            Assert.AreEqual(s.Queue.Count, state.Me.Queue.Count);
        }

        [Test]
        public void ShouldWarnNoState_OnlyOnce_AfterFiveSecondsPastStart_WithoutAnyState()
        {
            var state = new BrickWallClientState(new FakeStore(), () => 100 - BrickConfig.IntroTicks);
            Assert.IsFalse(state.ShouldWarnNoState(100 + 249));
            Assert.IsTrue(state.ShouldWarnNoState(100 + 250));
            Assert.IsFalse(state.ShouldWarnNoState(100 + 251), "한 번만");
            var got = new BrickWallClientState(new FakeStore(), () => 100 - BrickConfig.IntroTicks);
            got.Apply(BrickWallWire.ToWire(WaitingMatch(out _), 3));
            Assert.IsFalse(got.ShouldWarnNoState(100 + 1000), "상태를 받았으면 경고 없음");
        }

        private static (BrickWallPredictSystem sys, BrickWallClientState state, GameFramework.World.EntityRegistry reg,
            PlayerContext ctx, List<float> fired, System.Func<long> tickRef) MakeSystem(long[] tick)
        {
            var state = new BrickWallClientState(new FakeStore());
            var m = ServerMatch(out _);
            state.Apply(BrickWallWire.ToWire(m, 5));
            var reg = new GameFramework.World.EntityRegistry();
            var ctx = new PlayerContext { entityId = "me" };
            var fired = new List<float>();
            var input = new BrickWallSwipeInput(() => tick[0], y => fired.Add(y), state.CanSwipe);
            return (new BrickWallPredictSystem(state, input, ctx, reg), state, reg, ctx, fired, () => tick[0]);
        }

        private static void AddBody(GameFramework.World.EntityRegistry reg, bool fire, float yaw)
        {
            var e = new GameFramework.World.Entity("me");
            var buf = new InputBuffer { Current = new InputCommand { Fire = fire, AimYaw = yaw } };
            e.Add(buf);
            reg.Add(e);
        }

        [Test]
        public void PredictSystem_FireWithYaw270_PredictsDir3AtTick()
        {
            var tick = new long[] { 10 };
            var (sys, state, reg, _, _, _) = MakeSystem(tick);
            AddBody(reg, true, 270f);
            int expected = state.Me.Current.Answer;
            sys.Tick(10, 0.02f);
            Assert.AreEqual(1, state.Me.Hits + state.Me.Miss, "쓸기가 반영됐다");
            Assert.AreEqual(3, state.Me.LastDir);
            Assert.AreEqual(10, state.Me.LastTick);
            Assert.AreEqual(expected == 3, state.Me.LastOk);
        }

        [Test]
        public void PredictSystem_NoFire_NoPrediction_AndMissingEntityDoesNotThrow()
        {
            var tick = new long[] { 10 };
            var (sys, state, reg, ctx, _, _) = MakeSystem(tick);
            Assert.DoesNotThrow(() => sys.Tick(10, 0.02f), "몸이 아직 없다");
            AddBody(reg, false, 270f);
            sys.Tick(10, 0.02f);
            Assert.AreEqual(-1, state.Me.LastDir);
            ctx.entityId = null;
            Assert.DoesNotThrow(() => sys.Tick(11, 0.02f));
        }

        [Test]
        public void PredictSystem_ReleasesSwipeQueue()
        {
            var tick = new long[] { 10 };
            var (sys, state, reg, _, fired, _) = MakeSystem(tick);
            var input = (BrickWallSwipeInput)typeof(BrickWallPredictSystem)
                .GetField("swipeInput", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(sys);
            input.Swipe(1);
            input.Swipe(2);
            Assert.AreEqual(1, fired.Count);
            tick[0] = 11;                    // 다음 입력 틱
            sys.Tick(10, 0.02f);             // 틱 끝에서 큐를 비운다
            Assert.AreEqual(new[] { 90f, 180f }, fired.ToArray());
        }
    }
}
