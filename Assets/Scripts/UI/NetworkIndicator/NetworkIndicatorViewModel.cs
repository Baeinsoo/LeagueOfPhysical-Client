using System;
using GameFramework.Netcode;
using UnityEngine;

namespace LOP.UI
{
    /// <summary>
    /// 오른쪽 위 연결 표시의 ViewModel. 판정값은 매 프레임 바뀌는 샘플이라 R3 대신 getter로 내고 View가 pull한다(DebugHud와 같은 방식).
    /// 아이콘은 경고·심각일 때만, 핑 숫자는 설정을 켰을 때만. 아이콘을 누르면 원인 한 줄을 2초 보인다.
    /// </summary>
    public class NetworkIndicatorViewModel
    {
        private const double MessageSeconds = 2;

        private readonly Func<NetworkQualityLevel> level;
        private readonly Func<NetworkQualityCause> causes;
        private readonly Func<double> rttMs;
        private readonly Func<bool> showPing;
        private readonly Func<double> now;
        private double messageUntil = double.NegativeInfinity;
        private string message;

        [VContainer.Inject]
        public NetworkIndicatorViewModel(LOP.NetworkQualityMonitor monitor)
            : this(() => monitor.Level, () => monitor.Causes, () => monitor.RttMs, () => LOP.NetworkDisplayPrefs.ShowPing, () => Time.unscaledTimeAsDouble)
        {
        }

        public NetworkIndicatorViewModel(Func<NetworkQualityLevel> level, Func<NetworkQualityCause> causes, Func<double> rttMs, Func<bool> showPing, Func<double> now)
        {
            this.level = level;
            this.causes = causes;
            this.rttMs = rttMs;
            this.showPing = showPing;
            this.now = now;
        }

        public bool IconVisible => level() != NetworkQualityLevel.None;

        public string LevelClass => level() switch
        {
            NetworkQualityLevel.Warning => "net--warn",
            NetworkQualityLevel.Critical => "net--crit",
            _ => "",
        };

        public bool PingVisible => showPing();

        public string PingText => $"{Math.Round(rttMs())}ms";

        /// <summary>누른 뒤 2초 동안만 원인 문장, 아니면 null.</summary>
        public string Message => now() < messageUntil ? message : null;

        public void Tap()
        {
            if (IconVisible == false)
            {
                return;
            }
            message = MessageFor(causes());
            messageUntil = now() + MessageSeconds;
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
