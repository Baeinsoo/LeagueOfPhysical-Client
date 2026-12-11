using System.Linq;
using LOP.UI;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class KnockbackItemLooksTests
    {
        private static readonly KnockbackItemKind[] Kinds =
        {
            KnockbackItemKind.Speed, KnockbackItemKind.Range, KnockbackItemKind.Ammo,
            KnockbackItemKind.Bomb, KnockbackItemKind.Spread, KnockbackItemKind.Shield,
        };

        [Test]
        public void AddressOf_AllSixExist()
        {
            var settings = UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.Settings;
            Assert.IsNotNull(settings);
            foreach (var kind in Kinds)
            {
                string address = KnockbackItemModelLibrary.AddressOf(kind);
                Assert.IsNotNull(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(address), $"{kind}: 프리팹이 있어야 한다");
                var entry = settings.FindAssetEntry(UnityEditor.AssetDatabase.AssetPathToGUID(address));
                Assert.IsNotNull(entry, $"{kind}: 어드레서블에 올라 있어야 한다");
                Assert.AreEqual(address, entry.address, $"{kind}: 주소 = 에셋 경로");
                Assert.AreEqual("Item", entry.parentGroup.Name, $"{kind}: 원격 Item 그룹");
            }
        }

        [Test]
        public void Prefabs_HaveNoScripts()
        {
            foreach (var kind in Kinds)
            {
                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(KnockbackItemModelLibrary.AddressOf(kind));
                Assert.IsEmpty(prefab.GetComponentsInChildren<MonoBehaviour>(true), $"{kind}: 아트 프리팹엔 스크립트를 두지 않는다");
            }
        }

        [Test]
        public void Icon_ClassPerKind()
        {
            var icon = new KnockbackItemIcon { Kind = KnockbackItemKind.Shield };
            Assert.IsTrue(icon.ClassListContains("kb-item-icon--shield"));
            icon.Kind = KnockbackItemKind.Spread;
            Assert.IsTrue(icon.ClassListContains("kb-item-icon--spread"));
            Assert.IsFalse(icon.ClassListContains("kb-item-icon--shield"), "한 번에 한 종류만");
            foreach (var kind in Kinds)
            {
                Assert.IsTrue(System.IO.File.Exists(KnockbackItemIcon.IconPathOf(kind)), $"{kind}: 구운 아이콘이 있어야 한다");
            }
        }

        [Test]
        public void 장착_칸은_가진_것만_정해진_순서로()
        {
            var loadout = new KnockbackLoadout { SpeedLevel = 2, RangeLevel = 0, AmmoBonus = 1 };
            var slots = KnockbackHudViewModel.SlotsOf(loadout, KnockbackSkill.Spread);

            CollectionAssert.AreEqual(
                new[] { KnockbackItemKind.Speed, KnockbackItemKind.Ammo, KnockbackItemKind.Spread },
                slots.Select(s => s.Kind).ToArray());
            Assert.AreEqual(2, slots[0].Level);
            Assert.AreEqual(KnockbackLoadout.MaxSpeedLevel, slots[0].Max);
        }

        [Test]
        public void 아무것도_없으면_빈_칸이고_폭탄은_스킬_칸에()
        {
            Assert.IsEmpty(KnockbackHudViewModel.SlotsOf(new KnockbackLoadout(), KnockbackSkill.None));
            Assert.IsEmpty(KnockbackHudViewModel.SlotsOf(null, KnockbackSkill.None));
            var bombOnly = KnockbackHudViewModel.SlotsOf(new KnockbackLoadout(), KnockbackSkill.Bomb);
            Assert.AreEqual(KnockbackItemKind.Bomb, bombOnly.Single().Kind);
        }
    }
}
