using LOP;
using NUnit.Framework;

namespace LOP.Tests
{
    public class ArcheryPadPopupTextTests
    {
        [Test]
        public void 착탄_기록판은_한_발_승부에서만_숨긴다()
        {
            Assert.IsFalse(LOP.UI.ArcheryPadViewModel.ShowsImpactPlot(ArcheryCourseKind.ShootOff));
            Assert.IsTrue(LOP.UI.ArcheryPadViewModel.ShowsImpactPlot(ArcheryCourseKind.Range));
            Assert.IsTrue(LOP.UI.ArcheryPadViewModel.ShowsImpactPlot(ArcheryCourseKind.Wave));
        }

        [Test]
        public void 투석기는_기록판과_패드_팝업을_끈다()
        {
            //  "OO +3"은 투석기 HUD가 띄운다 — 패드까지 띄우면 같은 점수가 두 번 뜬다.
            Assert.IsFalse(LOP.UI.ArcheryPadViewModel.ShowsImpactPlot(ArcheryCourseKind.Catapult));
            Assert.IsFalse(LOP.UI.ArcheryPadViewModel.ShowsHitPopups(ArcheryCourseKind.Catapult));
        }

        [Test]
        public void 물풍선_양궁은_점수를_크게_띄우므로_패드_팝업을_끈다()
        {
            Assert.IsFalse(LOP.UI.ArcheryPadViewModel.ShowsHitPopups(ArcheryCourseKind.ShootOff));
            Assert.IsTrue(LOP.UI.ArcheryPadViewModel.ShowsHitPopups(ArcheryCourseKind.Range));
        }
    }
}
