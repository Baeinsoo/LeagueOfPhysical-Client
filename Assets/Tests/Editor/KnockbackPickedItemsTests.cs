using System.Collections.Generic;
using NUnit.Framework;

namespace LOP.Tests
{
    public class KnockbackPickedItemsTests
    {
        [Test]
        public void Picked_NotRedrawn_WhileStateStillLists()
        {
            var picked = new KnockbackPickedItems();
            picked.MarkPicked(7);
            picked.Forget(new HashSet<int> { 7 });
            Assert.IsFalse(picked.ShouldDraw(7), "빨려 든 뒤 상태가 늦게 와도 바닥에 다시 그리지 않는다");
            Assert.IsTrue(picked.ShouldDraw(8));
        }

        [Test]
        public void Forgotten_WhenStateDropsIt()
        {
            var picked = new KnockbackPickedItems();
            picked.MarkPicked(7);
            picked.Forget(new HashSet<int>());
            Assert.IsTrue(picked.ShouldDraw(7), "목록에서 빠졌으면 잊는다(같은 번호가 다시 와도 그린다)");
        }
    }
}
