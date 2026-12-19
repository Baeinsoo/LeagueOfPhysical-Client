using GameFramework.Netcode;
using LOP.UI;
using NUnit.Framework;

namespace LOP.Tests
{
    public class DebugHudNetLineTests
    {
        [Test]
        public void FormatNetLine_Normal()
        {
            Assert.AreEqual("NET 정상 · 프레임 멈칫 2", DebugHudViewModel.FormatNetLine(NetworkQualityLevel.None, NetworkQualityCause.None, 2));
        }

        [Test]
        public void FormatNetLine_WarningWithCauses()
        {
            string line = DebugHudViewModel.FormatNetLine(NetworkQualityLevel.Warning, NetworkQualityCause.InputLate | NetworkQualityCause.HighPing, 0);
            StringAssert.StartsWith("NET 경고: ", line);
            StringAssert.Contains("InputLate", line);
            StringAssert.Contains("HighPing", line);
            StringAssert.EndsWith("프레임 멈칫 0", line);
        }

        [Test]
        public void FormatNetLine_Critical()
        {
            StringAssert.StartsWith("NET 심각: IncomingLate", DebugHudViewModel.FormatNetLine(NetworkQualityLevel.Critical, NetworkQualityCause.IncomingLate, 0));
        }
    }
}
