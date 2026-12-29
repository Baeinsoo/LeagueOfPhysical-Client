using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    public class KnockbackDangerLimitTests
    {
        [Test]
        public void 한계가_가까우면_숫자에_한계를_같이_적는다()
        {
            Assert.AreEqual("249%", KnockbackDamageLabel.TextFor(249, 300));
            Assert.AreEqual("250/300", KnockbackDamageLabel.TextFor(250, 300));
            Assert.AreEqual("300/300", KnockbackDamageLabel.TextFor(312, 300), "이긴 뒤 더 올라도 한계를 넘겨 적지 않는다");
            Assert.AreEqual("280%", KnockbackDamageLabel.TextFor(280, 0), "한계가 없는 맵");
        }

        [Test]
        public void 껐다_켜도_머리_위_글자는_화면에_붙은_것을_가리킨다()
        {
            var entry = KnockbackDamageLabel.Create("t", Resources.Load<PanelSettings>("UI/WorldSpaceNameplatePanelSettings"),
                Resources.Load<VisualTreeAsset>("UI/KnockbackDamageLabel"));
            try
            {
                entry.shownPercent = 120;
                KnockbackDamageLabel.SetVisible(entry, false);
                KnockbackDamageLabel.SetVisible(entry, true);

                var root = entry.go.GetComponent<UIDocument>().rootVisualElement;
                Assert.AreSame(root.Q<Label>("percent-text"), entry.label);
                Assert.AreSame(root.Q<Label>("name-text"), entry.name);
                Assert.AreEqual(int.MinValue, entry.shownPercent, "새 글자에 숫자를 다시 써야 한다");
            }
            finally { Object.DestroyImmediate(entry.go); }
        }

        [Test]
        public void 뚜껑은_한계_직전에만_덜컹거린다()
        {
            Assert.IsFalse(KnockbackLimitOutView.ShowsLid(279, 300));
            Assert.IsTrue(KnockbackLimitOutView.ShowsLid(280, 300));
            Assert.IsFalse(KnockbackLimitOutView.ShowsLid(999, 0));
        }

        [Test]
        public void 장갑은_튀어나왔다_들어가고_뚜껑은_다시_닫힌다()
        {
            Assert.AreEqual(0f, KnockbackLimitOutView.SpringHeight(0f));
            Assert.AreEqual(KnockbackLimitOutView.SpringTop,
                KnockbackLimitOutView.SpringHeight(KnockbackLimitOutView.OpenSeconds + KnockbackLimitOutView.PunchSeconds), 0.01f);
            Assert.AreEqual(0f, KnockbackLimitOutView.SpringHeight(KnockbackLimitOutView.RetractUntil));
            Assert.Greater(KnockbackLimitOutView.LidAngle(0.3f), 90f);
            Assert.AreEqual(0f, KnockbackLimitOutView.LidAngle(KnockbackLimitOutView.CloseUntil), 0.01f);
        }

        [Test]
        public void 내가_한계로_탈락하면_날아가는_동안_카메라가_머문다()
        {
            Assert.IsTrue(KnockbackHudCoordinator.HoldsOnMyLaunch(true, 0.5f));
            Assert.IsFalse(KnockbackHudCoordinator.HoldsOnMyLaunch(true, KnockbackLimitOutView.CloseUntil));
            Assert.IsFalse(KnockbackHudCoordinator.HoldsOnMyLaunch(false, 0f), "맞아서 떨어지면 바로 관전");
        }

        [Test]
        public void 서버가_알린_한계_탈락이_자막까지_간다()
        {
            var state = new KnockbackClientState();
            var message = new KnockbackStateToC { Version = 1 };
            message.Players.Add(new KnockbackPlayerWire { EntityId = "a", EliminatedTick = 10, LimitOut = true });
            message.Players.Add(new KnockbackPlayerWire { EntityId = "b", EliminatedTick = 11 });
            state.Apply(message);
            CollectionAssert.AreEquivalent(new[] { "a" }, state.LimitOuts);

            var players = state.SnapshotKoPlayers();
            Assert.IsTrue(players.Find(p => p.Id == "a").LimitOut);
            Assert.IsFalse(players.Find(p => p.Id == "b").LimitOut);

            Assert.AreEqual("B 선수, 한계 초과!", KnockbackKoFeed.Line(null, "B", false, 1, "무대 밖으로", limitOut: true));
            Assert.AreEqual("A > B 장외!", KnockbackKoFeed.Line("A", "B", false, 1, limitOut: true));
        }
    }
}
