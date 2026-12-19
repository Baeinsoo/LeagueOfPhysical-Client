using System;
using GameFramework.Netcode;
using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>연결 상태 모니터: 받은 신호를 판정에 제대로 넘기는가, 판이 끝나면 Mirror 구독을 푸는가.</summary>
    public class NetworkQualityMonitorTests
    {
        private double now;
        private Action<double> subscribed;
        private Action<double> unsubscribed;
        private SnapshotArrivalStats snapshots;

        private NetworkQualityMonitor Make(double rtt = 0.06)
        {
            now = 0;
            subscribed = null;
            unsubscribed = null;
            snapshots = new SnapshotArrivalStats();
            return new NetworkQualityMonitor(
                new NetworkQualityJudge(NetworkQualityThresholds.Default), snapshots,
                () => rtt, cb => subscribed = cb, cb => unsubscribed = cb, () => now, devDiagnostics: false);
        }

        //  첫 스냅샷을 t=0에 받게 하고, 유예(3초)가 지난 시각으로 옮긴다.
        private void StartAndPassGrace(NetworkQualityMonitor m)
        {
            snapshots.Record(1, 0);
            m.Tick();
            now = 4;
        }

        [Test]
        public void RttSamples_FeedJitter()
        {
            var m = Make();
            StartAndPassGrace(m);
            Assert.IsNotNull(subscribed, "생성할 때 순간 핑을 구독한다");
            subscribed(0.05);
            now = 4.1;
            subscribed(0.15);
            m.Tick();
            Assert.AreEqual(NetworkQualityLevel.Warning, m.Level);
            Assert.AreEqual(NetworkQualityCause.PingJitter, m.Causes);
        }

        [Test]
        public void TimingWindow_IsForwarded()
        {
            var m = Make();
            StartAndPassGrace(m);
            m.OnTimingWindow(5, 0, 0);
            m.Tick();
            Assert.AreEqual(NetworkQualityLevel.Critical, m.Level);
            Assert.AreEqual(NetworkQualityCause.InputLate, m.Causes);
        }

        [Test]
        public void NoSnapshotYet_NoJudging()
        {
            var m = Make(rtt: 0.5);
            now = 10;
            m.OnTimingWindow(9, 9, 9);
            m.Tick();
            Assert.AreEqual(NetworkQualityLevel.None, m.Level);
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
            var ctor = typeof(NetworkQualityMonitor).GetConstructor(new[] { typeof(SnapshotArrivalStats) });
            Assert.IsNotNull(ctor);
            Assert.IsTrue(ctor.IsDefined(typeof(VContainer.InjectAttribute), false), "생성자가 둘 — [Inject]가 없으면 VContainer가 Func 쪽을 고른다");
        }

        [Test]
        public void RttMs_FromAverage()
        {
            var m = Make(rtt: 0.0594);
            Assert.AreEqual(59.4, m.RttMs, 1e-9);
        }

        [Test]
        public void FormatLog_Shape()
        {
            Assert.AreEqual("[NetQuality] 경고 원인=InputLate rtt=59 jitter=12 snapMax=40 frameHitch=0",
                NetworkQualityMonitor.FormatLog(NetworkQualityLevel.Warning, NetworkQualityCause.InputLate, 59.4, 12.2, 40, 0));
            StringAssert.StartsWith("[NetQuality] 정상 원인=None",
                NetworkQualityMonitor.FormatLog(NetworkQualityLevel.None, NetworkQualityCause.None, 60, 5, 20, 2));
        }
    }
}
