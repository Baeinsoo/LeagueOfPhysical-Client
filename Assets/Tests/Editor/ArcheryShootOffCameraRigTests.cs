using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ArcheryShootOffCameraRigTests
    {
        [TestCase(1, 16f / 9f)]
        [TestCase(5, 16f / 9f)]
        [TestCase(8, 19.5f / 9f)]
        [TestCase(8, 4f / 3f)]
        public void 무대_화면에_모두의_머리와_발판이_들어오고_물러나면_바다까지_보인다(int count, float aspect)
        {
            const float fov = 36f;
            float tan = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            float side = (count - 1) * 0.5f * ArcheryShootOffSeats.SpacingMeters + 0.5f;   // 벌린 발까지
            foreach (float sea in new[] { 0f, 1f })
            {
                var pose = ArcheryShootOffCameraRig.StagePose(Vector3.zero, Vector3.forward, count, sea, fov, aspect);
                Assert.Less(pose.position.z, 0f, "바다 쪽에서 본다");
                var toView = Quaternion.Inverse(pose.rotation);
                foreach (float x in new[] { -side, side })
                {
                    foreach (float y in new[] { 1.6f, sea > 0f ? ArcheryCliff.SeaLevel : -0.3f })
                    {
                        Vector3 v = toView * (new Vector3(x, y, 0f) - pose.position);
                        Assert.Greater(v.z, 0f);
                        Assert.LessOrEqual(Mathf.Abs(v.y / v.z), tan, $"{count}명, 바다 {sea}, ({x}, {y}): 위아래로 잘린다");
                        Assert.LessOrEqual(Mathf.Abs(v.x / v.z), tan * aspect, $"{count}명, 바다 {sea}, ({x}, {y}): 옆이 잘린다");
                    }
                }
            }
        }
    }
}
