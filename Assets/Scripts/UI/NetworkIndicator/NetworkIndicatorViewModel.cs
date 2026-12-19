using System;
using GameFramework.Netcode;
using UnityEngine;

namespace LOP.UI
{
    /// <summary>
    /// 오른쪽 위 연결 표시의 ViewModel. 판정값은 매 프레임 바뀌는 샘플이라 R3 대신 getter로 내고 View가 pull한다(DebugHud와 같은 방식).
    /// 아이콘은 경고·심각일 때만, 핑 숫자는 설정을 켰을 때만. 단계가 올라가면 원인 한 줄을 2초 띄운다 —
    /// 아이콘을 누르게 하지 않는 이유: 그 자리는 모드에 따라 날갯짓·발사 영역이라, 연결이 나쁠 때 하필 조작이 씹힌다.
    /// </summary>
    public class NetworkIndicatorViewModel
    {
        private const double MessageSeconds = 2;

        private readonly Func<NetworkQualityLevel> level;
        private readonly Func<NetworkQualityCause> causes;
        private readonly Func<double> rttMs;
        private readonly Func<double> now;
        private double messageUntil = double.NegativeInfinity;
        private string message;
        private NetworkQualityLevel seenLevel;
        private long pingShownMs = long.MinValue;
        private string pingText = "--ms";

        //  설정은 로비에서만 바뀐다 — 창을 열 때 한 번 읽는다(매 프레임 PlayerPrefs를 읽지 않게).
        [VContainer.Inject]
        public NetworkIndicatorViewModel(LOP.NetworkQualityMonitor monitor)
            : this(() => monitor.Level, () => monitor.Causes, () => monitor.RttMs, LOP.NetworkDisplayPrefs.ShowPing, () => Time.unscaledTimeAsDouble)
        {
        }

        public NetworkIndicatorViewModel(Func<NetworkQualityLevel> level, Func<NetworkQualityCause> causes, Func<double> rttMs, bool showPing, Func<double> now)
        {
            this.level = level;
            this.causes = causes;
            this.rttMs = rttMs;
            PingVisible = showPing;
            this.now = now;
        }

        public bool IconVisible => level() != NetworkQualityLevel.None;

        public string LevelClass => level() switch
        {
            NetworkQualityLevel.Warning => "net--warn",
            NetworkQualityLevel.Critical => "net--crit",
            _ => "",
        };

        public bool PingVisible { get; }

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

        /// <summary>단계가 올라간 뒤 2초 동안만 원인 문장, 아니면 null.</summary>
        public string Message => now() < messageUntil ? message : null;

        /// <summary>매 프레임(View가) 부른다. 단계가 올라가는 순간을 잡아 원인 문장을 띄운다.</summary>
        public void Tick()
        {
            var current = level();
            if (current > seenLevel)
            {
                message = MessageFor(causes());
                messageUntil = now() + MessageSeconds;
            }
            seenLevel = current;
        }

        //  원인이 여럿이면 체감에 가장 직접 닿는 것부터: 내 입력 늦음 → 서버 소식 늦음 → 핑 높음 → 흔들림.
        public static string MessageFor(NetworkQualityCause causes)
        {
            if ((causes & NetworkQualityCause.InputLate) != 0) return "입력이 서버에 늦게 도착하고 있어요";
            if ((causes & NetworkQualityCause.IncomingLate) != 0) return "서버 응답이 늦게 오고 있어요";
            if ((causes & NetworkQualityCause.HighPing) != 0) return "핑이 높아요";
            return "연결이 불안정해요";
        }
    }
}
