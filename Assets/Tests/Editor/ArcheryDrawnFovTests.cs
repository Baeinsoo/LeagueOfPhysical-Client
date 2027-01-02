using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    //  당겼을 때의 화각. 절벽 양궁은 과녁 자체가 커서 덜 좁혀도 크게 보인다.
    public class ArcheryDrawnFovTests
    {
        [Test]
        public void 절벽_양궁의_화각은_겨눔_쏜_뒤_결과_순서로_넘어간다()
        {
            var feel = ScriptableObject.CreateInstance<ArcheryFeelSettings>();
            Assert.AreEqual(54f, ArcheryAimView.ShootOffFov(feel, 0f, 0f, 15f, 0f), 1e-4f);
            Assert.AreEqual(28f, ArcheryAimView.ShootOffFov(feel, 1f, 0f, 15f, 0f), 1e-4f);
            Assert.AreEqual(15f, ArcheryAimView.ShootOffFov(feel, 1f, 1f, 15f, 0f), 1e-4f);
            Assert.AreEqual(feel.stageFov, ArcheryAimView.ShootOffFov(feel, 0f, 1f, 15f, 1f), 1e-4f);
        }

        //  당긴 화각은 안 당긴 화각보다 좁아야 한다 — 넓으면 당겼는데 오히려 멀어진다.
        [Test]
        public void 당긴_화각은_안_당긴_화각보다_좁다()
        {
            Assert.Less(ArcheryAimView.DrawnFov, ArcheryAimView.WideFov);
        }
    }
}
