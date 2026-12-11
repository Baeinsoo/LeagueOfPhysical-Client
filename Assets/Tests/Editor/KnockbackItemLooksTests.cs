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
        public void 종류마다_여러_조각으로_된_모양을_짓고_크기는_한_칸_안이다()
        {
            var shapes = new KnockbackShapes();
            var parent = new GameObject("items").transform;
            try
            {
                foreach (var kind in Kinds)
                {
                    var model = KnockbackItemModels.Build(kind, shapes, parent);
                    var renderers = model.GetComponentsInChildren<Renderer>();
                    Assert.GreaterOrEqual(renderers.Length, 3, $"{kind}: 공 하나가 아니라 알아볼 모양");
                    var bounds = renderers[0].bounds;
                    foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                    Assert.LessOrEqual(bounds.size.x, 1.3f, kind.ToString());
                    Assert.LessOrEqual(bounds.size.y, 1.3f, kind.ToString());
                    Assert.LessOrEqual(bounds.size.z, 1.3f, kind.ToString());
                    Assert.Greater(bounds.size.magnitude, 0.4f, $"{kind}: 너무 작으면 안 보인다");
                }
            }
            finally
            {
                Object.DestroyImmediate(parent.gameObject);
                shapes.Dispose();
            }
        }

        [Test]
        public void 폭탄은_불꽃_조각이_있다()
        {
            var shapes = new KnockbackShapes();
            var parent = new GameObject("items").transform;
            try
            {
                var bomb = KnockbackItemModels.Build(KnockbackItemKind.Bomb, shapes, parent);
                Assert.IsNotNull(bomb.transform.Find(KnockbackItemModels.SparkName), "심지 끝 불꽃이 깜박인다");
            }
            finally
            {
                Object.DestroyImmediate(parent.gameObject);
                shapes.Dispose();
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
