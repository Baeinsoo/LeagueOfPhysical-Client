using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>폰 진단 로그 파일(개발 빌드): 무엇을 남기고, 몇 개를 두는가.</summary>
    public class NetDiagFileLogTests
    {
        private string dir;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(Path.GetTempPath(), "netdiag-test-" + System.Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }

        [TestCase("[ReconSpike] tick=10 err=0.4", LogType.Warning, true)]
        [TestCase("NullReferenceException: x", LogType.Exception, true)]
        [TestCase("something broke", LogType.Error, true)]
        [TestCase("some other warning", LogType.Warning, true)]
        [TestCase("[ReconSpike] tick=10", LogType.Log, true)]   // 꼬리표가 있으면 일반 로그도
        [TestCase("[ClockSettle] settled elapsed=0.5s", LogType.Log, true)]
        [TestCase("[Match] 시작 모드=1 맵=2", LogType.Log, true)]
        [TestCase("평범한 로그", LogType.Log, false)]
        public void 남길_로그(string message, LogType type, bool keep)
        {
            Assert.AreEqual(keep, NetDiagFileLog.ShouldKeep(message, type));
        }

        [Test]
        public void 세션_파일은_최근_10개만_남긴다()
        {
            Directory.CreateDirectory(dir);
            for (int i = 0; i < 13; i++)
            {
                File.WriteAllText(Path.Combine(dir, NetDiagFileLog.FileName(new System.DateTime(2026, 12, 19, 0, i, 0))), "x");
            }
            File.WriteAllText(Path.Combine(dir, "다른파일.txt"), "x");

            NetDiagFileLog.PruneOld(dir, 10);

            var left = Directory.GetFiles(dir, "netdiag-*.log");
            Assert.AreEqual(10, left.Length);
            Assert.IsFalse(File.Exists(Path.Combine(dir, NetDiagFileLog.FileName(new System.DateTime(2026, 12, 19, 0, 0, 0)))), "가장 오래된 것부터 지운다");
            Assert.IsTrue(File.Exists(Path.Combine(dir, NetDiagFileLog.FileName(new System.DateTime(2026, 12, 19, 0, 12, 0)))));
            Assert.IsTrue(File.Exists(Path.Combine(dir, "다른파일.txt")), "남의 파일은 건드리지 않는다");
        }

        [Test]
        public void 일초_요약은_경고_몫이_차도_남는다()
        {
            var at = new System.DateTime(2026, 12, 27, 1, 0, 0);
            var log = NetDiagFileLog.Open(dir, at, "h", otherBudgetBytes: 10);
            log.Write("몫을 넘기는 긴 경고 줄", LogType.Warning);
            log.WriteStat("[NetStat] ping=1/2/3");
            log.Close();
            StringAssert.Contains("[NetStat] ping=1/2/3", File.ReadAllText(Path.Combine(dir, NetDiagFileLog.FileName(at))));
        }

        [Test]
        public void 일초_요약이_끼어도_되풀이_경고는_한_줄이다()
        {
            var at = new System.DateTime(2026, 12, 27, 1, 1, 0);
            var log = NetDiagFileLog.Open(dir, at, "h");
            for (int i = 0; i < 3; i++)
            {
                log.Write("매 프레임 나는 경고", LogType.Warning);
                log.WriteStat("[NetStat] " + i);
            }
            log.Close();
            string text = File.ReadAllText(Path.Combine(dir, NetDiagFileLog.FileName(at)));
            Assert.AreEqual(2, text.Split("매 프레임 나는 경고").Length, text);
        }

        [Test]
        public void 적은_줄이_파일에_남는다()
        {
            var log = NetDiagFileLog.Open(dir, new System.DateTime(2026, 12, 19, 1, 2, 3), "header");
            log.Write("[ReconSpike] tick=1", LogType.Warning);
            log.Write("평범한 로그", LogType.Log);
            log.Close();   // 닫을 때 남은 것을 쓴다

            var text = File.ReadAllText(Path.Combine(dir, NetDiagFileLog.FileName(new System.DateTime(2026, 12, 19, 1, 2, 3))));
            StringAssert.Contains("header", text);
            StringAssert.Contains("[ReconSpike] tick=1", text);
            Assert.IsFalse(text.Contains("평범한 로그"));
        }
    
        private string ReadOnlyFile()
        {
            var files = Directory.GetFiles(dir, "netdiag-*.log");
            Assert.AreEqual(1, files.Length);
            return File.ReadAllText(files[0]);
        }

        //  다른 경고가 쏟아져도 [ReconSpike]는 자기 몫이 따로 있어 밀려나지 않는다. 다 차면 한 번 알린다.
        [Test]
        public void 경고가_넘쳐도_어긋남_줄은_남는다()
        {
            var log = NetDiagFileLog.Open(dir, new System.DateTime(2026, 12, 19, 2, 0, 0), "h", otherBudgetBytes: 200, spikeBudgetBytes: 10_000);
            for (int i = 0; i < 50; i++) log.Write("경고 " + i, LogType.Warning);
            log.Write("[ReconSpike] tick=99 err=0.5", LogType.Warning);
            log.Close();

            var text = ReadOnlyFile();
            StringAssert.Contains("[ReconSpike] tick=99", text);
            Assert.IsFalse(text.Contains("경고 49"), "다른 경고 몫은 넘쳤다");
            Assert.AreEqual(1, Count(text, "기록 상한"), "상한에 닿았다는 줄은 한 번만");
        }

        [Test]
        public void 상한은_글자가_아니라_바이트로_잰다()
        {
            //  한글 한 글자 = UTF-8 3바이트. 한 줄(시각·종류 + 한글 100자)이 약 320바이트 — 바이트로 재면 400바이트 몫에 한 줄만,
            //  글자 수로 재면(약 120글자) 두 줄이 다 들어간다.
            var log = NetDiagFileLog.Open(dir, new System.DateTime(2026, 12, 19, 2, 1, 0), "h", otherBudgetBytes: 400, spikeBudgetBytes: 10_000);
            log.Write("가" + new string('나', 99), LogType.Warning);
            log.Write("다" + new string('라', 99), LogType.Warning);
            log.Close();

            var text = ReadOnlyFile();
            StringAssert.Contains("가나", text);
            Assert.IsFalse(text.Contains("다라"));
        }

        [Test]
        public void 같은_줄이_이어지면_한_줄로_줄인다()
        {
            var log = NetDiagFileLog.Open(dir, new System.DateTime(2026, 12, 19, 2, 2, 0), "h");
            for (int i = 0; i < 5; i++) log.Write("같은 경고", LogType.Warning);
            log.Write("다른 경고", LogType.Warning);
            log.Close();

            var text = ReadOnlyFile();
            Assert.AreEqual(1, Count(text, "같은 경고"));
            StringAssert.Contains("4번 더", text);
            StringAssert.Contains("다른 경고", text);
        }

        [Test]
        public void 오류와_어서트는_호출_경로도_남긴다()
        {
            var log = NetDiagFileLog.Open(dir, new System.DateTime(2026, 12, 19, 2, 3, 0), "h");
            log.Write("터짐", LogType.Error, "at Foo.Bar()");
            log.Write("어서트", LogType.Assert, "at Baz.Qux()");
            log.Close();

            var text = ReadOnlyFile();
            StringAssert.Contains("at Foo.Bar()", text);
            StringAssert.Contains("at Baz.Qux()", text);
        }

        //  쓰다가 실패해도(저장공간 부족 등) 예외를 밖으로 내지 않는다 — 로그 콜백 안에서 던지면 다시 로그가 되어 돈다.
        [Test]
        public void 쓰기가_실패해도_예외를_내지_않고_그만_쓴다()
        {
            var log = NetDiagFileLog.Open(dir, new System.DateTime(2026, 12, 19, 2, 4, 0), "h");
            log.BreakForTest();
            Assert.DoesNotThrow(() => { log.Write("경고", LogType.Warning); log.Flush(); log.Flush(); log.Close(); });
        }

        [Test]
        public void 닫은_뒤엔_쓰지_않는다()
        {
            var log = NetDiagFileLog.Open(dir, new System.DateTime(2026, 12, 19, 2, 5, 0), "h");
            log.Close();
            Assert.DoesNotThrow(() => log.Write("늦은 경고", LogType.Warning));
            Assert.IsFalse(ReadOnlyFile().Contains("늦은 경고"));
        }

        [Test]
        public void 열때마다_최근_10개만_남는다()
        {
            for (int i = 0; i < 12; i++)
            {
                NetDiagFileLog.Open(dir, new System.DateTime(2026, 12, 19, 3, i, 0), "h").Close();
            }
            Assert.AreEqual(10, Directory.GetFiles(dir, "netdiag-*.log").Length);
        }

        private static int Count(string text, string part)
        {
            int n = 0, at = 0;
            while ((at = text.IndexOf(part, at, System.StringComparison.Ordinal)) >= 0) { n++; at += part.Length; }
            return n;
        }
    }
}
