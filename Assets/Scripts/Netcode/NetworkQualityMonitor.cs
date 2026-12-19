using System;
using System.Collections.Generic;
using GameFramework.Netcode;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 연결 상태를 판정해 들고 있는 곳(게임 스코프). 이미 들어오는 신호를 모은다 — 서버의 입력 타이밍 창(핸들러가
    /// <see cref="OnTimingWindow"/>로 넘김), 스냅샷 도착 간격, Mirror 핑. 판정 규칙은 GameFramework <see cref="NetworkQualityJudge"/>.
    /// 오른쪽 위 아이콘(<c>NetworkIndicatorView</c>)과 디버그 HUD가 읽는다. spec 2026-12-19-network-quality-indicator.
    /// </summary>
    public sealed class NetworkQualityMonitor : ITickable, IDisposable
    {
        private const double FrameHitchSeconds = 0.06;
        private const double FrameHitchWindowSeconds = 5;

#if UNITY_EDITOR
        /// <summary>에디터 전용 — 화면 확인(매크로)에서 아이콘을 강제로 띄운다. null이면 실제 판정.</summary>
        public static NetworkQualityLevel? ForceLevelForTest;
#endif

        private readonly NetworkQualityJudge judge;
        private readonly SnapshotArrivalStats snapshots;
        private readonly Func<double> rtt;
        private readonly Action<Action<double>> unsubscribeRtt;
        private readonly Func<double> now;
        private readonly bool devDiagnostics;
        private readonly Action<double> onRttSample;
        private readonly Queue<double> frameHitches = new Queue<double>();
        private bool begun;
        private NetworkQualityLevel loggedLevel;

        [Inject]
        public NetworkQualityMonitor(SnapshotArrivalStats snapshots)
            : this(new NetworkQualityJudge(NetworkQualityThresholds.Default), snapshots,
                () => Mirror.NetworkTime.rtt,
                cb => Mirror.NetworkTime.OnRttSample += cb,
                cb => Mirror.NetworkTime.OnRttSample -= cb,
                () => Time.unscaledTimeAsDouble,
                devDiagnostics: UnityEngine.Application.isEditor || Debug.isDebugBuild)
        {
        }

        public NetworkQualityMonitor(NetworkQualityJudge judge, SnapshotArrivalStats snapshots, Func<double> rtt,
            Action<Action<double>> subscribeRtt, Action<Action<double>> unsubscribeRtt, Func<double> now, bool devDiagnostics)
        {
            this.judge = judge;
            this.snapshots = snapshots;
            this.rtt = rtt;
            this.unsubscribeRtt = unsubscribeRtt;
            this.now = now;
            this.devDiagnostics = devDiagnostics;
            onRttSample = sample => Samples.Add(this.now(), sample);
            subscribeRtt(onRttSample);
        }

        public NetworkQualityLevel Level
        {
            get
            {
#if UNITY_EDITOR
                if (ForceLevelForTest.HasValue) return ForceLevelForTest.Value;
#endif
                return judge.Level;
            }
        }

        public NetworkQualityCause Causes
        {
            get
            {
#if UNITY_EDITOR
                if (ForceLevelForTest.HasValue && ForceLevelForTest.Value != NetworkQualityLevel.None) return NetworkQualityCause.InputLate;
#endif
                return judge.Causes;
            }
        }

        public double RttMs => rtt() * 1000;

        /// <summary>최근 10초 순간 핑(초). 디버그 HUD 그래프가 읽는다.</summary>
        public RttSampleWindow Samples { get; } = new RttSampleWindow();

        /// <summary>최근 5초 안 0.06초 넘게 걸린 프레임 수. 개발 빌드가 아니면 늘 0.</summary>
        public int FrameHitchesLast5s => frameHitches.Count;

        public void OnTimingWindow(int maxD, int pruneCount, int seqGapCount) => judge.OnTimingWindow(now(), maxD, pruneCount, seqGapCount);

        public void Tick()
        {
            double t = now();
            if (begun == false && snapshots.LatestTick >= 0)
            {
                judge.Begin(t);
                begun = true;
            }
            double jitter = Samples.StdDev(t);
            double snapMax = snapshots.RecentMaxInterval(t);
            judge.Update(t, rtt(), jitter, snapMax, snapshots.AverageInterval);

            if (devDiagnostics == false)
            {
                return;
            }
            CountFrameHitch(t);
            if (judge.Level != loggedLevel)
            {
                loggedLevel = judge.Level;
                Debug.LogWarning(FormatLog(judge.Level, judge.Causes, RttMs, jitter * 1000, snapMax * 1000, frameHitches.Count));
            }
        }

        public void Dispose() => unsubscribeRtt(onRttSample);

        public static string FormatLog(NetworkQualityLevel level, NetworkQualityCause causes, double rttMs, double jitterMs, double snapMaxMs, int hitches)
        {
            string name = level switch
            {
                NetworkQualityLevel.Warning => "경고",
                NetworkQualityLevel.Critical => "심각",
                _ => "정상",
            };
            return $"[NetQuality] {name} 원인={causes} rtt={Math.Round(rttMs)} jitter={Math.Round(jitterMs)} snapMax={Math.Round(snapMaxMs)} frameHitch={hitches}";
        }

        private void CountFrameHitch(double t)
        {
            if (Time.unscaledDeltaTime > FrameHitchSeconds)
            {
                frameHitches.Enqueue(t);
            }
            while (frameHitches.Count > 0 && frameHitches.Peek() < t - FrameHitchWindowSeconds)
            {
                frameHitches.Dequeue();
            }
        }
    }
}
