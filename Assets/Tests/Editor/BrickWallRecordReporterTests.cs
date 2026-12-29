using LOP.TriGrab;
using LOP.TriGrab.Brick;
using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>장독 와장창 개인 기록 — 서버가 확인한 상태만 보고 적는다.</summary>
    public class BrickWallRecordReporterTests
    {
        private sealed class FakeStore : IGameDataStore
        {
            public GameInfo gameInfo { get; set; }
            public string userEntityId { get; set; } = "me";
            public string formerEntityId { get; set; }
            public void Clear() { }
        }

        private static void Strike(BrickMatch m, BrickPlayer p, long tick)
        {
            var c = m.Current(p);
            m.TryStrike(p.EntityId, c.Answer, tick, tick);
        }

        private static BrickPlayer P(int hits, int miss, long doneTick = -1)
            => new BrickPlayer { EntityId = "me", Hits = hits, Miss = miss, DoneTick = doneTick };

        [Test]
        public void 최고_연속은_서버_맞힘이_이어진_최댓값이고_거꾸로_안_간다()
        {
            var t = new BrickWallRecordTracker();
            t.Observe(P(0, 0), 0);
            t.Observe(P(3, 0), 0);
            Assert.AreEqual(3, t.BestStreak);
            t.Observe(P(5, 0), 0);
            Assert.AreEqual(5, t.BestStreak);
            t.Observe(P(5, 1), 0);       //  틀림 — 연속 끊김, 최고는 그대로
            t.Observe(P(6, 1), 0);
            Assert.AreEqual(5, t.BestStreak);
            t.Observe(P(5, 1), 0);       //  낡은 장(숫자가 줄어도) 최고를 못 깎는다
            Assert.AreEqual(5, t.BestStreak);
        }

        [Test]
        public void 한_장에_틀림이_끼면_앞_맞힘을_이어_세지_않는다()
        {
            var t = new BrickWallRecordTracker();
            t.Observe(P(0, 0), 0);
            t.Observe(P(4, 1), 0);
            Assert.AreEqual(0, t.BestStreak);
        }

        [Test]
        public void 정확도는_맞힘_나누기_쓸기이고_쓸기_0번이면_없다()
        {
            var t = new BrickWallRecordTracker();
            t.Observe(P(0, 0), 0);
            Assert.IsNull(t.Accuracy);
            t.Observe(P(7, 1), 0);
            Assert.IsNull(t.Accuracy, "판이 안 끝났고 완주도 아니면 안 적는다");
            t.Observe(P(7, 1), 0, matchOver: true);
            Assert.AreEqual(87.5d, t.Accuracy.Value, 1e-9d);
            var t2 = new BrickWallRecordTracker();
            t2.Observe(P(0, 0), 0);
            t2.Observe(P(9, 1, 500), 0);
            Assert.AreEqual(90d, t2.Accuracy.Value, 1e-9d, "완주하면 판이 안 끝나도 적는다");
        }

        [Test]
        public void 완주_시간은_완주한_장에_한_번만()
        {
            var t = new BrickWallRecordTracker();
            Assert.IsNull(t.Observe(P(3, 0), 100));
            double? sec = t.Observe(P(10, 0, 600), 100);
            Assert.AreEqual(10d, sec.Value, 1e-9d);
            Assert.IsNull(t.Observe(P(10, 0, 600), 100), "두 번째는 없다");
        }

        [Test]
        public void 재접속으로_처음_본_장이_이미_완주면_안_적는다()
        {
            var t = new BrickWallRecordTracker();
            Assert.IsNull(t.Observe(P(10, 0, 600), 100));
            Assert.IsNull(t.Observe(P(10, 0, 600), 100));
            Assert.AreEqual(0, t.BestStreak, "처음 본 장의 누적 맞힘은 이번 스코프가 본 연속이 아니다");
        }

        [Test]
        public void 완주_못_하면_완주_시간이_없다()
        {
            var t = new BrickWallRecordTracker();
            t.Observe(P(1, 0), 100);
            Assert.IsNull(t.Observe(P(2, 1), 100));
        }

        [Test]
        public void 리포터는_서버_상태만_읽어_기록지에_적는다()
        {
            var state = new BrickWallClientState(new FakeStore());
            var m = new BrickMatch(42, 40);
            var me = m.AddPlayer("me");
            m.AddPlayer("other");
            m.Start(0);
            var sheet = new MatchRecordSheet(() => (13, 24), new FakePersonalRecordStore());
            var reporter = new BrickWallRecordReporter(state, sheet);

            state.Apply(BrickWallWire.ToWire(m, 1));
            reporter.Tick();
            long tick = 10;
            for (int i = 0; i < 3; i++) Strike(m, me, tick += 20);
            //  서버에 닿지 않은 내 예측 쓸기는 기록에 안 들어간다.
            state.Apply(BrickWallWire.ToWire(m, tick));
            state.PredictSwipe(state.Match.Current(state.Me).Answer, tick + 1);
            reporter.Tick();

            var outcomes = sheet.Commit();
            var byMetric = new System.Collections.Generic.Dictionary<string, double>();
            foreach (var o in outcomes) byMetric[o.Metric.Id] = o.Value;
            Assert.AreEqual(3d, byMetric[BrickWallRecordMetrics.BestCombo.Id]);
            Assert.IsFalse(byMetric.ContainsKey(BrickWallRecordMetrics.Accuracy.Id), "한 번 치고 나가도 정확도 100%로 굳지 않는다");
            Assert.IsFalse(byMetric.ContainsKey(BrickWallRecordMetrics.FinishTime.Id), "완주 전");
        }

        [Test]
        public void 최고_콤보는_서버가_센_값이다_틀리면_다시_세도_최고는_남는다()
        {
            var state = new BrickWallClientState(new FakeStore());
            var m = new BrickMatch(42, 40);
            var me = m.AddPlayer("me");
            m.Start(0);
            var sheet = new MatchRecordSheet(() => (13, 24), new FakePersonalRecordStore());
            var reporter = new BrickWallRecordReporter(state, sheet);
            for (int i = 0; i < 4; i++) Strike(m, me, 10 + i * 10);
            m.TryStrike("me", 1 - m.Current(me).Answer, 60, 60);
            Strike(m, me, 60 + BrickConfig.StunTicks);
            //  처음 받은 장이 이미 여기까지 와 있어도(재접속) 서버 값이라 그대로 적는다.
            state.Apply(BrickWallWire.ToWire(m, 200));
            reporter.Tick();
            var byMetric = new System.Collections.Generic.Dictionary<string, double>();
            foreach (var o in sheet.Commit()) byMetric[o.Metric.Id] = o.Value;
            Assert.AreEqual(4d, byMetric["brickwall.v5.bestCombo"]);
        }

        [Test]
        public void 판이_끝까지_가면_리포터가_정확도를_적는다()
        {
            var state = new BrickWallClientState(new FakeStore());
            var m = new BrickMatch(42, 40);
            var me = m.AddPlayer("me");
            m.AddPlayer("other");
            m.Start(0);
            var sheet = new MatchRecordSheet(() => (13, 24), new FakePersonalRecordStore());
            var reporter = new BrickWallRecordReporter(state, sheet);
            state.Apply(BrickWallWire.ToWire(m, 1));
            reporter.Tick();
            long tick = 10;
            while (!me.Done) Strike(m, me, tick += 20);
            state.Apply(BrickWallWire.ToWire(m, tick));
            reporter.Tick();
            var byMetric = new System.Collections.Generic.Dictionary<string, double>();
            foreach (var o in sheet.Commit()) byMetric[o.Metric.Id] = o.Value;
            Assert.AreEqual(100d, byMetric[BrickWallRecordMetrics.Accuracy.Id], "양성 대조 — 완주하면 적힌다");
        }

        [Test]
        public void 정확도_글자는_백분율()
        {
            Assert.AreEqual("87.5%", RecordText.Value(BrickWallRecordMetrics.Accuracy, 87.5d));
            Assert.AreEqual("+2.5%", RecordText.Diff(BrickWallRecordMetrics.Accuracy, 90d, 87.5d));
            Assert.AreEqual("-2.5%", RecordText.Diff(BrickWallRecordMetrics.Accuracy, 87.5d, 90d));
        }
    }
}
