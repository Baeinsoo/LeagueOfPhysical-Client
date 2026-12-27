using System.Collections.Generic;
using GameFramework.Netcode;
using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>폰 진단 파일의 1초 요약: 평균에 묻히는 짧은 튐이 최대값으로 남는가, 다음 1초에 안 섞이는가.</summary>
    public class NetStatSecondTests
    {
        private readonly List<string> lines = new List<string>();

        private NetStatSecond Make()
        {
            lines.Clear();
            return new NetStatSecond(lines.Add, () => 0.04, () => "cell");
        }

        [Test]
        public void OneSecond_OneLine_WithSpikeKept()
        {
            var s = Make();
            s.AddPing(9);                                                  // 로딩 중 값 — 버려야 한다
            s.Tick(10, 0.016, 0.06, 0.02, NetworkQualityLevel.None, false);
            s.AddPing(0.05);
            s.AddPing(0.25);
            s.AddTimingWindow(-2, 0, 0);
            s.AddTimingWindow(7, 9, 1);
            s.Tick(10.5, 0.03, 0.06, 0.18, NetworkQualityLevel.Critical, false);
            Assert.IsEmpty(lines);
            s.Tick(11, 0.016, 0.062, 0.02, NetworkQualityLevel.Critical, true);
            Assert.AreEqual(new[] { "[NetStat] ping=50/150/250 n=2 avg=62 snap=180 late=7 drop=9 gap=1 lead=40 frame=30 net=cell level=2 alert=1" }, lines);
        }

        [Test]
        public void NextSecond_StartsClean_AndMissingValuesAreDashes()
        {
            var s = Make();
            s.Tick(0, 0.016, 0.06, 0.02, NetworkQualityLevel.None, false);
            s.AddPing(0.3);
            s.AddTimingWindow(9, 9, 9);
            s.Tick(1, 0.2, 0.06, 0.4, NetworkQualityLevel.None, false);
            s.Tick(2, 0.016, 0.06, 0.02, NetworkQualityLevel.None, false);
            Assert.AreEqual(2, lines.Count);
            Assert.AreEqual("[NetStat] ping=- n=0 avg=60 snap=20 late=- drop=0 gap=0 lead=40 frame=16 net=cell level=0 alert=0", lines[1]);
        }
    }
}
