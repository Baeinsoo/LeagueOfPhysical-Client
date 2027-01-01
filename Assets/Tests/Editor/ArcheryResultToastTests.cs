using System.Collections.Generic;
using LOP.UI;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    //  결과를 한 줄로 알리는 말. 점수 차이와 벌어지는 칸 수가 규칙과 맞아야 한다.
    public class ArcheryResultToastTests
    {
        private static string Say(string me, int roster, params (string id, int points)[] shots)
        {
            var list = new List<ArcheryRoundPlacement>();
            foreach (var s in shots) { list.Add(new ArcheryRoundPlacement(s.id, s.points > 0, Vector2.zero, 0f, 0, s.points)); }
            return ArcheryShootOffHudViewModel.ResultToast(list, me, roster, id => "[" + id + "]", new ArcherySteps(), 0);
        }

        [Test]
        public void 둘만_남으면서_막판이면_둘_다_알린다()
        {
            StringAssert.Contains("막판", ArcheryShootOffHudViewModel.HeadsUpToast(ArcheryHeadsUp.Duel, 2));
            StringAssert.Contains("2칸", ArcheryShootOffHudViewModel.HeadsUpToast(ArcheryHeadsUp.Duel, 2));
            Assert.AreEqual("둘만 남았다!", ArcheryShootOffHudViewModel.HeadsUpToast(ArcheryHeadsUp.Duel, 0));
            StringAssert.StartsWith("막판!", ArcheryShootOffHudViewModel.HeadsUpToast(ArcheryHeadsUp.Final, 2));
        }

        [Test]
        public void 라운드_규칙은_막판이_먼저고_10점_안내는_둘째에만_한다()
        {
            StringAssert.Contains("2칸 더", ArcheryShootOffHudViewModel.RuleToast(3, true, 2, 0, false));
            StringAssert.Contains("10점", ArcheryShootOffHudViewModel.RuleToast(1, false, 0, 1, false));
            Assert.IsNull(ArcheryShootOffHudViewModel.RuleToast(2, false, 0, 1, false));
            Assert.AreEqual("마지막 한 발!", ArcheryShootOffHudViewModel.RuleToast(4, false, 0, 1, true));
        }

        [Test]
        public void 내_자리에_따라_다르게_말한다()
        {
            Assert.AreEqual("내가 1등! 못 따라온 사람은 큰일!", Say("a", 2, ("a", 9), ("b", 7)));
            Assert.AreEqual("공동 1등! 나는 그대로", Say("a", 3, ("a", 9), ("b", 9), ("c", 7)));
            Assert.AreEqual("1등보다 2점 모자라서 2칸 벌어져요", Say("b", 2, ("a", 9), ("b", 7)));
            Assert.AreEqual("1등보다 9점 모자라서 3칸 벌어져요", Say("b", 2, ("a", 10), ("b", 1)));
            Assert.AreEqual("모두 똑같이 쐈어요. 모두 무사해요!", Say("a", 2, ("a", 5), ("b", 5)));
        }

        [Test]
        public void 떨어져서_안_쏜_사람에게는_1등만_알린다()
            => Assert.AreEqual("[a] 1등!", Say("z", 3, ("a", 9), ("b", 7)));

        [Test]
        public void 누가_10점을_쏘면_한_칸_더라고_말한다()
        {
            string Push(string me, params (string id, int points)[] shots)
            {
                var list = new List<ArcheryRoundPlacement>();
                foreach (var s in shots) { list.Add(new ArcheryRoundPlacement(s.id, s.points > 0, Vector2.zero, 0f, 0, s.points)); }
                return ArcheryShootOffHudViewModel.ResultToast(list, me, 3, id => "[" + id + "]", new ArcherySteps(tenPush: 1), 0);
            }
            Assert.AreEqual("나의 10점! 모두 1칸 더!", Push("a", ("a", 10), ("b", 9), ("c", 7)));
            Assert.AreEqual("10점! 못 쏜 사람은 1칸 더!", Push("a", ("a", 10), ("b", 10), ("c", 7)));
            Assert.AreEqual("[a] 10점! 나는 2칸 벌어져요", Push("b", ("a", 10), ("b", 9), ("c", 7)));
            Assert.AreEqual("10점이 2명! 나는 4칸 벌어져요", Push("c", ("a", 10), ("b", 10), ("c", 0)));
            Assert.AreEqual("[a] 10점! 모두 1칸 더!", Push("z", ("a", 10), ("b", 9)));
            Assert.AreEqual("모두 똑같이 쐈어요. 모두 무사해요!", Push("a", ("a", 10), ("b", 10), ("c", 10)));
            Assert.AreEqual("내가 1등! 못 따라온 사람은 큰일!", Push("a", ("a", 9), ("b", 8)), "10점이 아니면 예전 그대로");
        }

        [Test]
        public void 세트는_합계와_벌어질_칸을_말한다()
        {
            string Set(string me, int roster, int round, params (string id, int points)[] sums)
            {
                var list = new List<ArcheryRoundPlacement>();
                foreach (var s in sums) { list.Add(new ArcheryRoundPlacement(s.id, s.points > 0, Vector2.zero, 0f, 0, s.points)); }
                return ArcheryShootOffHudViewModel.SetToast(list, me, roster, id => "[" + id + "]", new ArcherySteps(5, 5, 0, 4, 2, 27), round);
            }
            Assert.AreEqual("1등 28점, 나 26점 · 2칸 벌어져요", Set("b", 3, 0, ("a", 28), ("b", 26), ("c", 20)));
            Assert.AreEqual("1등 28점, 나 26점 · 4칸 벌어져요", Set("b", 3, 3, ("a", 28), ("b", 26), ("c", 20)), "막판 벌칙까지");
            Assert.AreEqual("내가 1등! 나는 무사해!", Set("a", 2, 0, ("a", 28), ("b", 26)));
            Assert.AreEqual("공동 1등! 나는 무사해!", Set("a", 3, 0, ("a", 28), ("b", 28), ("c", 20)));
            Assert.AreEqual("모두 같은 점수! 모두 무사해요", Set("a", 2, 0, ("a", 0), ("b", 0)));
            Assert.AreEqual("[a] 1등!", Set("z", 3, 0, ("a", 28), ("b", 26)));
            Assert.AreEqual("27점보다 3점 모자라서 3칸 벌어져요", Set("a", 1, 0, ("a", 24)));
            Assert.AreEqual("좋아요! 발판이 그대로예요", Set("a", 1, 0, ("a", 29)));
        }

        [Test]
        public void 혼자면_10점과_견준다()
        {
            Assert.AreEqual("좋아요! 발판이 그대로예요", Say("a", 1, ("a", 10)));
            Assert.AreEqual("2점 모자라서 2칸 벌어져요", Say("a", 1, ("a", 8)));
        }
    }
}
