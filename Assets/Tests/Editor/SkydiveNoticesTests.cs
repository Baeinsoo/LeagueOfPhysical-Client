using LOP.UI;
using NUnit.Framework;

namespace LOP.Tests
{
    public class SkydiveNoticesTests
    {
        private static string Label(int id) => id == 3 ? "3번" : null;

        [Test]
        public void FirstObservation_NoNotice()
        {
            var n = new SkydiveNotices();
            Assert.IsNull(n.ObserveSave(3, true, Label));
        }

        [Test]
        public void SaveChange_Notices_WithLabel()
        {
            var n = new SkydiveNotices();
            n.ObserveSave(1, true, Label);
            var notice = n.ObserveSave(3, true, Label);
            Assert.IsNotNull(notice);
            Assert.AreEqual(SkydiveNoticeKind.Saved, notice.Value.Kind);
            Assert.AreEqual("💾 저장됨 — 3번", notice.Value.Text);
            Assert.AreEqual("💾 저장됨", n.ObserveSave(4, true, Label).Value.Text);
        }

        [Test]
        public void SameSave_NoNotice()
        {
            var n = new SkydiveNotices();
            n.ObserveSave(3, true, Label);
            Assert.IsNull(n.ObserveSave(3, true, Label));
            Assert.IsNull(n.ObserveSave(SkydiveSave.None, true, Label));
        }

        [Test]
        public void CatchNear_OnlyOnTransition()
        {
            var n = new SkydiveNotices();
            Assert.IsNull(n.ObserveCatch(false));
            var first = n.ObserveCatch(true);
            Assert.AreEqual(SkydiveNoticeKind.CatchNear, first.Value.Kind);
            Assert.AreEqual("★ 정령에 닿으면 끝!", first.Value.Text);
            Assert.IsNull(n.ObserveCatch(true));
            Assert.IsNull(n.ObserveCatch(false));
            Assert.IsNotNull(n.ObserveCatch(true));
        }

        [Test]
        public void Respawned_TextPerCause()
        {
            var n = new SkydiveNotices();
            Assert.AreEqual("레이저! 저장 지점으로", n.Respawned(SkydiveRespawnCause.Laser).Text);
            Assert.AreEqual("착지 실패! 저장 지점으로", n.Respawned(SkydiveRespawnCause.Landing).Text);
            Assert.AreEqual("문에 끼었다! 저장 지점으로", n.Respawned(SkydiveRespawnCause.Door).Text);
            Assert.AreEqual("다시 떨어지기!", n.Respawned(SkydiveRespawnCause.Retry).Text);
            Assert.AreEqual(SkydiveNoticeKind.Respawned, n.Respawned(SkydiveRespawnCause.Laser).Kind);
        }

        [Test]
        public void Retry_HasOwnText_NotSavePoint()
        {
            var text = new SkydiveNotices().Respawned(SkydiveRespawnCause.Retry).Text;
            Assert.AreEqual("다시 떨어지기!", text);
            Assert.AreEqual("레이저! 저장 지점으로", new SkydiveNotices().Respawned(SkydiveRespawnCause.Laser).Text);
        }
    }
}
