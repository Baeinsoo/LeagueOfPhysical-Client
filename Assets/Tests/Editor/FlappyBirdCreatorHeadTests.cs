using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>
    /// 클라가 만드는 새도 기수 머리 모양을 갖는다(spec 2026-12-10). 서버(같은 이름의 서버 시험)와 같은 값이어야 한다 —
    /// 한쪽만 머리를 알면 머리가 닿는 장면마다 되감기가 난다.
    /// </summary>
    public class FlappyBirdCreatorHeadTests
    {
        private static FlappyConfig Config(float headRadius)
            => new FlappyConfig(forwardSpeed: 4.5f, flapImpulse: 10.125f, gravity: 33.75f, maxFallSpeed: 11.25f,
                                bodyRadius: 0.45f, bodyHeight: 0.9f, restitution: 0.35f,
                                stunTime: 0.8f, invulnTime: 0.6f,
                                dashMult: 2f, dashDuration: 0.2f, dashChargeBase: 0.13f, dashChargeDive: 1.2f,
                                headRadius: headRadius, headUp: 0.70f, headBack: 0.07f);

        private static GameFramework.World.Entity Create(float headRadius)
        {
            var registry = new GameFramework.World.EntityRegistry();
            new FlappyBirdCreator(new RigGameDataStore { userEntityId = "me" }, new PlayerContext(), registry, Config(headRadius))
                .Create(new CharacterCreationData { entityId = "me", visualId = "", characterCode = "" });
            return registry.Get("me");
        }

        [Test]
        public void 새는_머리_모양을_갖는다()
        {
            FlappyHead head = Create(0.31f).Get<FlappyHeadShape>().Head;

            Assert.AreEqual(0.31f, head.Radius);
            Assert.AreEqual(0.70f, head.Up);
            Assert.AreEqual(0.07f, head.Back);
        }

        [Test]
        public void 머리_값이_0이면_머리_모양이_없다()
        {
            Assert.IsNull(Create(0f).Get<FlappyHeadShape>());
        }
    }
}
