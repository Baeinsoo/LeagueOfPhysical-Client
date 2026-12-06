using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>넉백 결과 기록(spec §5): 내 장외·연쇄, 명중률(쏜 적 없으면·판이 안 끝났으면 안 적음), 최고 위험도. HUD 막대·점 포함.</summary>
    public class KnockbackRecordTrackerTests
    {
        [Test]
        public void Kos_CountsMineOnly_ChainSeparately()
        {
            var t = new KnockbackRecordTracker();
            t.ObservePlayers(new List<KoPlayer>
            {
                new KoPlayer("a", 10, "me", false, 0),
                new KoPlayer("b", 20, "me", true, 0),
                new KoPlayer("c", 30, "x", true, 0),
                new KoPlayer("d", 40, "", false, 0),
                new KoPlayer("e", -1, "me", false, 0),
            }, "me");
            Assert.AreEqual(2, t.Kos);
            Assert.AreEqual(1, t.ChainKos);
            t.ObservePlayers(new List<KoPlayer> { new KoPlayer("f", 50, "old", false, 0) }, null, "old");
            Assert.AreEqual(2, t.Kos, "줄지 않는다");
        }

        [Test]
        public void Accuracy_NoShots_NotRecorded()
        {
            var t = new KnockbackRecordTracker();
            t.ObserveFx(new KnockbackFx(KnockbackFxKind.ShotFired, Vector3.zero, "me", mine: true, fireTick: 1));
            Assert.IsNull(t.Accuracy, "예측 쏨은 안 센다 — 되감기로 지워질 수 있다");
        }

        [Test]
        public void Accuracy_HitsOverShots()
        {
            var t = new KnockbackRecordTracker();
            for (int i = 0; i < 3; i++) t.ObserveFx(new KnockbackFx(KnockbackFxKind.ShotConfirmed, Vector3.zero, "me", mine: true, fireTick: 1 + i));
            t.ObserveFx(new KnockbackFx(KnockbackFxKind.ShotConfirmed, Vector3.zero, "me", mine: true, fireTick: 1));
            t.ObserveFx(new KnockbackFx(KnockbackFxKind.ShotFired, Vector3.zero, "me", mine: true, fireTick: 9));
            t.ObserveFx(new KnockbackFx(KnockbackFxKind.ShotConfirmed, Vector3.zero, "you", fireTick: 5));
            t.ObserveFx(new KnockbackFx(KnockbackFxKind.Hit, Vector3.zero, "me", "you", mine: true, fireTick: 1));
            t.ObserveFx(new KnockbackFx(KnockbackFxKind.Hit, Vector3.zero, "you", "me", aboutMe: true));
            Assert.AreEqual(33.3, t.Accuracy.Value, 1e-9);
        }

        [Test]
        public void Accuracy_BombCatchingThree_IsOneHit()
        {
            var t = new KnockbackRecordTracker();
            for (int i = 0; i < 4; i++) t.ObserveFx(new KnockbackFx(KnockbackFxKind.ShotConfirmed, Vector3.zero, "me", mine: true, fireTick: 10 + i));
            //  폭탄 한 발(fireTick 13)이 셋을 날림 — 서버는 맞은 사람마다 사건을 보낸다.
            foreach (var victim in new[] { "a", "b", "c" })
                t.ObserveFx(new KnockbackFx(KnockbackFxKind.Hit, Vector3.zero, "me", victim, mine: true, fireTick: 13));
            Assert.AreEqual(25.0, t.Accuracy.Value, 1e-9);
        }

        [Test]
        public void PeakDanger_Max()
        {
            var t = new KnockbackRecordTracker();
            t.ObserveDanger(48);
            t.ObserveDanger(120);
            t.ObserveDanger(0);
            Assert.AreEqual(120, t.PeakDanger);
            Assert.AreEqual(RecordFormat.Percent, KnockbackRecordMetrics.PeakDanger.Format, "위험도는 %로 보인다 — '90회'가 아니다");
        }

        [Test]
        public void Hud_DangerBar_And_Roster()
        {
            Assert.AreEqual(0f, LOP.UI.KnockbackHudViewModel.DangerBarPercent(0));
            Assert.AreEqual(40f, LOP.UI.KnockbackHudViewModel.DangerBarPercent(60), 1e-4f);
            Assert.AreEqual(100f, LOP.UI.KnockbackHudViewModel.DangerBarPercent(300));
            string roster = LOP.UI.KnockbackHudViewModel.RosterTextFor(new List<KoPlayer>
            {
                new KoPlayer("a", -1, "", false, 0), new KoPlayer("b", 5, "a", false, 0),
            }, 0, 0);
            Assert.AreEqual(2, roster.Split('●').Length - 1);
            StringAssert.StartsWith("<color=#FFFFFF>", roster);
            StringAssert.Contains("<color=#737380>", roster, "떨어진 사람은 회색");
        }
    }
}
