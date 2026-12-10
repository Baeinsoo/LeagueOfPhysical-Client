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
        public void 기본은_한도_없이_따라온다()
        {
            Assert.IsFalse(MoveStickPrefs.Locked);
            Assert.IsTrue(float.IsPositiveInfinity(MoveStickPrefs.MaxDrift(80f)));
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
