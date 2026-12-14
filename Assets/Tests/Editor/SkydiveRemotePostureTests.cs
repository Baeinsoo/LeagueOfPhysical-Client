using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>
    /// 남의 몸은 굴리지 않는다 — 자세·이동 상태는 스냅에서 받아야 남의 화면에서도 패러세일·기울기·자세 동작이 보인다.
    /// 이동 상태는 와이어에 없어서 접지로 추정한다(떠 있으면 스카이다이빙).
    /// </summary>
    public class SkydiveRemotePostureTests
    {
        private static GameFramework.World.Entity Remote()
        {
            var entity = new GameFramework.World.Entity("other");
            entity.Add(new Posture());
            entity.Add(new MotionState { Value = SkydiveMotionState.Walking });
            return entity;
        }

        [Test]
        public void 떠서_패러세일이면_그대로_받는다()
        {
            var other = Remote();

            SkydiveServerCorrectionHandler.ApplyRemote(other, new EntitySnap { grounded = false, gliding = true, postureAxis = 0.3f });

            Assert.IsTrue(other.Get<Posture>().Gliding);
            Assert.AreEqual(0.3f, other.Get<Posture>().Axis, 1e-5f);
            Assert.AreEqual(SkydiveMotionState.Skydiving, other.Get<MotionState>().Value);
        }

        [Test]
        public void 땅에_서면_걷기로_돌아온다()
        {
            var other = Remote();
            SkydiveServerCorrectionHandler.ApplyRemote(other, new EntitySnap { grounded = false, gliding = true, postureAxis = 1f });

            SkydiveServerCorrectionHandler.ApplyRemote(other, new EntitySnap { grounded = true, gliding = false, postureAxis = 0f });

            Assert.IsFalse(other.Get<Posture>().Gliding);
            Assert.AreEqual(SkydiveMotionState.Walking, other.Get<MotionState>().Value);
        }

        [Test]
        public void 자세가_없는_모드의_몸은_건드리지_않는다()
        {
            var plain = new GameFramework.World.Entity("plain");

            Assert.DoesNotThrow(() => SkydiveServerCorrectionHandler.ApplyRemote(plain, new EntitySnap { gliding = true }));
            Assert.DoesNotThrow(() => SkydiveServerCorrectionHandler.ApplyRemote(null, new EntitySnap()));
            Assert.IsFalse(plain.Has<MotionState>());
        }
    }
}
