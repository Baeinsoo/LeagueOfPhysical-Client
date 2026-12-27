using NUnit.Framework;

namespace LOP.Tests
{
    public class CharacterDecorationSettingsTests
    {
        [Test]
        public void 내_이름표만_끄면_남의_것은_그대로다()
        {
            var s = new CharacterDecorationSettings(true, true, showOwnNameplate: false);
            Assert.IsFalse(s.ShowsNameplateFor(isUserEntity: true));
            Assert.IsTrue(s.ShowsNameplateFor(isUserEntity: false));
        }

        [Test]
        public void 기본은_모두에게_띄운다()
            => Assert.IsTrue(new CharacterDecorationSettings(true).ShowsNameplateFor(isUserEntity: true));

        [Test]
        public void 이름표를_끈_모드는_남에게도_안_띄운다()
            => Assert.IsFalse(new CharacterDecorationSettings(true, false).ShowsNameplateFor(isUserEntity: false));
    }
}
