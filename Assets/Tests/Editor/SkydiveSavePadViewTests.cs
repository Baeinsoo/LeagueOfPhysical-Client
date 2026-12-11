using NUnit.Framework;

namespace LOP.Tests
{
    public class SkydiveSavePadViewTests
    {
        private static GameFramework.World.Entity Diver(int predicted)
        {
            var e = new GameFramework.World.Entity("d");
            e.Add(new SkydiveSave { PadId = predicted });
            e.Add(new SkydiveServerSave());
            return e;
        }

        [Test]
        public void LitPad_PrefersServerValue()
        {
            var e = Diver(2);
            e.Get<SkydiveServerSave>().PadId = 3;
            e.Get<SkydiveServerSave>().Received = true;
            Assert.AreEqual(3, SkydiveSavePadView.LitPadId(e));
        }

        [Test]
        public void LitPad_BeforeFirstSnap_UsesPredicted()
        {
            Assert.AreEqual(2, SkydiveSavePadView.LitPadId(Diver(2)));
        }

        [Test]
        public void LitPad_NoEntity_IsNone()
        {
            Assert.AreEqual(SkydiveSave.None, SkydiveSavePadView.LitPadId(null));
        }
    }
}
