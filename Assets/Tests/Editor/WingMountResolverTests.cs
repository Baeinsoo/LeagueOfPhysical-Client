using System.Collections.Generic;
using NUnit.Framework;

namespace LOP.Tests
{
    public class WingMountResolverTests
    {
        private const string Yellow = "Assets/Art/Mounts/WingBird/WingBirdYellow.prefab";
        private const string Blue = "Assets/Art/Mounts/WingBird/WingBirdBlue.prefab";

        private static CosmeticCatalog Catalog() =>
            new CosmeticCatalog(TestEconomyTables.Cosmetics, TestEconomyTables.CosmeticSlots, TestEconomyTables.Currencies);

        private static PlayerLook Look(Dictionary<string, string> slots) => new PlayerLook(slots, "p", 1);

        [Test]
        public void Equipped_Blue_ReturnsBlueAddress()
        {
            var look = Look(new Dictionary<string, string> { { "wing_mount", "wing_bird_blue" } });
            Assert.AreEqual(Blue, WingMountResolver.AddressFor(look, Catalog()));
        }

        [Test]
        public void NoLook_ReturnsDefaultYellow()
        {
            Assert.AreEqual(Yellow, WingMountResolver.AddressFor(null, Catalog()));
        }

        [Test]
        public void SlotMissing_ReturnsDefaultYellow()
        {
            var look = Look(new Dictionary<string, string> { { "hat", "hat_none" } });
            Assert.AreEqual(Yellow, WingMountResolver.AddressFor(look, Catalog()));
        }

        [Test]
        public void UnknownCode_ReturnsDefaultYellow()
        {
            var look = Look(new Dictionary<string, string> { { "wing_mount", "nope" } });
            Assert.AreEqual(Yellow, WingMountResolver.AddressFor(look, Catalog()));
        }

        [Test]
        public void OtherSlotItem_ReturnsDefaultYellow()
        {
            var look = Look(new Dictionary<string, string> { { "wing_mount", "hat_cube_red" } });
            Assert.AreEqual(Yellow, WingMountResolver.AddressFor(look, Catalog()));
        }
    }
}
