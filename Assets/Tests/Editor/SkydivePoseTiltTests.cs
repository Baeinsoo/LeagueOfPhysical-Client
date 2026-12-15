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
        //  몸 가운데(배꼽 높이)를 축으로 돌려야 그림이 판정 자리에 머문다. 뿌리는 그대로 두고(이름표·순위 HUD가
        //  뿌리 위치를 읽는다) 자식 Model만 움직인다.
        [Test]
        public void 모델을_몸_가운데_축으로_돌린다()
        {
            var restPos = new Vector3(0f, 0.01f, 0f);
            var restRot = Quaternion.Euler(0f, 180f, 0f);
            SkydivePoseTilt.ModelPose(90f, restPos, restRot, out var pos, out var rot);

            Vector3 pivot = Vector3.up * SkydivePoseTilt.PivotHeight;
            //  쉬는 자세에서 몸 가운데였던 점이 기운 뒤에도 같은 자리
            Vector3 centerLocal = Quaternion.Inverse(restRot) * (pivot - restPos);
            Assert.Less((pos + rot * centerLocal - pivot).magnitude, 1e-4f);
            Assert.Greater((pos - restPos).magnitude, 0.5f, "눕히면 실제로 옮겨진다(양성 대조)");
            Assert.Less(Quaternion.Angle(rot, Quaternion.Euler(90f, 0f, 0f) * restRot), 0.01f);

            SkydivePoseTilt.ModelPose(0f, restPos, restRot, out var pos0, out var rot0);
            Assert.Less((pos0 - restPos).magnitude, 1e-5f, "안 기울면 쉬는 자세 그대로");
            Assert.Less(Quaternion.Angle(rot0, restRot), 0.01f);
        }

        //  글라이더는 뿌리의 자식이라 몸과 같은 축·같은 각으로 따로 옮겨야 손에 붙어 있다.
        [Test]
        public void 뿌리_기준_점을_몸과_같이_돌린다()
        {
            Vector3 grip = new Vector3(0f, 0.70f, 0.17f);
            Vector3 moved = SkydivePoseTilt.TiltPoint(-15f, grip);
            Vector3 pivot = Vector3.up * SkydivePoseTilt.PivotHeight;
            Assert.Less((moved - (pivot + Quaternion.Euler(-15f, 0f, 0f) * (grip - pivot))).magnitude, 1e-5f);
            Assert.Less((SkydivePoseTilt.TiltPoint(0f, grip) - grip).magnitude, 1e-5f);
        }
    }
}
