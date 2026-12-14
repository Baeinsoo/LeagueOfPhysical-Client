using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>
    /// 늦은 날갯짓 2단계(spec 2026-12-14 §9): 내 새만 되감을 때 미결 날갯짓을 다시 넣는다. 창이 없으면 넣지 않고(1단계처럼 출렁임),
    /// 준비 기록이 없으면 무효로 결론 나 역시 넣지 않는다 — 둘 다 조용히 꺼지므로 만드는 곳에서 지킨다.
    /// </summary>
    public class FlappyBirdCreatorLateFlapTests
    {
        static GameFramework.World.EntityRegistry Create(string id)
        {
            var registry = new GameFramework.World.EntityRegistry();
            new FlappyBirdCreator(new RigGameDataStore { userEntityId = "me" }, new PlayerContext(), registry, FlappyCorrectionFixture.Config())
                .Create(new CharacterCreationData { entityId = id, visualId = "", characterCode = "" });
            return registry;
        }

        [Test]
        public void 내_새는_서버와_같은_창과_준비_기록을_갖는다()
        {
            var me = Create("me").Get("me");

            Assert.AreEqual(FlappyLateFlap.WindowTicks, me.Get<InputBuffer>().LateOneShotWindow);
            Assert.IsNotNull(me.Get<OneShotReadiness>());
        }

        [Test]
        public void 남의_새는_켜지_않는다()
        {
            var other = Create("other").Get("other");

            Assert.AreEqual(0, other.Get<InputBuffer>().LateOneShotWindow);
        }
    }
}
