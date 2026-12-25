using LOP.UI;
using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>중계 자막 줄: 큰 글자("장외!")와 같은 자리라, 큰 글자가 떠 있는 동안 숨고 그만큼 더 보인다.</summary>
    public class KnockbackKoLinesTests
    {
        [Test]
        public void NewestFirst_MaxThree_Expires()
        {
            var lines = new KnockbackKoLines();
            for (int i = 1; i <= 4; i++) lines.Add("줄" + i, 0f, i);
            Assert.AreEqual("줄4\n줄3\n줄2", lines.TextAt(0f));
            Assert.AreEqual("줄4\n줄3", lines.TextAt(2f));
            Assert.AreEqual("", lines.TextAt(4f));
        }

        [Test]
        public void Hide_CoversBigWord_ThenGivesTheTimeBack()
        {
            var lines = new KnockbackKoLines();
            lines.Add("다음 원 공개", 0f, 3f);
            lines.Hide(1f, 1.3f);
            lines.Add("나 > 상대 장외!", 1f, 3f);
            Assert.AreEqual("", lines.TextAt(1f));
            Assert.AreEqual("", lines.TextAt(2.29f));
            Assert.AreEqual("나 > 상대 장외!\n다음 원 공개", lines.TextAt(2.31f));
            Assert.AreEqual("나 > 상대 장외!\n다음 원 공개", lines.TextAt(4.29f), "숨은 1.3초만큼 늦게 끝난다");
            Assert.AreEqual("나 > 상대 장외!", lines.TextAt(4.31f));
            Assert.AreEqual("", lines.TextAt(5.31f));
        }

        [Test]
        public void Hide_Twice_AddsOnlyTheExtraTime()
        {
            var lines = new KnockbackKoLines();
            lines.Add("가", 0f, 3f);
            lines.Hide(0f, 1f);
            lines.Hide(0.5f, 1f);
            Assert.AreEqual("", lines.TextAt(1.4f));
            Assert.AreEqual("가", lines.TextAt(1.6f));
            Assert.AreEqual("가", lines.TextAt(4.4f));
            Assert.AreEqual("", lines.TextAt(4.6f));
        }
    }
}
