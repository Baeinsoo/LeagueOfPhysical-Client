using System;
using GameFramework.Netcode;
using UnityEngine;

namespace LOP.UI
{
    /// <summary>
    /// 연결 표시의 ViewModel. 판정값은 매 프레임 바뀌는 샘플이라 R3 대신 getter로 내고 View가 pull한다(DebugHud와 같은 방식).
    /// 경고는 브롤스타즈처럼 화면 가운데 위의 빨간 와이파이 하나 — 경고·심각을 나누지 않고 글도 없다(사용자 12-20).
    /// 핑 숫자는 설정을 켰을 때만 오른쪽 위에.
    /// </summary>
    public class NetworkIndicatorViewModel
    {
        private const double BreathSeconds = 1.2;
        private const float BreathAmount = 0.08f;

        private readonly Func<NetworkQualityLevel> level;
        private readonly Func<double> rttMs;
        private long pingShownMs = long.MinValue;
        private string pingText = "--ms";

        //  설정은 로비에서만 바뀐다 — 창을 열 때 한 번 읽는다(매 프레임 PlayerPrefs를 읽지 않게).
        [VContainer.Inject]
        public NetworkIndicatorViewModel(LOP.NetworkQualityMonitor monitor)
            : this(() => monitor.Level, () => monitor.RttMs, LOP.NetworkDisplayPrefs.ShowPing)
        {
        }

        public NetworkIndicatorViewModel(Func<NetworkQualityLevel> level, Func<double> rttMs, bool showPing)
        {
            this.level = level;
            this.rttMs = rttMs;
            PingVisible = showPing;
        }

        public bool AlertVisible => level() != NetworkQualityLevel.None;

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

        /// <summary>경고 아이콘 크기 배율 — 숨 쉬듯 1±0.08. 자리는 그대로 두고 크기만 바꾼다.</summary>
        public static float AlertScale(double seconds) =>
            1f + BreathAmount * Mathf.Sin((float)(seconds / BreathSeconds * 2 * Math.PI));
    }
}
