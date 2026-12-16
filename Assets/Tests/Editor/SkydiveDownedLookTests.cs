using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>쓰러짐 장면의 시간표 — 쾅 → 정적 → 뒤늦은 작은 사건 → 펑.</summary>
    public class SkydiveDownedLookTests
    {
        private static SkydiveDownedLook.Pose Pose(SkydiveRespawnCause cause, float t) => SkydiveDownedLook.ModelPose(cause, t, 0f, 0f);

        [Test]
        public void 땅은_위에서_보이게_옆으로_두_배쯤_퍼진다()
        {
            var hit = Pose(SkydiveRespawnCause.Landing, 0.1f).Scale;
            Assert.Greater(hit.x, 1.9f);
            Assert.Greater(hit.z, 1.8f);
            Assert.Less(hit.y, 0.07f);
        }

        [Test]
        public void 땅은_정적에서_그대로_멈춘다()
        {
            var a = Pose(SkydiveRespawnCause.Landing, 0.3f);
            var b = Pose(SkydiveRespawnCause.Landing, 0.5f);
            Assert.AreEqual(a.Scale, b.Scale);
            Assert.AreEqual(a.Rotation, b.Rotation);
            Assert.Greater(a.Scale.x, 1.6f);
        }

        [Test]
        public void 땅은_뒤늦게_한쪽이_들렸다가_다시_붙는다()
        {
            var still = Pose(SkydiveRespawnCause.Landing, 0.5f);
            var lifted = Pose(SkydiveRespawnCause.Landing, 0.64f);
            var back = Pose(SkydiveRespawnCause.Landing, 0.75f);
            Assert.Greater(lifted.Scale.y, still.Scale.y + 0.05f);
            Assert.Greater(Quaternion.Angle(lifted.Rotation, Quaternion.identity), 4f);
            Assert.AreEqual(still.Scale.y, back.Scale.y, 1e-4f);
            Assert.AreEqual(0f, Quaternion.Angle(back.Rotation, Quaternion.identity), 0.01f);
        }

        [Test]
        public void 문은_닫히는_축으로_얇아지고_문에_붙어_서_있다()
        {
            var stuck = Pose(SkydiveRespawnCause.Door, 0.2f);
            Assert.Less(stuck.Scale.z, 0.06f);
            Assert.Greater(stuck.Scale.x, 1.2f);
            Assert.AreEqual(0f, Quaternion.Angle(stuck.Rotation, Quaternion.identity), 0.01f, "아직 안 넘어졌다");
            Assert.AreEqual(Vector3.zero, stuck.Offset, "땅에 박히지 않는다");
        }

        [Test]
        public void 문은_종이처럼_뒤로_넘어져_위에서_앞면이_보인다()
        {
            var lying = Pose(SkydiveRespawnCause.Door, 0.75f);
            var up = lying.Rotation * Vector3.up;
            var front = lying.Rotation * Vector3.forward;
            Assert.Less(Mathf.Abs(up.y), 0.05f, "누웠다");
            Assert.Greater(front.y, 0.95f, "앞면이 하늘을 본다");
        }

        [Test]
        public void 문은_바닥에서_한_번_들썩인다()
        {
            float landed = Vector3.Angle(Pose(SkydiveRespawnCause.Door, 0.54f).Rotation * Vector3.up, Vector3.up);
            float bounce = Vector3.Angle(Pose(SkydiveRespawnCause.Door, 0.6f).Rotation * Vector3.up, Vector3.up);
            Assert.AreEqual(90f, landed, 1f);
            Assert.Less(bounce, 82f);
        }

        [Test]
        public void 문의_축은_몸이_아니라_문을_따른다()
        {
            var pose = SkydiveDownedLook.ModelPose(SkydiveRespawnCause.Door, 0.2f, 90f, 0f);
            var thinAxis = pose.Rotation * Vector3.forward;
            Assert.AreEqual(1f, Mathf.Abs(thinAxis.x), 1e-3f, "로컬 Z(얇은 축)가 부모 X로 돈다");
        }

        [Test]
        public void 문_위에_눕도록_들어_올린다()
        {
            var pose = SkydiveDownedLook.ModelPose(SkydiveRespawnCause.Door, 0.75f, 0f, 0.8f);
            Assert.AreEqual(0.8f, pose.Offset.y, 1e-3f);
        }

        [Test]
        public void 레이저는_두_번_번쩍이고_그_사이와_뒤는_보랏빛_숯색()
        {
            var cream = SkydiveDownedLook.LaserTint(0.02f);
            var dark = SkydiveDownedLook.LaserTint(0.06f);
            var blue = SkydiveDownedLook.LaserTint(0.1f);
            var later = SkydiveDownedLook.LaserTint(0.5f);
            Assert.Greater(cream.grayscale, 0.9f);
            Assert.Greater(blue.grayscale, 0.85f);
            Assert.Greater(blue.b, blue.r);
            Assert.AreEqual(SkydiveDownedLook.ScorchColor, dark);
            Assert.AreEqual(SkydiveDownedLook.ScorchColor, later);
            Assert.Greater(later.b, later.g, "순검정이 아니라 보랏빛");
        }

        [Test]
        public void 레이저는_굳었다가_뒤늦게_톡_내려앉는다()
        {
            var stiff = Pose(SkydiveRespawnCause.Laser, 0.4f).Scale;
            var slumped = Pose(SkydiveRespawnCause.Laser, 0.75f).Scale;
            Assert.AreEqual(Vector3.one, stiff);
            Assert.Less(slumped.y, 0.9f);
            Assert.Greater(slumped.x, 1.05f);
        }

        [Test]
        public void 연기가_덮은_뒤에_숨는다()
        {
            Assert.AreNotEqual(Vector3.zero, Pose(SkydiveRespawnCause.Landing, SkydiveDownedLook.PoofAt + 0.01f).Scale);
            Assert.AreEqual(Vector3.zero, Pose(SkydiveRespawnCause.Landing, SkydiveDownedLook.HideAt).Scale);
            Assert.IsFalse(SkydiveDownedLook.Hidden(SkydiveDownedLook.HideAt - 0.001f));
            Assert.IsTrue(SkydiveDownedLook.Hidden(SkydiveDownedLook.HideAt));
            Assert.Less(SkydiveDownedLook.PoofAt, SkydiveDownedLook.HideAt);
        }

        [Test]
        public void 진행률은_0과_1_사이()
        {
            Assert.AreEqual(0f, SkydiveDownedLook.Progress(50f, 100, 200));
            Assert.AreEqual(1f, SkydiveDownedLook.Progress(500f, 100, 200));
            Assert.AreEqual(0.5f, SkydiveDownedLook.Progress(150f, 100, 200), 1e-4f);
            Assert.AreEqual(1f, SkydiveDownedLook.Progress(150f, 100, 100));
        }

        [Test]
        public void 소리는_쾅_정적_작은소리_펑_순서()
        {
            foreach (var cause in new[] { SkydiveRespawnCause.Landing, SkydiveRespawnCause.Door, SkydiveRespawnCause.Laser })
            {
                var cues = SkydiveDownedLook.Cues(cause);
                Assert.AreEqual(0f, cues[0].At, cause.ToString());
                Assert.AreEqual(FlappySfx.Poof, cues[cues.Length - 1].Sfx);
                Assert.AreEqual(SkydiveDownedLook.PoofAt, cues[cues.Length - 1].At, 1e-4f);
                Assert.IsTrue(cues.Select(c => c.At).SequenceEqual(cues.Select(c => c.At).OrderBy(a => a)), "시간순");
                Assert.IsTrue(cues.Any(c => c.Sfx == FlappySfx.Tap && c.At > 0.5f), "정적 뒤 작은 소리");
                Assert.IsFalse(cues.Any(c => c.At > 0.2f && c.At < 0.3f), "쾅 뒤엔 조용하다");
            }
            Assert.AreEqual(FlappySfx.Splat, SkydiveDownedLook.Cues(SkydiveRespawnCause.Landing)[0].Sfx);
            Assert.AreEqual(FlappySfx.Clack, SkydiveDownedLook.Cues(SkydiveRespawnCause.Door)[0].Sfx);
            Assert.AreEqual(FlappySfx.Zap, SkydiveDownedLook.Cues(SkydiveRespawnCause.Laser)[0].Sfx);
            Assert.IsTrue(SkydiveDownedLook.Cues(SkydiveRespawnCause.Door).Any(c => c.Sfx == FlappySfx.Flutter));
            Assert.IsTrue(SkydiveDownedLook.Cues(SkydiveRespawnCause.Laser).Any(c => c.Sfx == FlappySfx.Hiss));
        }

        [Test]
        public void 카메라는_쾅_순간만_흔들리고_다가가지_않는다()
        {
            foreach (var cause in new[] { SkydiveRespawnCause.Landing, SkydiveRespawnCause.Door, SkydiveRespawnCause.Laser })
            {
                float peak = 0f;
                for (float t = 0f; t < 0.2f; t += 0.005f)
                {
                    var k = SkydiveDownedLook.CameraKick(cause, t);
                    peak = Mathf.Max(peak, k.magnitude);
                    Assert.AreEqual(0f, k.z, 1e-5f, "앞뒤(줌) 성분 없음");
                }
                Assert.Greater(peak, 0.03f, cause.ToString());
                Assert.AreEqual(Vector3.zero, SkydiveDownedLook.CameraKick(cause, 0.3f));
                Assert.AreEqual(Vector3.zero, SkydiveDownedLook.CameraKick(cause, 0.9f));
            }
        }

        [Test]
        public void 모자는_쾅에_벗겨져_옆으로_날아가_뒤집혀_떨어진다()
        {
            Assert.AreEqual(Vector3.zero, SkydiveDownedLook.HatOffset(0f, 1.6f, out float spin0));
            Assert.AreEqual(0f, spin0, 1e-4f);
            Assert.Greater(SkydiveDownedLook.HatOffset(0.12f, 1.6f, out _).y, 0.3f, "먼저 튀어 오른다");
            var landed = SkydiveDownedLook.HatOffset(0.6f, 1.6f, out float spin);
            Assert.AreEqual(0.12f - 1.6f, landed.y, 1e-3f, "바닥에 닿는다");
            Assert.Greater(new Vector2(landed.x, landed.z).magnitude, 0.9f, "몸 옆으로 비켜 떨어져 몸을 가리지 않는다");
            Assert.AreEqual(180f, Mathf.Repeat(spin, 360f), 1e-3f, "뒤집혀 있다");
            Assert.AreEqual(landed, SkydiveDownedLook.HatOffset(0.8f, 1.6f, out _), "떨어진 뒤엔 가만히");
        }
    }
}
