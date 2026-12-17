using System.Collections.Generic;
using LOP.UI;
using NUnit.Framework;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace LOP.Tests
{
    /// <summary>HUD 2단계 리뷰에서 미뤘던 것 — 다시 생긴 몸의 흔들림, 매 프레임 할당, 남의 몸 배지 경로.</summary>
    public class KnockbackHudDeferredTests
    {
        // ── 흔들림: 몸이 새로 생기거나 다시 접속한 직후의 첫 값은 맞음이 아니다 ──

        [Test]
        public void 몸이_생긴_직후_스냅이_실제_값을_넣어도_흔들지_않는다()
        {
            var shake = new KnockbackHitShake();
            Assert.IsFalse(shake.Observe("me", 0, time: 10f), "처음 본 값");
            Assert.IsFalse(shake.Observe("me", 60, time: 10.05f), "재접속: 생성 데이터 0 → 첫 스냅 60");
            Assert.IsTrue(shake.Observe("me", 72, time: 11f), "자리 잡은 뒤 맞으면 흔든다");
        }

        [Test]
        public void 몸이_바뀌거나_사라졌다_돌아오면_다시_처음부터()
        {
            var shake = new KnockbackHitShake();
            shake.Observe("me", 0, 0f);
            Assert.IsTrue(shake.Observe("me", 12, 5f), "양성 대조");
            Assert.IsFalse(shake.Observe("me2", 40, 6f), "되살아나 새 몸 — 처음 본 값");
            Assert.IsFalse(shake.Observe("me2", 60, 6.1f), "새 몸의 첫 스냅");
            shake.Observe(null, -1, 7f);
            Assert.IsFalse(shake.Observe("me2", 90, 8f), "몸이 없다가 돌아옴");
            Assert.IsFalse(shake.Observe("me2", 91, 9f), "위험 지대 +1은 여전히 아님");
            Assert.IsTrue(shake.Observe("me2", 103, 10f));
        }

        // ── 매 프레임 할당 없음 ──

        [Test]
        public void 배지_채우기는_할당하지_않는다()
        {
            var entity = new GameFramework.World.Entity("foe");
            entity.Add(new KnockbackGun(3) { Skill = KnockbackSkill.Bomb });
            entity.Add(new KnockbackLoadout { SuperGauge = KnockbackLoadout.MaxSuperGauge });
            var into = new List<KnockbackHeadBadge>(KnockbackHeadDisplay.MaxBadges + 1);
            KnockbackHeadDisplay.FillBadgesOf(entity, into);   // 처음 한 번(JIT)은 빼고 잰다
            Assert.That(() => KnockbackHeadDisplay.FillBadgesOf(entity, into), Is.Not.AllocatingGCMemory());
            CollectionAssert.AreEqual(new[] { KnockbackHeadBadge.Bomb, KnockbackHeadBadge.Super }, into, "채우기 전에 비우고 다시 채운다");
        }

        [Test]
        public void 원_상태는_박싱_없이_값으로_비교된다()
        {
            Assert.IsTrue(typeof(System.IEquatable<KnockbackZoneStatus>).IsAssignableFrom(typeof(KnockbackZoneStatus)),
                "R3 ReactiveProperty가 기본 비교로 매 프레임 박싱하지 않게");
            var a = new KnockbackZoneStatus("원 공개까지 6초", KnockbackZoneTone.Calm, 0.5f);
            Assert.IsTrue(a.Equals(new KnockbackZoneStatus("원 공개까지 6초", KnockbackZoneTone.Calm, 0.5f)));
            Assert.IsFalse(a.Equals(new KnockbackZoneStatus("원 공개까지 5초", KnockbackZoneTone.Calm, 0.5f)));
            Assert.IsFalse(a.Equals(new KnockbackZoneStatus("원 공개까지 6초", KnockbackZoneTone.Shrinking, 0.5f)));
            Assert.IsFalse(a.Equals(new KnockbackZoneStatus("원 공개까지 6초", KnockbackZoneTone.Calm, 0.4f)));
        }

        [Test]
        public void 원_글자는_같은_초면_같은_문자열을_다시_쓴다()
        {
            var stages = new ZoneStage[0];
            string first = KnockbackHudViewModel.ZoneTextFor(stages, tick: 0, interval: 0.02f, firstRevealTick: 400, lastStageIndex: 2);
            string again = KnockbackHudViewModel.ZoneTextFor(stages, tick: 10, interval: 0.02f, firstRevealTick: 400, lastStageIndex: 2);
            Assert.AreEqual("원 공개까지 8초", first);
            Assert.AreSame(first, again, "같은 초 동안 매 프레임 새 문자열을 만들지 않는다");
        }

        // ── 남의 몸 배지: 와이어 → AutoMapper → 남의 몸 적용 → 머리 위 배지 ──

        [Test]
        public void 남의_몸_스냅의_스킬과_필살기_게이지가_머리_위_배지까지_간다()
        {
            var sent = new global::EntitySnap { EntityId = "foe", KnockbackSkill = (int)KnockbackSkill.Shield, KnockbackSuperGauge = KnockbackLoadout.MaxSuperGauge };
            var proto = global::EntitySnap.Parser.ParseFrom(Google.Protobuf.MessageExtensions.ToByteArray(sent));
            EntitySnap mapped = MapperConfig.mapper.Map<EntitySnap>(proto);

            //  클라가 남의 몸을 만들 때 붙이는 부품 그대로(KnockbackPlayerCreator).
            var foe = new GameFramework.World.Entity("foe");
            foe.Add(new KnockbackGun(3));
            foe.Add(new KnockbackBody());
            foe.Add(new KnockbackLoadout());
            Assert.AreEqual(0, KnockbackHeadDisplay.Badges(KnockbackSkill.None, false).Count, "스냅 전엔 배지 없음");

            var handler = (GameEntityMessageHandler)System.Runtime.Serialization.FormatterServices
                .GetUninitializedObject(typeof(GameEntityMessageHandler));
            typeof(GameEntityMessageHandler).GetMethod("ApplyRemoteSnapState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(handler, new object[] { foe, proto, mapped });

            CollectionAssert.AreEqual(new[] { KnockbackHeadBadge.Super, KnockbackHeadBadge.Shield }, KnockbackHeadDisplay.BadgesOf(foe));
        }
    }
}
