using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ArcheryShootOffCameraRigTests
    {
        [Test]
        public void 당기면_0_25초에_걸쳐_1인칭으로_들어간다()
        {
            float b = 0f;
            b = ArcheryShootOffCameraRig.StepBlend(b, drawing: true, deltaTime: 0.1f);
            Assert.AreEqual(0.4f, b, 1e-4f);
            b = ArcheryShootOffCameraRig.StepBlend(b, drawing: true, deltaTime: 0.2f);
            Assert.AreEqual(1f, b, 1e-4f);
        }

        [Test]
        public void 놓으면_다시_3인칭으로_빠진다()
        {
            Assert.AreEqual(0.6f, ArcheryShootOffCameraRig.StepBlend(1f, drawing: false, deltaTime: 0.1f), 1e-4f);
            Assert.AreEqual(0f, ArcheryShootOffCameraRig.StepBlend(0.1f, drawing: false, deltaTime: 0.1f), 1e-4f);
        }

        [Test]
        public void 끝에서는_정확히_1인칭_거리와_3인칭_거리()
        {
            Assert.AreEqual(-0.4f, ArcheryShootOffCameraRig.DistanceAt(1f, firstPersonDistance: -0.4f), 1e-5f);
            Assert.AreEqual(ArcheryShootOffCameraRig.ThirdPersonDistance,
                            ArcheryShootOffCameraRig.DistanceAt(0f, firstPersonDistance: -0.4f), 1e-5f);
        }

        [Test]
        public void 카메라는_3인칭에서_위로_올리고_1인칭에서는_눈높이_그대로()
        {
            Assert.AreEqual(ArcheryShootOffCameraRig.ThirdPersonRaise, ArcheryShootOffCameraRig.RaiseAt(0f), 1e-5f);
            Assert.AreEqual(0f, ArcheryShootOffCameraRig.RaiseAt(1f), 1e-5f);
        }

        [TestCase(1)]
        [TestCase(4)]
        [TestCase(8)]
        public void 넓은_화면에_모두의_바늘과_바다에_뜬_사람이_다_들어온다(int count)
        {
            var pose = ArcheryShootOffCameraRig.WidePose(Vector3.zero, Vector3.forward, count);
            var toView = Quaternion.Inverse(pose.rotation);
            float tan = Mathf.Tan(30f * Mathf.Deg2Rad);   // 화각 60도
            float side = (count - 1) * 0.5f * ArcheryShootOffSeats.SpacingMeters;
            float top = 1.9f + 1.3f + 0.07f * ArcheryNeedle.StartSteps(count);
            foreach (float x in new[] { -side, side })
            {
                foreach (var p in new[] { new Vector3(x, top, 0f), new Vector3(x, ArcheryCliff.SeaLevel + 0.6f, -ArcheryCliff.FloatBack) })
                {
                    Vector3 v = toView * (p - pose.position);
                    Assert.Greater(v.z, 0f);
                    Assert.LessOrEqual(Mathf.Abs(v.y / v.z), tan, $"{count}명, {p}: 위아래로 잘린다");
                    Assert.LessOrEqual(Mathf.Abs(v.x / v.z), tan * 16f / 9f, $"{count}명, {p}: 옆이 잘린다");
                }
            }
        }

        [TestCase(1)]
        [TestCase(5)]
        [TestCase(8)]
        public void 가까운_화면에_모두의_바늘이_들어오고_위에_점수_자리가_남는다(int count)
        {
            var pose = ArcheryShootOffCameraRig.ClosePose(Vector3.zero, Vector3.forward, count, 0f, 0f);
            var toView = Quaternion.Inverse(pose.rotation);
            float tan = Mathf.Tan(ArcheryAimView.NeedleFov * 0.5f * Mathf.Deg2Rad);
            float side = (count - 1) * 0.5f * ArcheryShootOffSeats.SpacingMeters;
            float top = 1.9f + 1.3f + 0.07f * ArcheryNeedle.StartSteps(count);
            foreach (float x in new[] { -side, side })
            {
                Vector3 needle = toView * (new Vector3(x, top, 0f) - pose.position);
                Assert.LessOrEqual(needle.y / needle.z, tan * 0.65f, "바늘 위에 점수를 적을 자리가 없다");
                Vector3 feet = toView * (new Vector3(x, 0.3f, 0f) - pose.position);
                Assert.LessOrEqual(-feet.y / feet.z, tan, "몸이 잘린다");
                Assert.LessOrEqual(Mathf.Abs(needle.x / needle.z), tan * 16f / 9f * 0.95f, "옆이 잘린다");
                //  풍선이 화면을 꽉 채우면 답답하다 — 지름(0.76m)이 화면 세로의 12%를 안 넘는다.
                Assert.LessOrEqual(0.38f / needle.z / tan, 0.12f, "너무 가깝다");
            }
        }

        [Test]
        public void 바늘이_닿은_사람_쪽으로_다가간다()
        {
            var calm = ArcheryShootOffCameraRig.ClosePose(Vector3.zero, Vector3.forward, 5, 0f, 3.2f);
            var tense = ArcheryShootOffCameraRig.ClosePose(Vector3.zero, Vector3.forward, 5, 1f, 3.2f);
            Assert.Greater(tense.position.z, calm.position.z);
            Assert.Greater(tense.position.x, 1f);
            Assert.AreEqual(0f, calm.position.x, 1e-4f);
        }
    }
}
