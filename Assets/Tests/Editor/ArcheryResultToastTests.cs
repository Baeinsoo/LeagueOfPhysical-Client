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
        public void 라운드_규칙은_막판이_먼저고_10점_안내는_둘째에만_한다()
        {
            StringAssert.Contains("10점", ArcheryShootOffHudViewModel.RuleToast(1, false, 0, 1, false));
            Assert.IsNull(ArcheryShootOffHudViewModel.RuleToast(2, false, 0, 1, false));
            Assert.AreEqual("마지막 한 발!", ArcheryShootOffHudViewModel.RuleToast(4, false, 0, 1, true));
        }

        [Test]
        public void 세트_맵은_처음과_막판이_시작할_때만_규칙을_말한다()
        {
            StringAssert.Contains("합계", ArcheryShootOffHudViewModel.RuleToast(0, true, 0, 0, false, 4));
            Assert.IsNull(ArcheryShootOffHudViewModel.RuleToast(1, true, 0, 0, false, 4));
            Assert.AreEqual("막판! 1등이 아니면 2칸 더!", ArcheryShootOffHudViewModel.RuleToast(3, true, 2, 0, false, 4));
            Assert.IsNull(ArcheryShootOffHudViewModel.RuleToast(4, true, 4, 0, false, 4));
            Assert.IsNull(ArcheryShootOffHudViewModel.RuleToast(11, true, 18, 0, true, 4));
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
        public void 세트는_큰일만_말한다()
        {
            Assert.AreEqual("민트 탈락!", ArcheryShootOffHudViewModel.FallToast(1, "민트"));
            Assert.AreEqual("민트, 나 탈락!", ArcheryShootOffHudViewModel.FallToast(2, "민트, 나"));
            Assert.AreEqual("3명 탈락!", ArcheryShootOffHudViewModel.FallToast(3, "민트, 나, 콩"));
            Assert.AreEqual("벼랑 끝 1등!", ArcheryShootOffHudViewModel.HeroToast(ArcherySetHero.Clutch, "나", true));
            Assert.AreEqual("민트, 벼랑 끝 1등!", ArcheryShootOffHudViewModel.HeroToast(ArcherySetHero.Clutch, "민트", false));
            Assert.AreEqual("민트, 1칸 남기고 버텼다!", ArcheryShootOffHudViewModel.HeroToast(ArcherySetHero.NearMiss, "민트", false));
        }

        [Test]
        public void 혼자면_10점과_견준다()
        {
            Assert.AreEqual("좋아요! 발판이 그대로예요", Say("a", 1, ("a", 10)));
            Assert.AreEqual("2점 모자라서 2칸 벌어져요", Say("a", 1, ("a", 8)));
        }
    }
}
