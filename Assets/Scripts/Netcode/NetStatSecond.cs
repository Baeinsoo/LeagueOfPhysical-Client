using System;
using GameFramework.Netcode;

namespace LOP
{
    /// <summary>
    /// 판 중 연결 상태를 1초마다 한 줄로 요약한다(개발 빌드 진단 파일용). 핑 평균은 짧은 끊김을 감추므로 그 1초의 최소·평균·최대를 따로 적는다.
    /// <para>ping=최소/평균/최대 n=받은 핑 수(보통 10) avg=화면 숫자 snap=서버 소식 최대 간격 late=가장 늦은 입력(틱, 음수면 일찍)
    /// drop=늦어서 버린 입력 gap=빈 번호 lead=미리 보내는 여유 frame=가장 긴 프레임. 시간은 모두 ms.</para>
    /// </summary>
    public sealed class NetStatSecond
    {
        private readonly Action<string> write;
        private readonly Func<double> leadSeconds;
        private readonly Func<string> network;

        private double startedAt = double.NaN;
        private int pings, windows, maxD, prune, seqGap;
        private double pingMin, pingMax, pingSum, longestFrame, longestSnap;

        public NetStatSecond(Action<string> write, Func<double> leadSeconds, Func<string> network)
        {
            this.write = write;
            this.leadSeconds = leadSeconds;
            this.network = network;
            Clear();
        }

        public void AddPing(double seconds)
        {
            pings++;
            pingSum += seconds;
            pingMin = Math.Min(pingMin, seconds);
            pingMax = Math.Max(pingMax, seconds);
        }

        public void AddTimingWindow(int maxD, int pruneCount, int seqGapCount)
        {
            windows++;
            this.maxD = Math.Max(this.maxD, maxD);
            prune += pruneCount;
            seqGap += seqGapCount;
        }

        /// <summary>판 중 매 프레임. 1초가 차면 한 줄 적고 새로 센다.</summary>
        public void Tick(double now, double frameSeconds, double shownPingSeconds, double snapGapSeconds, NetworkQualityLevel level, bool alert)
        {
            if (double.IsNaN(startedAt))
            {
                Clear();   // 판 전에 쌓인 로딩 중 값은 버린다
                startedAt = now;
            }
            longestFrame = Math.Max(longestFrame, frameSeconds);
            longestSnap = Math.Max(longestSnap, snapGapSeconds);
            if (now - startedAt < 1)
            {
                return;
            }
            string ping = pings > 0 ? $"{Ms(pingMin)}/{Ms(pingSum / pings)}/{Ms(pingMax)}" : "-";
            string late = windows > 0 ? maxD.ToString() : "-";
            write($"[NetStat] ping={ping} n={pings} avg={Ms(shownPingSeconds)} snap={Ms(longestSnap)} late={late} drop={prune} gap={seqGap}" +
                  $" lead={Ms(leadSeconds())} frame={Ms(longestFrame)} net={network()} level={(int)level} alert={(alert ? 1 : 0)}");
            Clear();
            startedAt = now;
        }

        private static long Ms(double seconds) => (long)Math.Round(seconds * 1000);

        private void Clear()
        {
            pings = windows = prune = seqGap = 0;
            maxD = int.MinValue;
            pingMin = double.MaxValue;
            pingMax = pingSum = longestFrame = longestSnap = 0;
        }
    }
}
