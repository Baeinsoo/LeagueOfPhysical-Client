using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class NetworkDisplayPrefsTests
    {
        private int saved;
        private bool had;

        [SetUp]
        public void SetUp()
        {
            had = PlayerPrefs.HasKey(NetworkDisplayPrefs.ShowPingKey);
            saved = PlayerPrefs.GetInt(NetworkDisplayPrefs.ShowPingKey, 0);
            PlayerPrefs.DeleteKey(NetworkDisplayPrefs.ShowPingKey);
        }

        [TearDown]
        public void TearDown()
        {
            if (had) PlayerPrefs.SetInt(NetworkDisplayPrefs.ShowPingKey, saved);
            else PlayerPrefs.DeleteKey(NetworkDisplayPrefs.ShowPingKey);
        }

        [Test]
        public void Default_IsOff() => Assert.IsFalse(NetworkDisplayPrefs.ShowPing);

        [Test]
        public void RoundTrip()
        {
            NetworkDisplayPrefs.SetShowPing(true);
            Assert.IsTrue(NetworkDisplayPrefs.ShowPing);
            NetworkDisplayPrefs.SetShowPing(false);
            Assert.IsFalse(NetworkDisplayPrefs.ShowPing);
        }
    }
}
