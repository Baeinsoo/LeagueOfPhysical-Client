using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>
    /// EntitySnap.proto의 스턴 필드가 AutoMapper convention(ForMember 없이 이름만 맞춰 매핑)으로
    /// 실제로 옮겨지는지 확인한다. ProtoMapperProfile은 이 필드들을 명시적으로 다루지 않으므로,
    /// convention이 깨지면 클라가 항상 0을 보게 되는데 그걸 잡아낼 테스트가 이거뿐이다.
    /// </summary>
    public class StunFieldMapperTests
    {
        [Test]
        public void 멈춤_종료틱이_AutoMapper_컨벤션으로_옮겨진다()
        {
            var proto = new global::EntitySnap { StunEndTick = 1234 };

            EntitySnap mapped = MapperConfig.mapper.Map<EntitySnap>(proto);

            Assert.AreEqual(1234, mapped.stunEndTick);
        }

        [Test]
        public void 무적_종료틱이_AutoMapper_컨벤션으로_옮겨진다()
        {
            var proto = new global::EntitySnap { InvulnEndTick = 5678 };

            EntitySnap mapped = MapperConfig.mapper.Map<EntitySnap>(proto);

            Assert.AreEqual(5678, mapped.invulnEndTick);
        }

        [Test]
        public void 물풍선_양궁에서_깎인_칸이_와이어와_AutoMapper를_건넌다()
        {
            var sent = new global::EntitySnap { Score = 21, ArcheryLost = 5 };
            var proto = global::EntitySnap.Parser.ParseFrom(Google.Protobuf.MessageExtensions.ToByteArray(sent));

            Assert.AreEqual(5, MapperConfig.mapper.Map<EntitySnap>(proto).archeryLost);
        }

        [Test]
        public void 스태미나_탈진이_와이어와_AutoMapper를_건넌다()
        {
            var sent = new global::EntitySnap { StaminaExhausted = true };
            var proto = global::EntitySnap.Parser.ParseFrom(Google.Protobuf.MessageExtensions.ToByteArray(sent));

            EntitySnap mapped = MapperConfig.mapper.Map<EntitySnap>(proto);

            Assert.IsTrue(mapped.staminaExhausted);
        }

        [Test]
        public void 스카이다이브_이동_상태가_와이어와_AutoMapper를_건넌다()
        {
            var sent = new global::EntitySnap { MotionState = (int)SkydiveMotionState.Skydiving };
            var proto = global::EntitySnap.Parser.ParseFrom(Google.Protobuf.MessageExtensions.ToByteArray(sent));

            EntitySnap mapped = MapperConfig.mapper.Map<EntitySnap>(proto);

            Assert.AreEqual((int)SkydiveMotionState.Skydiving, mapped.motionState);
        }

        [Test]
        public void 왕주먹과_속사가_와이어와_AutoMapper를_건넌다()
        {
            var sent = new global::EntitySnap { KnockbackGloveLevel = 2, KnockbackRapidEndTick = 777 };
            var proto = global::EntitySnap.Parser.ParseFrom(Google.Protobuf.MessageExtensions.ToByteArray(sent));

            EntitySnap mapped = MapperConfig.mapper.Map<EntitySnap>(proto);

            Assert.AreEqual(2, mapped.knockbackGloveLevel);
            Assert.AreEqual(777, mapped.knockbackRapidEndTick);
        }

        [Test]
        public void 스킬_칸이_와이어와_AutoMapper를_건넌다()
        {
            var sent = new global::EntitySnap { KnockbackSkill = (int)KnockbackSkill.Shield };
            var proto = global::EntitySnap.Parser.ParseFrom(Google.Protobuf.MessageExtensions.ToByteArray(sent));

            EntitySnap mapped = MapperConfig.mapper.Map<EntitySnap>(proto);

            Assert.AreEqual((int)KnockbackSkill.Shield, mapped.knockbackSkill);
        }

        [Test]
        public void 넉백_총_상태가_와이어와_AutoMapper를_건넌다()
        {
            var sent = new global::EntitySnap { KnockbackAmmo = 2, KnockbackNextReloadTick = long.MaxValue, KnockbackCooldownEndTick = 77 };
            var proto = global::EntitySnap.Parser.ParseFrom(Google.Protobuf.MessageExtensions.ToByteArray(sent));

            EntitySnap mapped = MapperConfig.mapper.Map<EntitySnap>(proto);

            Assert.AreEqual(2, mapped.knockbackAmmo);
            Assert.AreEqual(long.MaxValue, mapped.knockbackNextReloadTick);
            Assert.AreEqual(77, mapped.knockbackCooldownEndTick);
        }

        [Test]
        public void 스카이다이브_쓰러짐이_와이어와_AutoMapper를_건넌다()
        {
            var sent = new global::EntitySnap { DownedStartTick = 100, DownedEndTick = 150, DownedCause = 3 };
            var proto = global::EntitySnap.Parser.ParseFrom(Google.Protobuf.MessageExtensions.ToByteArray(sent));

            EntitySnap mapped = MapperConfig.mapper.Map<EntitySnap>(proto);

            Assert.AreEqual(100, mapped.downedStartTick);
            Assert.AreEqual(150, mapped.downedEndTick);
            Assert.AreEqual(3, mapped.downedCause);
        }
    }
}
