using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ArcheryShootOffResultLayoutTests
    {
        [Test]
        public void 색은_id_문자열_순서로_정해지고_누구_화면에서나_같다()
        {
            var a = ArcheryShootOffResultLayout.Roster(new[] { "b", "a", "c" });
            var b = ArcheryShootOffResultLayout.Roster(new[] { "c", "b", "a" });
            Assert.AreEqual(ArcheryShootOffResultLayout.ColorOf(a, "a"), ArcheryShootOffResultLayout.ColorOf(b, "a"));
            Assert.AreEqual(new Color(1f, 0x4F / 255f, 0x5E / 255f), ArcheryShootOffResultLayout.ColorOf(a, "a"));
        }

        [Test]
        public void 여덟_명까지는_모두_다른_색이고_아홉_번째는_첫_색으로_돈다()
        {
            var roster = ArcheryShootOffResultLayout.Roster(new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9" });
            var seen = new HashSet<Color>();
            for (int i = 1; i <= 8; i++)
            {
                Assert.IsTrue(seen.Add(ArcheryShootOffResultLayout.ColorOf(roster, i.ToString())), $"{i}번째 색이 겹친다");
            }
            Assert.AreEqual(ArcheryShootOffResultLayout.ColorOf(roster, "1"), ArcheryShootOffResultLayout.ColorOf(roster, "9"));
        }

        [Test]
        public void 명단에_없는_사람은_흰색()
        {
            var roster = ArcheryShootOffResultLayout.Roster(new[] { "a" });
            Assert.AreEqual(Color.white, ArcheryShootOffResultLayout.ColorOf(roster, "gone"));
        }

        // ArcheryShootOffHudViewModel.NameOf가 쓰는 식 그대로 — 룩(표시 이름)이 없으면 번호, 있으면 그 이름.
        [Test]
        public void 이름은_룩이_없으면_번호()
        {
            var registry = new GameFramework.World.EntityRegistry();
            var roster = ArcheryShootOffResultLayout.Roster(new[] { "b", "a" });
            Assert.AreEqual("1P 선수", ArcheryShootOffResultLayout.NameOf(registry, roster, "a"));
            Assert.AreEqual("2P 선수", ArcheryShootOffResultLayout.NameOf(registry, roster, "b"));
        }

        [Test]
        public void 이름은_룩이_있으면_그_이름이고_번호가_아니다()
        {
            var registry = new GameFramework.World.EntityRegistry();
            var entity = new GameFramework.World.Entity("a");
            entity.Add(new PlayerLook(null, "Kim", 1));
            registry.Add(entity);

            var roster = ArcheryShootOffResultLayout.Roster(new[] { "b", "a" });
            string name = ArcheryShootOffResultLayout.NameOf(registry, roster, "a");
            Assert.AreEqual("Kim", name);
            Assert.IsFalse(name.Contains("1P"));
        }
    }
}
