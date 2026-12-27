using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ArcheryBowPoseTests
    {
        [Test]
        public void 당길수록_활대가_휘고_시위가_물러난다()
        {
            Assert.Less(ArcheryBowPose.LimbPoint(1f, 1f).z, ArcheryBowPose.LimbPoint(1f, 0f).z);
            Assert.Less(ArcheryBowPose.NockZ(1f), ArcheryBowPose.NockZ(0.5f));
            Assert.Less(ArcheryBowPose.NockZ(0.5f), ArcheryBowPose.NockZ(0f));
            Assert.AreEqual(ArcheryBowPose.LimbPoint(1f, 0f).z, ArcheryBowPose.NockZ(0f), 1e-5f, "안 당기면 시위가 곧다");
        }

        [Test]
        public void 시위_떨림은_멈춘다()
        {
            Assert.AreNotEqual(0f, ArcheryBowPose.WobbleAt(0f));
            Assert.AreEqual(0f, ArcheryBowPose.WobbleAt(ArcheryBowPose.VibrateSeconds));
            Assert.AreEqual(0f, ArcheryBowPose.WobbleAt(-1f));
        }

        //  활이 조준점과 그 둘레(화면 높이의 12%)를 가리면 노릴 수가 없다. 화각 셋(안 당김·투석기 만작·한 발 승부 만작) 모두 본다.
        [TestCase(60f, 0f)]
        [TestCase(30f, 1f)]
        [TestCase(22f, 1f)]
        public void 활대와_시위가_조준점을_안_가린다(float fov, float draw)
        {
            float k = ArcheryBowPose.ScreenLock(fov);
            float half = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            var cant = Quaternion.Euler(0f, 0f, ArcheryBowView.CantDegrees);
            var hold = new Vector3(ArcheryBowView.HoldPosition.x * k, ArcheryBowView.HoldPosition.y * k, ArcheryBowView.HoldPosition.z);
            void Check(Vector3 p)
            {
                Vector3 at = hold + cant * p * k;
                if (at.z <= 0.05f) { return; }
                var onScreen = new Vector2(at.x, at.y) / (at.z * half * 2f);   // 화면 높이 = 1
                Assert.Greater(onScreen.magnitude, 0.12f, $"fov {fov} 점 {p}");
            }
            Vector3 nock = new Vector3(0f, 0f, ArcheryBowPose.NockZ(draw));
            for (int i = 0; i <= 20; i++)
            {
                Vector3 up = ArcheryBowPose.LimbPoint(i / 20f, draw), down = new Vector3(0f, -up.y, up.z);
                Check(up);
                Check(down);
                Vector3 top = ArcheryBowPose.LimbPoint(1f, draw);
                Check(Vector3.Lerp(nock, top, i / 20f));
                Check(Vector3.Lerp(nock, new Vector3(0f, -top.y, top.z), i / 20f));
                //  화살(시위에서 앞으로 0.8 m)
                Check(nock + Vector3.forward * (ArcheryArrowMesh.Length * i / 20f));
            }
        }
    }
}
