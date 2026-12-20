using System;
using GameFramework.Netcode;
using UnityEngine;

namespace LOP.UI
{
    /// <summary>
    /// 연결 표시의 ViewModel. 판정값은 매 프레임 바뀌는 샘플이라 R3 대신 getter로 내고 View가 pull한다(DebugHud와 같은 방식).
    /// 경고는 브롤스타즈처럼 화면 가운데 위의 빨간 와이파이 하나 — 경고·심각을 나누지 않고 글도 없다(사용자 12-20).
    /// 핑은 설정을 켰을 때, 게임 화면이 떠 있고 관전 중이 아닐 때만 오른쪽 위 칸에 신호 막대·숫자로(사용자 12-20).
    /// </summary>
    public class NetworkIndicatorViewModel
    {
        //  80ms 아래는 대부분 게임이 초록으로 치는 구간. 150ms는 연결 판정이 경고를 켜는 핑(NetworkQualityThresholds.Default)과 맞춘다.
        private const double GoodMs = 80;
        private const double FairMs = 150;

        private const double BreathSeconds = 1.2;
        private const float BreathAmount = 0.08f;

        private readonly Func<NetworkQualityLevel> level;
        private readonly Func<double> rttMs;
        private readonly Func<bool> inPlay;
        private readonly bool showPing;
        private long pingShownMs = long.MinValue;
        private string pingText = "--ms";

        //  설정은 로비에서만 바뀐다 — 창을 열 때 한 번 읽는다(매 프레임 PlayerPrefs를 읽지 않게).
        [VContainer.Inject]
        public NetworkIndicatorViewModel(LOP.NetworkQualityMonitor monitor, GameFramework.Runner.IRunner runner,
            MatchLoadingViewModel loading, LOP.SpectateState spectate)
            : this(() => monitor.Level, () => monitor.RttMs, LOP.NetworkDisplayPrefs.ShowPing,
                () => InPlay(runner.gameState, loading.IsLoading.CurrentValue, spectate.Spectating))
        {
        }

        public NetworkIndicatorViewModel(Func<NetworkQualityLevel> level, Func<double> rttMs, bool showPing, Func<bool> inPlay)
        {
            this.level = level;
            this.rttMs = rttMs;
            this.showPing = showPing;
            this.inPlay = inPlay;
        }

        public bool AlertVisible => level() != NetworkQualityLevel.None;

        public bool PingVisible => showPing && inPlay();

        public PingSignal Signal => SignalFor(rttMs(), AlertVisible);

        /// <summary>게임 화면과 수명을 같이한다 — 판이 서고 로딩판이 걷힌 뒤부터 판이 끝날 때까지(카운트다운 포함). 남을 관전하는 동안은 내 핑이 헷갈리므로 숨긴다.</summary>
        public static bool InPlay(GameFramework.Runner.RunnerState state, bool loading, bool spectating) =>
            state == GameFramework.Runner.RunnerState.Playing && loading == false && spectating == false;

        /// <summary>경고가 떠 있으면 핑이 낮아도 빨강 1칸 — 가운데 경고와 말이 엇갈리지 않게. 첫 퐁 전(0)은 빈 막대.</summary>
        public static PingSignal SignalFor(double ms, bool alert)
        {
            if (ms <= 0) return new PingSignal(0, PingTone.None);
            if (alert) return new PingSignal(1, PingTone.Bad);
            if (ms < GoodMs) return new PingSignal(4, PingTone.Good);
            if (ms < FairMs) return new PingSignal(3, PingTone.Fair);
            return new PingSignal(2, PingTone.Bad);
        }

        /// <summary>반올림한 ms가 바뀔 때만 새 문자열을 만든다. 첫 퐁 전(0)은 "--ms".</summary>
        public string PingText
        {
            get
            {
                double ms = rttMs();
                long rounded = ms > 0 ? (long)Math.Round(ms) : -1;
                if (rounded != pingShownMs)
                {
                    pingShownMs = rounded;
                    pingText = rounded < 0 ? "--ms" : rounded + "ms";
                }
                return pingText;
            }
        }

        /// <summary>경고 아이콘 크기 배율 — 숨 쉬듯 1±0.08. 자리는 그대로 두고 크기만 바꾼다.</summary>
        public static float AlertScale(double seconds) =>
            1f + BreathAmount * Mathf.Sin((float)(seconds / BreathSeconds * 2 * Math.PI));
    }

    public enum PingTone
    {
        None,
        Good,
        Fair,
        Bad,
    }

    public readonly struct PingSignal
    {
        public PingSignal(int bars, PingTone tone)
        {
            Bars = bars;
            Tone = tone;
        }

        public int Bars { get; }

        public PingTone Tone { get; }
    }
}
