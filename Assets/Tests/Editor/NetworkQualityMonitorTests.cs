using System;
using GameFramework.Netcode;
using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>연결 상태 모니터: 받은 신호를 판정에 제대로 넘기는가, 폰 멈칫을 네트워크로 오해하지 않는가, 판이 끝나면 Mirror 구독을 푸는가.</summary>
    public class NetworkQualityMonitorTests
    {
        private double now;
        private double snapClockOffset;   // 스냅샷 시계(Time.time)는 긴 프레임마다 실제 시간보다 뒤처진다
        private double frameDelta;
        private Action<double> subscribed;
        private Action<double> unsubscribed;
        private SnapshotArrivalStats snapshots;
        private double rtt;
        private bool playing;

        private double SnapNow => now - snapClockOffset;

        private NetworkQualityMonitor Make(double rttSeconds = 0.06)
        {
            now = 0;
            snapClockOffset = 0;
            frameDelta = 0.016;
            rtt = rttSeconds;
            playing = true;
            subscribed = null;
            unsubscribed = null;
            snapshots = new SnapshotArrivalStats();
            return new NetworkQualityMonitor(
                new NetworkQualityJudge(NetworkQualityThresholds.Default), snapshots,
                () => rtt, cb => subscribed = cb, cb => unsubscribed = cb,
                () => now, () => SnapNow, () => frameDelta, () => playing, () => 0.02, devDiagnostics: false);
        }

        //  스냅샷이 0.02초마다 고르게 오는 판을 t=0~4까지 돌린다(첫 스냅샷 뒤 유예 3초가 지남).
        private void RunSteady(NetworkQualityMonitor m, double until = 4)
        {
            long tick = 1;
            for (; now <= until + 1e-9; now += 0.02)
            {
                snapshots.Record(tick++, SnapNow);
                m.Tick();
            }
            now -= 0.02;
            lastTick = tick;
        }

        private long lastTick;

        [Test]
        public void RttSamples_FeedJitter()
        {
            var m = Make();
            RunSteady(m);
            subscribed(0.05);
            now += 0.1;
            subscribed(0.15);
            m.Tick();
            Assert.AreEqual(NetworkQualityLevel.Warning, m.Level);
            Assert.AreEqual(NetworkQualityCause.PingJitter, m.Causes);
        }

        [Test]
        public void TimingWindow_IsForwarded()
        {
            var m = Make();
            RunSteady(m);
            m.OnTimingWindow(6, 0, 0);
            m.Tick();
            Assert.AreEqual(NetworkQualityLevel.Critical, m.Level);
            Assert.AreEqual(NetworkQualityCause.InputLate, m.Causes);
        }

        [Test]
        public void NoSnapshotYet_NoJudging()
        {
            var m = Make(rttSeconds: 0.5);
            now = 10;
            m.OnTimingWindow(9, 9, 9);
            m.Tick();
            Assert.AreEqual(NetworkQualityLevel.None, m.Level);
        }

        [Test]
        public void SteadyGame_StaysNone()
        {
            var m = Make();
            RunSteady(m, until: 10);
            Assert.AreEqual(NetworkQualityLevel.None, m.Level);
        }

        //  리뷰 #1: 스냅샷은 Time.time으로 기록된다. 판정 시계(unscaled)로 물으면 두 시계가 벌어진 뒤 "최근 1초"가 늘 비어 있었다.
        [Test]
        public void SnapshotGap_UsesSnapshotClock_EvenWhenClocksDiverge()
        {
            var m = Make();
            snapClockOffset = 5;   // 로딩 때 긴 프레임으로 Time.time이 5초 뒤처졌다
            RunSteady(m);
            now += 0.3;            // 0.3초 늦게 다음 스냅샷
            snapshots.Record(lastTick, SnapNow);
            m.Tick();
            Assert.AreEqual(NetworkQualityLevel.Critical, m.Level);
            Assert.AreEqual(NetworkQualityCause.IncomingLate, m.Causes);
        }

        //  리뷰 #2: 스냅샷이 아예 끊기면 새 간격이 안 생긴다 — 끊긴 채 시간이 흐르는 것만으로 올라가야 한다.
        [Test]
        public void Silence_RaisesIncoming()
        {
            var m = Make();
            RunSteady(m);
            now += 0.12;
            m.Tick();
            Assert.AreEqual(NetworkQualityLevel.Warning, m.Level);
            now += 0.2;
            m.Tick();
            Assert.AreEqual(NetworkQualityLevel.Critical, m.Level);
            Assert.AreEqual(NetworkQualityCause.IncomingLate, m.Causes);
        }

        //  판이 끝나면 서버가 스냅샷을 멈춘다 — 결과 화면 전에 빨간 아이콘이 뜨면 안 된다.
        [Test]
        public void AlertVisible_ComesFromJudge()
        {
            var m = Make();
            RunSteady(m);
            m.OnTimingWindow(7, 7, 0);
            m.Tick();
            Assert.AreEqual(NetworkQualityLevel.Critical, m.Level);
            Assert.IsFalse(m.AlertVisible, "짧은 끊김 한 번");
            m.OnTimingWindow(25, 25, 0);
            m.Tick();
            Assert.IsTrue(m.AlertVisible);
        }

        [Test]
        public void MatchOver_SilenceIsNotNetwork()
        {
            var m = Make();
            RunSteady(m);
            playing = false;
            now += 1.0;
            m.Tick();
            Assert.AreEqual(NetworkQualityLevel.None, m.Level);
        }

        //  리뷰 #3: 폰이 한 프레임 멈추면(GC 등) 그 사이 스냅샷이 몰려 간격이 커 보인다 — 네트워크가 아니다.
        [Test]
        public void FrameHitch_IsNotNetwork()
        {
            var m = Make();
            RunSteady(m);
            frameDelta = 0.2;      // 이 프레임은 0.2초 걸렸다
            now += 0.2;
            snapshots.Record(lastTick, SnapNow);
            m.Tick();
            frameDelta = 0.016;
            Assert.AreEqual(NetworkQualityLevel.None, m.Level);
        }

        [Test]
        public void RttSample_DuringFrameHitch_IsIgnored()
        {
            var m = Make();
            RunSteady(m);
            subscribed(0.05);
            frameDelta = 0.3;
            now += 0.1;
            subscribed(0.4);       // 멈춘 프레임에 받은 퐁 — 멈춘 만큼 부풀었다
            frameDelta = 0.016;
            m.Tick();
            Assert.AreEqual(NetworkQualityLevel.None, m.Level);
        }

        //  폰이 멈춘 동안은 입력도 못 보낸다 — 그때 늦은 입력은 네트워크가 아니다.
        [Test]
        public void LateInput_AfterFrameHitch_IsNotNetwork()
        {
            var m = Make();
            RunSteady(m);
            frameDelta = 0.3;
            now += 0.02;
            snapshots.Record(lastTick++, SnapNow);
            m.Tick();
            frameDelta = 0.016;
            now += 0.5;
            snapshots.Record(lastTick++, SnapNow - 0.48);
            snapshots.Record(lastTick++, SnapNow);
            m.OnTimingWindow(14, 14, 0);
            Assert.AreEqual(NetworkQualityCause.None, CausesAfterTick(m) & NetworkQualityCause.InputLate);
        }

        [Test]
        public void SmallHitch_DoesNotHideLargeLateness()
        {
            var m = Make();
            RunSteady(m);
            frameDelta = 0.065;
            now += 0.02;
            m.Tick();
            frameDelta = 0.016;
            m.OnTimingWindow(14, 14, 14);
            Assert.AreEqual(NetworkQualityCause.InputLate, CausesAfterTick(m) & NetworkQualityCause.InputLate);
        }

        [Test]
        public void LongFreeze_InflatedAverage_IsNotHighPing()
        {
            var m = Make();
            RunSteady(m);
            subscribed(0.02);
            frameDelta = 4;
            now += 4;
            rtt = 0.4;             // Mirror 평균은 멈춘 동안 묵은 퐁을 이미 먹었다
            subscribed(4);
            snapshots.Record(lastTick++, SnapNow);
            m.Tick();
            frameDelta = 0.016;
            Assert.AreEqual(NetworkQualityCause.None, CausesAfterTick(m) & NetworkQualityCause.HighPing);
        }

        //  멈춤 뒤 남은 표본 하나만 보고 "핑 높음"이 떴다(12-25: 271ms 하나).
        [Test]
        public void OneSampleAfterHitch_IsNotEnoughForHighPing()
        {
            var m = Make();
            RunSteady(m);
            frameDelta = 0.4;
            now += 0.4;
            snapshots.Record(lastTick++, SnapNow);
            m.Tick();
            frameDelta = 0.016;
            now += 0.5;
            subscribed(0.271);
            Assert.AreEqual(NetworkQualityCause.None, CausesAfterTick(m) & NetworkQualityCause.HighPing);
        }

        [Test]
        public void SinglePingSpike_IsNotJitter()
        {
            var m = Make();
            RunSteady(m);
            for (int i = 0; i < 30; i++) subscribed(i == 15 ? 0.3 : 0.02);
            Assert.AreEqual(NetworkQualityCause.None, CausesAfterTick(m) & NetworkQualityCause.PingJitter);
        }

        [Test]
        public void RepeatedPingSpikes_AreJitter()
        {
            var m = Make();
            RunSteady(m);
            for (int i = 0; i < 30; i++) subscribed(i % 5 == 0 ? 0.13 : 0.02);
            Assert.AreEqual(NetworkQualityCause.PingJitter, CausesAfterTick(m) & NetworkQualityCause.PingJitter);
        }

        private static NetworkQualityCause CausesAfterTick(NetworkQualityMonitor m)
        {
            m.Tick();
            return m.Causes;
        }

        //  로딩 때 멈춘 프레임에 받은 퐁이 평균 핑을 부풀려, 실제 20ms인데 판 시작에 경고가 떴다.
        [Test]
        public void InflatedAverage_WithCleanSamples_IsNotHighPing()
        {
            var m = Make(rttSeconds: 0.4);
            long tick = 1;
            for (; now <= 4; now += 0.02)
            {
                if (tick % 5 == 0) subscribed(0.02);
                snapshots.Record(tick++, SnapNow);
                m.Tick();
            }
            Assert.AreEqual(NetworkQualityLevel.None, m.Level);
        }

        [Test]
        public void CleanSamplesHigh_IsHighPing()
        {
            var m = Make(rttSeconds: 0.02);
            long tick = 1;
            for (; now <= 4; now += 0.02)
            {
                if (tick % 5 == 0) subscribed(0.2);
                snapshots.Record(tick++, SnapNow);
                m.Tick();
            }
            Assert.AreEqual(NetworkQualityCause.HighPing, m.Causes);
        }

        //  접속할 때 Mirror가 자기 값을 초기화한다. 그때 구독까지 지워져 "핑 흔들림"이 한 번도 안 재졌다.
        [Test]
        public void MirrorReset_KeepsRttSubscribers()
        {
            Action<double> cb = _ => { };
            Mirror.NetworkTime.OnRttSample += cb;
            try
            {
                Mirror.NetworkTime.ResetStatics();
                var field = typeof(Mirror.NetworkTime).GetField("OnRttSample", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                var current = (Delegate)field.GetValue(null);
                Assert.IsNotNull(current);
                CollectionAssert.Contains(current.GetInvocationList(), cb);
            }
            finally
            {
                Mirror.NetworkTime.OnRttSample -= cb;
            }
        }

        //  멈춘 프레임 바로 다음 프레임에 도착한 퐁도 멈춘 시간을 품고 있다(12-25 측정: 편차 1272ms).
        [Test]
        public void RttSample_ArrivingAfterHitch_ButSentBefore_IsIgnored()
        {
            var m = Make();
            RunSteady(m);
            subscribed(0.05);
            frameDelta = 0.4;
            now += 0.02;
            m.Tick();
            frameDelta = 0.016;
            now += 0.03;
            subscribed(0.45);
            m.Tick();
            Assert.AreEqual(NetworkQualityCause.None, m.Causes & (NetworkQualityCause.PingJitter | NetworkQualityCause.HighPing));
        }

        [Test]
        public void RttSample_SentAfterHitch_Counts()
        {
            var m = Make();
            RunSteady(m);
            frameDelta = 0.4;
            now += 0.02;
            m.Tick();
            frameDelta = 0.016;
            now += 0.5;
            subscribed(0.05);
            subscribed(0.3);
            m.Tick();
            Assert.AreNotEqual(NetworkQualityCause.None, m.Causes & NetworkQualityCause.PingJitter);
        }

        [Test]
        public void Dispose_UnsubscribesRttSample()
        {
            var m = Make();
            var cb = subscribed;
            m.Dispose();
            Assert.AreSame(cb, unsubscribed);
        }

        [Test]
        public void SnapshotConstructor_IsTheInjectionPoint()
        {
            var ctor = typeof(NetworkQualityMonitor).GetConstructor(new[] { typeof(SnapshotArrivalStats), typeof(GameFramework.Runner.IRunner), typeof(LeadState) });
            Assert.IsNotNull(ctor);
            Assert.IsTrue(ctor.IsDefined(typeof(VContainer.InjectAttribute), false), "생성자가 둘 — [Inject]가 없으면 VContainer가 Func 쪽을 고른다");
        }

        [Test]
        public void RttMs_FromAverage()
        {
            var m = Make(rttSeconds: 0.0594);
            Assert.AreEqual(59.4, m.RttMs, 1e-9);
        }

        [Test]
        public void FormatLog_Shape()
        {
            Assert.AreEqual("[NetQuality] 경고 원인=InputLate rtt=59 jitter=12 snapMax=40 maxD=3 prune=0 frameHitch=0",
                NetworkQualityMonitor.FormatLog(NetworkQualityLevel.Warning, NetworkQualityCause.InputLate, 59.4, 12.2, 40, 3, 0, 0));
            StringAssert.StartsWith("[NetQuality] 정상 원인=None",
                NetworkQualityMonitor.FormatLog(NetworkQualityLevel.None, NetworkQualityCause.None, 60, 5, 20, -2, 0, 2));
        }
    }
}
