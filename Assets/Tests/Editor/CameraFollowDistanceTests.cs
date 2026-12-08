using NUnit.Framework;

namespace LOP.Tests
{
    public class CameraFollowDistanceTests
    {
        [Test]
        public void 고정_거리가_있으면_대상이_어디서_태어나도_같은_거리다()
        {
            Assert.AreEqual(16f, CameraController.FollowDistance(16f, 26f, 2f, 25f));
            Assert.AreEqual(16f, CameraController.FollowDistance(16f, 9f, 2f, 25f));
        }

        [Test]
        public void 고정_거리가_없으면_지금_떨어진_거리를_한계_안에서_쓴다()
        {
            Assert.AreEqual(12f, CameraController.FollowDistance(0f, 12f, 2f, 25f));
            Assert.AreEqual(25f, CameraController.FollowDistance(0f, 40f, 2f, 25f));
        }

        [Test]
        public void 넉백_씬은_고정_거리_16이다()
        {
            var scene = System.IO.File.ReadAllText("Assets/Scenes/Knockback.unity").Replace("\r\n", "\n");
            StringAssert.Contains("fixedFollowDistance: 16\n", scene);
        }
    }
}
