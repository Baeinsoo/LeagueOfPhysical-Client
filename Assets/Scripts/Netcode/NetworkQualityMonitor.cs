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
    /// 화면 가운데 위 경고(<c>NetworkIndicatorView</c>)와 디버그 HUD가 읽는다. spec 2026-12-19-network-quality-indicator.
    /// <para>폰이 한 프레임 멈추면(GC 등) 그 사이 스냅샷·퐁이 몰려 네트워크가 흔들린 것처럼 보인다. 프레임 멈칫은 네트워크가
    /// 아니므로(spec §1) 최근 가장 긴 프레임만큼 스냅샷 간격에서 빼고, 오가는 사이 폰이 멈춘 핑은 높음·흔들림 계산에서 뺀다.</para>
    /// </summary>
    public sealed class NetworkQualityMonitor : ITickable, IDisposable
    {
        private const double FrameHitchSeconds = 0.06;
        private const double FrameHitchCountSeconds = 5;
        private const double FrameHitchDiscountSeconds = 1;

        private readonly NetworkQualityJudge judge;
        private readonly SnapshotArrivalStats snapshots;
        private readonly Func<double> rtt;
        private readonly Action<Action<double>> unsubscribeRtt;
        private readonly Func<double> now;
        private readonly Func<double> snapshotNow;
        private readonly Func<double> frameDelta;
        private readonly Func<bool> playing;
        private readonly Func<double> tickSeconds;
        private readonly bool devDiagnostics;
        private readonly Action<double> onRttSample;
        private readonly Queue<(double time, double delta)> frameHitches = new Queue<(double, double)>();
        private readonly RttSampleWindow judgedSamples = new RttSampleWindow();
        private bool begun;
        private NetworkQualityLevel loggedLevel;
        private NetworkQualityCause loggedCauses;
        private int lastMaxD;
        private int lastPrune;
        private readonly NetStatSecond stat;

        [Inject]
        public NetworkQualityMonitor(SnapshotArrivalStats snapshots, GameFramework.Runner.IRunner runner, LeadState lead)
            : this(new NetworkQualityJudge(NetworkQualityThresholds.Default), snapshots,
                () => Mirror.NetworkTime.rtt,
                cb => Mirror.NetworkTime.OnRttSample += cb,
                cb => Mirror.NetworkTime.OnRttSample -= cb,
                () => Time.unscaledTimeAsDouble,
                //  스냅샷은 GameEntityMessageHandler가 Time.timeAsDouble로 기록한다 — 같은 시계로 물어야 한다(긴 프레임마다 두 시계가 벌어진다).
                () => Time.timeAsDouble,
                () => Time.unscaledDeltaTime,
                () => runner.gameState == GameFramework.Runner.RunnerState.Playing,
                () => runner.tickUpdater?.interval ?? 0,
                devDiagnostics: UnityEngine.Application.isEditor || Debug.isDebugBuild,
                stat: Debug.isDebugBuild ? new NetStatSecond(NetDiagFileLog.Stat, () => lead.AheadMargin, () => NetworkKind(UnityEngine.Application.internetReachability)) : null)
        {
        }

        public NetworkQualityMonitor(NetworkQualityJudge judge, SnapshotArrivalStats snapshots, Func<double> rtt,
            Action<Action<double>> subscribeRtt, Action<Action<double>> unsubscribeRtt,
            Func<double> now, Func<double> snapshotNow, Func<double> frameDelta, Func<bool> playing, Func<double> tickSeconds,
            bool devDiagnostics, NetStatSecond stat = null)
        {
            this.judge = judge;
            this.snapshots = snapshots;
            this.rtt = rtt;
            this.unsubscribeRtt = unsubscribeRtt;
            this.now = now;
            this.snapshotNow = snapshotNow;
            this.frameDelta = frameDelta;
            this.playing = playing;
            this.tickSeconds = tickSeconds;
            this.devDiagnostics = devDiagnostics;
            this.stat = stat;
            onRttSample = OnRttSample;
            subscribeRtt(onRttSample);
        }

        public NetworkQualityLevel Level => judge.Level;

        public NetworkQualityCause Causes => judge.Causes;

        /// <summary>플레이어 화면에 연결 경고를 보일까(짧은 끊김 한 번은 아니다).</summary>
        public bool AlertVisible => judge.AlertVisible;

        public double RttMs => rtt() * 1000;

        /// <summary>최근 10초 순간 핑(초). 디버그 HUD 그래프가 읽는다. 멈춘 프레임에 받은 것도 그래프엔 들어간다(흔들림 판정에서만 뺀다).</summary>
        public RttSampleWindow Samples { get; } = new RttSampleWindow();

        /// <summary>최근 5초 안 0.06초 넘게 걸린 프레임 수.</summary>
        public int FrameHitchesLast5s => frameHitches.Count;

        public void OnTimingWindow(int maxD, int pruneCount, int seqGapCount)
        {
            lastMaxD = maxD;
            lastPrune = pruneCount;
            stat?.AddTimingWindow(maxD, pruneCount, seqGapCount);
            //  폰이 멈추면 입력도 못 보낸다 — 멈춘 만큼은 네트워크 탓이 아니다.
            judge.OnTimingWindow(now(), maxD, pruneCount, seqGapCount, HitchTicks(now()));
        }

        public void Tick()
        {
            double t = now();
            RecordFrameHitch(t);
            if (begun == false && snapshots.LatestTick >= 0)
            {
                judge.Begin(t);
                begun = true;
            }

            double st = snapshotNow();
            double incoming = Math.Max(snapshots.RecentMaxInterval(st), snapshots.SinceLastArrival(st));
            double rawIncoming = incoming;
            incoming = Math.Max(0, incoming - RecentLongestFrame(t));
            double jitter = judgedSamples.StdDev(t);
            double judgedPing = rtt();
            if (playing())
            {
                //  Mirror 평균은 로딩 때 멈춘 프레임의 퐁까지 섞여 한동안 부풀어 있다 — 멈춘 프레임을 뺀 표본이 있으면 그걸로 본다.
                //  거른 표본이 모자란데 최근에 멈췄다면 그 평균도 못 믿는다 — 핑으로는 판정하지 않는다.
                double clean = judgedSamples.Mean(t);
                judgedPing = clean >= 0 ? clean : frameHitches.Count > 0 ? 0 : rtt();
                judge.Update(t, judgedPing, jitter, incoming, snapshots.AverageInterval);
            }
            else
            {
                //  판이 끝나면 서버가 스냅샷을 멈춘다 — 그 조용함은 연결 탓이 아니다. 새 신호 없이 단계만 내려가게 한다.
                judge.Update(t, 0, 0, 0, 0);
            }

            if (begun && playing())
            {
                stat?.Tick(t, frameDelta(), rtt(), rawIncoming, judge.Level, judge.AlertVisible);
            }

            if (devDiagnostics && (judge.Level != loggedLevel || judge.Causes != loggedCauses))
            {
                loggedLevel = judge.Level;
                loggedCauses = judge.Causes;
                Debug.LogWarning(FormatLog(judge.Level, judge.Causes, judgedPing * 1000, jitter * 1000, incoming * 1000, lastMaxD, lastPrune, frameHitches.Count));
            }
        }

        public void Dispose() => unsubscribeRtt(onRttSample);

        private static string NetworkKind(NetworkReachability r) => r switch
        {
            NetworkReachability.ReachableViaCarrierDataNetwork => "cell",
            NetworkReachability.ReachableViaLocalAreaNetwork => "wifi",
            _ => "none",
        };

        public static string FormatLog(NetworkQualityLevel level, NetworkQualityCause causes, double rttMs, double jitterMs, double snapMaxMs,
            int maxD, int prune, int hitches)
        {
            string name = level switch
            {
                NetworkQualityLevel.Warning => "경고",
                NetworkQualityLevel.Critical => "심각",
                _ => "정상",
            };
            return $"[NetQuality] {name} 원인={causes} rtt={Math.Round(rttMs)} jitter={Math.Round(jitterMs)} snapMax={Math.Round(snapMaxMs)} maxD={maxD} prune={prune} frameHitch={hitches}";
        }

        private void OnRttSample(double sample)
        {
            double t = now();
            Samples.Add(t, sample);
            stat?.AddPing(sample);
            if (frameDelta() <= FrameHitchSeconds && HitchedSince(t - sample) == false)
            {
                judgedSamples.Add(t, sample);
            }
        }

        //  핑을 보낸 뒤 폰이 멈췄으면 그 값엔 멈춘 시간이 들어 있다 — 멈춤이 끝난 다음 프레임에 받아도 마찬가지다.
        private bool HitchedSince(double sentAt)
        {
            foreach (var (time, _) in frameHitches)
            {
                if (time >= sentAt)
                {
                    return true;
                }
            }
            return false;
        }

        private int HitchTicks(double t)
        {
            double longest = RecentLongestFrame(t);
            double tick = tickSeconds();
            return longest > 0 && tick > 0 ? (int)Math.Ceiling(longest / tick) : 0;
        }

        private void RecordFrameHitch(double t)
        {
            double d = frameDelta();
            if (d > FrameHitchSeconds)
            {
                frameHitches.Enqueue((t, d));
            }
            while (frameHitches.Count > 0 && frameHitches.Peek().time < t - FrameHitchCountSeconds)
            {
                frameHitches.Dequeue();
            }
        }

        //  최근 1초 안에서 가장 길었던 멈춘 프레임. 그동안 쌓인 스냅샷 간격은 폰 탓이다.
        private double RecentLongestFrame(double t)
        {
            double longest = 0;
            foreach (var (time, delta) in frameHitches)
            {
                if (time >= t - FrameHitchDiscountSeconds && delta > longest)
                {
                    longest = delta;
                }
            }
            return longest;
        }
    }
}
