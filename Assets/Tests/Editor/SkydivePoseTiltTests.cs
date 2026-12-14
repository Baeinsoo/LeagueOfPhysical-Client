using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>자세별 몸 기울기(젤다식) — 낙하는 땅과 수평으로 엎드리고, 다이브는 머리부터 거의 수직.</summary>
    public class SkydivePoseTiltTests
    {
        static Vector3 HeadOf(float pitch) => Quaternion.Euler(pitch, 0f, 0f) * Vector3.up;
        static Vector3 BellyOf(float pitch) => Quaternion.Euler(pitch, 0f, 0f) * Vector3.forward;

        [Test]
        public void 낙하는_배를_땅으로_수평()
        {
            float pitch = SkydivePoseTilt.TargetPitch(SkydiveMotionState.Skydiving, gliding: false, axis: 0f);
            Assert.Less(Mathf.Abs(HeadOf(pitch).y), 0.1f, "머리가 수평 방향");
            Assert.Greater(HeadOf(pitch).z, 0.9f, "머리가 앞쪽");
            Assert.Less(BellyOf(pitch).y, -0.9f, "배가 땅을 본다");
        }

        [Test]
        public void 다이브는_머리부터_거의_수직()
        {
            float pitch = SkydivePoseTilt.TargetPitch(SkydiveMotionState.Skydiving, gliding: false, axis: 1f);
            Assert.Less(HeadOf(pitch).y, -0.9f, "머리가 아래");
            Assert.Greater(HeadOf(pitch).z, 0.1f, "가는 쪽으로 살짝 숙인다");
        }

        [Test]
        public void 패러세일은_매달린_듯_살짝_뒤로()
        {
            Assert.AreEqual(-15f, SkydivePoseTilt.TargetPitch(SkydiveMotionState.Skydiving, gliding: true, axis: 1f));
        }

        [Test]
        public void 자세가_아니면_똑바로_선다()
        {
            Assert.AreEqual(0f, SkydivePoseTilt.TargetPitch(SkydiveMotionState.Falling, gliding: false, axis: 1f));
            Assert.AreEqual(0f, SkydivePoseTilt.TargetPitch(SkydiveMotionState.Walking, gliding: true, axis: 0f));
        }

        //  치비 뿌리는 발끝이다. 발을 축으로 눕히면 몸이 캡슐(판정)에서 0.7m 넘게 앞으로 빠져 보인다 —
        //  몸 가운데(배꼽 높이)를 축으로 돌려야 그림이 판정 자리에 머문다.
        [Test]
        public void 몸_가운데를_축으로_돈다()
        {
            var yaw = Quaternion.Euler(0f, 40f, 0f);
            var tilted = yaw * Quaternion.Euler(90f, 0f, 0f);
            Vector3 offset = SkydivePoseTilt.PivotOffset(yaw, tilted);

            Vector3 centerBefore = yaw * Vector3.up * SkydivePoseTilt.PivotHeight;
            Vector3 centerAfter = offset + tilted * Vector3.up * SkydivePoseTilt.PivotHeight;
            Assert.Less((centerAfter - centerBefore).magnitude, 1e-4f);
            Assert.Greater(offset.magnitude, 0.5f, "눕히면 실제로 옮겨진다(양성 대조)");
            Assert.Less(SkydivePoseTilt.PivotOffset(yaw, yaw).magnitude, 1e-5f, "안 기울면 그대로");
        }
        //  보간기가 그 프레임을 건너뛰면(샘플 없음·방 닫히는 중) 뿌리에 지난 프레임의 기울인 자세가 그대로 남는다.
        //  그 위에 또 얹으면 위치가 0.7m씩 쌓이고, 165°에선 방향(yaw)을 거꾸로 읽어 매 프레임 뒤집힌다.
        [Test]
        public void 보간기가_안_쓴_프레임엔_다시_얹지_않는다()
        {
            var go = new GameObject("visual");
            try
            {
                var writer = new SkydivePoseTilt.Writer();
                go.transform.SetPositionAndRotation(new Vector3(1f, 2f, 3f), Quaternion.Euler(0f, 30f, 0f));
                writer.Apply(go.transform, 165f);
                Vector3 pos = go.transform.position;
                Quaternion rot = go.transform.rotation;
                Assert.Greater((pos - new Vector3(1f, 2f, 3f)).magnitude, 0.5f, "처음엔 실제로 기운다(양성 대조)");

                writer.Apply(go.transform, 165f);   // 보간기가 안 쓰고 또 불림

                Assert.Less((go.transform.position - pos).magnitude, 1e-5f);
                Assert.Less(Quaternion.Angle(go.transform.rotation, rot), 0.01f);

                go.transform.SetPositionAndRotation(new Vector3(1f, 2f, 3f), Quaternion.Euler(0f, 30f, 0f));   // 보간기가 다시 씀
                writer.Apply(go.transform, 165f);
                Assert.Less((go.transform.position - pos).magnitude, 1e-5f, "다시 쓰면 같은 자리로 다시 기운다");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}

