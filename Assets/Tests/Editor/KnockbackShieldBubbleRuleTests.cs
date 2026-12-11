using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class KnockbackShieldBubbleRuleTests
    {
        private KnockbackShieldBubbleRule rule;

        [SetUp]
        public void SetUp() => rule = new KnockbackShieldBubbleRule();

        [Test]
        public void ConfirmedBlock_HidesEvenIfStaleSnapshotSaysShield_UntilNewShieldPicked()
        {
            rule.OnBlocked("a", confirmed: true, now: 0f);
            Assert.IsFalse(rule.Shows("a", KnockbackSkill.Shield, false, now: 5f), "낡은 스냅샷의 방패 — 시간이 지나도 다시 켜지 않는다");
            rule.OnShieldPicked("a");
            Assert.IsTrue(rule.Shows("a", KnockbackSkill.Shield, false, now: 5.01f), "새 방패를 주우면 바로 켠다");
        }

        [Test]
        public void PredictedBlock_WaitsForServer_ThenTrustsShieldIfUnconfirmed()
        {
            rule.OnBlocked("me", confirmed: false, now: 0f);
            Assert.IsFalse(rule.Shows("me", KnockbackSkill.Shield, false, now: 0.3f), "서버 확인을 기다리는 동안은 끈다");
            Assert.IsTrue(rule.Shows("me", KnockbackSkill.Shield, false, now: KnockbackShieldBubbleRule.UnconfirmedGraceSeconds + 0.01f),
                "서버가 막음을 끝내 알리지 않으면 예측이 틀린 것 — 방패를 다시 보인다");
            rule.OnBlocked("me", confirmed: true, now: 2f);
            Assert.IsFalse(rule.Shows("me", KnockbackSkill.Shield, false, now: 9f));
        }

        [Test]
        public void ConfirmAfterPredict_KeepsHidden()
        {
            rule.OnBlocked("me", confirmed: false, now: 0f);
            rule.OnBlocked("me", confirmed: true, now: 0.2f);
            Assert.IsFalse(rule.Shows("me", KnockbackSkill.Shield, false, now: 3f));
        }

        [Test]
        public void NoBlock_FollowsSkill()
        {
            Assert.IsTrue(rule.Shows("a", KnockbackSkill.Shield, false, 0f));
            Assert.IsFalse(rule.Shows("a", KnockbackSkill.None, false, 0f));
            Assert.IsFalse(rule.Shows("a", KnockbackSkill.Shield, true, 0f), "탈락하면 없다");
        }

        [Test]
        public void Shards_SixUnitDirections_LeanAwayFromShot()
        {
            var dirs = KnockbackShieldBubbleRule.ShardDirections(new Vector2(1f, 0f));
            Assert.AreEqual(6, dirs.Length);
            float forward = 0f;
            foreach (var d in dirs)
            {
                Assert.AreEqual(1f, d.magnitude, 1e-4f);
                forward += d.x;
            }
            Assert.Greater(forward, 0f, "탄이 날아가던 쪽으로 더 튄다");
            Assert.AreNotEqual(dirs[0], dirs[1]);
        }
    }
}
