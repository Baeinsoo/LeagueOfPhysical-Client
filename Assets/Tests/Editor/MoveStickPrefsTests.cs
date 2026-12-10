using LOP.UI;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class MoveStickPrefsTests
    {
        private bool had;
        private int saved;

        [SetUp]
        public void SetUp()
        {
            had = PlayerPrefs.HasKey(MoveStickPrefs.LockedKey);
            saved = PlayerPrefs.GetInt(MoveStickPrefs.LockedKey, 0);
            PlayerPrefs.DeleteKey(MoveStickPrefs.LockedKey);
        }

        [TearDown]
        public void TearDown()
        {
            if (had) { PlayerPrefs.SetInt(MoveStickPrefs.LockedKey, saved); }
            else { PlayerPrefs.DeleteKey(MoveStickPrefs.LockedKey); }
        }

        [Test]
        public void 기본은_따라오고_반경만큼까지만_끌려간다()
        {
            Assert.IsFalse(MoveStickPrefs.Locked);
            Assert.AreEqual(80f, MoveStickPrefs.MaxDrift(80f), 1e-5f);
        }

        [Test]
        public void 고정을_고르면_중심이_움직이지_않는다()
        {
            MoveStickPrefs.SetLocked(true);

            Assert.IsTrue(MoveStickPrefs.Locked);
            Assert.AreEqual(0f, MoveStickPrefs.MaxDrift(80f));
        }
    }
}
