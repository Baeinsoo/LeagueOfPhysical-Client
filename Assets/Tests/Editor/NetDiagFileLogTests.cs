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
        public void 적은_줄이_파일에_남는다()
        {
            var log = NetDiagFileLog.Open(dir, new System.DateTime(2026, 12, 19, 1, 2, 3), "header");
            log.Write("[ReconSpike] tick=1", LogType.Warning);
            log.Write("평범한 로그", LogType.Log);
            log.Close();

            var text = File.ReadAllText(Path.Combine(dir, NetDiagFileLog.FileName(new System.DateTime(2026, 12, 19, 1, 2, 3))));
            StringAssert.Contains("header", text);
            StringAssert.Contains("[ReconSpike] tick=1", text);
            Assert.IsFalse(text.Contains("평범한 로그"));
        }
    }
}
