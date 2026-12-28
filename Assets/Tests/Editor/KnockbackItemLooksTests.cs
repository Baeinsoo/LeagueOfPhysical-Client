using System.Collections.Generic;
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
            KnockbackItemKind.Glove, KnockbackItemKind.Rapid,
        };

        [Test]
        public void AddressOf_AllExist()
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
        public void 속사는_쓴_뒤에도_빠른_동안_칸과_배지가_남는다()
        {
            var loadout = new KnockbackLoadout { GloveLevel = 1 };
            CollectionAssert.AreEqual(new[] { KnockbackItemKind.Glove, KnockbackItemKind.Shield, KnockbackItemKind.Rapid },
                KnockbackHudViewModel.SlotsOf(loadout, KnockbackSkill.Shield, rapidOn: true).Select(s => s.Kind).ToArray());
            CollectionAssert.AreEqual(new[] { KnockbackItemKind.Glove, KnockbackItemKind.Rapid },
                KnockbackHudViewModel.SlotsOf(loadout, KnockbackSkill.Rapid).Select(s => s.Kind).ToArray());

            var body = new GameFramework.World.Entity("a");
            body.Add(new KnockbackGun(3) { RapidEndTick = 100 });
            CollectionAssert.AreEqual(new[] { KnockbackHeadBadge.Rapid }, KnockbackHeadDisplay.BadgesOf(body, 99));
            CollectionAssert.IsEmpty(KnockbackHeadDisplay.BadgesOf(body, 100));
        }

        [Test]
        public void 충전_표시는_속사_중에_짧은_칸으로_센다()
        {
            var config = KnockbackServerCorrectionHandlerTests.Config;
            var gun = new KnockbackGun(3) { Ammo = 1, NextReloadTick = 135, RapidEndTick = 350 };
            Assert.AreEqual(35, KnockbackPadViewModel.ReloadTicksOf(gun, config));
            gun.NextReloadTick = 350 + 48;
            Assert.AreEqual(48, KnockbackPadViewModel.ReloadTicksOf(gun, config));
        }

        [Test]
        public void 시간이_다_된_캡슐은_터지는_그림이_없다()
        {
            var all = new List<KnockbackCapsules.Capsule>
            {
                new KnockbackCapsules.Capsule(1, UnityEngine.Vector2.zero, 0, KnockbackCapsules.Unbroken, 750),
                new KnockbackCapsules.Capsule(2, UnityEngine.Vector2.zero, 0, 200, 750),
            };
            Assert.IsTrue(KnockbackCapsuleView.TimedOut(all, 1, 750));
            Assert.IsFalse(KnockbackCapsuleView.TimedOut(all, 2, 200), "깨진 것은 터진다");
        }

        [Test]
        public void 조용히_지운_캡슐이_깨진_것이었으면_늦게라도_터진다()
        {
            var timedOut = new KnockbackCapsules.Capsule(1, UnityEngine.Vector2.zero, 0, 750, 750);
            var brokenLate = new KnockbackCapsules.Capsule(1, UnityEngine.Vector2.zero, 0, 745, 750);
            Assert.IsFalse(KnockbackCapsuleView.BrokenBeforeExpiry(timedOut));
            Assert.IsTrue(KnockbackCapsuleView.BrokenBeforeExpiry(brokenLate));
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
