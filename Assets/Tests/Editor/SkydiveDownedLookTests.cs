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
        public void 머리_위_기절_별은_상자가_아니라_별_모양이고_카메라를_본다()
        {
            var parent = new GameObject("stars-test");
            var mat = new Material(Shader.Find("Sprites/Default"));
            try
            {
                var node = SkydiveStarsDraw.Make(parent.transform, mat);
                Assert.AreEqual(3, node.transform.childCount);
                var camForward = new Vector3(0.3f, -0.8f, 0.5f).normalized;
                node.transform.rotation = Quaternion.Euler(0f, 77f, 0f);   //  별 무리는 머리 위에서 돈다
                SkydiveStarsDraw.Face(node, camForward);
                foreach (Transform star in node.transform)
                {
                    var mesh = star.GetComponent<MeshFilter>().sharedMesh;
                    Assert.AreEqual(11, mesh.vertexCount, "다섯 뿔 별(가운데 + 끝 10) — 상자(24)가 아니다");
                    Assert.IsNull(star.GetComponent<Collider>(), "그림일 뿐 — 판정에 끼지 않는다");
                    Assert.Greater(Vector3.Dot(star.forward, camForward), 0.999f, "평면 별이라 카메라를 봐야 보인다");
                }
            }
            finally
            {
                Object.DestroyImmediate(parent);
                Object.DestroyImmediate(mat);
            }
        }

        [Test]
        public void 제때_본_장면은_그대로_흐른다()
        {
            Assert.AreEqual(0f, SkydiveDownedLook.CatchUpFrom(0f));
            Assert.AreEqual(0.4f, SkydiveDownedLook.CatchUp(0.4f, 0f), 1e-6f);
        }

        [Test]
        public void 조금_늦게_본_장면은_처음부터_두_배로_감아_따라잡는다()
        {
            //  롤백 격투 게임의 애니메이션 보간 — 놓친 앞부분을 잘라 내지 않고 빨리 튼다(스펙 §8).
            float from = SkydiveDownedLook.CatchUpFrom(0.1f);
            Assert.AreEqual(0.1f, from, 1e-6f);
            Assert.AreEqual(0f, SkydiveDownedLook.CatchUp(0.1f, from), 1e-6f, "처음 본 순간은 쾅부터");
            Assert.AreEqual(0.1f, SkydiveDownedLook.CatchUp(0.15f, from), 1e-6f, "두 배로 감긴다");
            Assert.AreEqual(0.2f, SkydiveDownedLook.CatchUp(0.2f, from), 1e-6f, "늦은 만큼 지나면 따라잡는다");
            Assert.AreEqual(0.7f, SkydiveDownedLook.CatchUp(0.7f, from), 1e-6f, "따라잡은 뒤엔 그대로");
        }

        [Test]
        public void 너무_늦게_본_장면은_감지_않고_그_자리부터()
        {
            Assert.AreEqual(0f, SkydiveDownedLook.CatchUpFrom(0.31f), "재접속처럼 한참 늦으면 따라잡지 않는다");
            Assert.AreEqual(0.6f, SkydiveDownedLook.CatchUp(0.6f, SkydiveDownedLook.CatchUpFrom(0.6f)), 1e-6f);
        }

        [Test]
        public void 취소되면_자세와_팔다리가_원래대로_녹아_돌아온다()
        {
            var hit = Pose(SkydiveRespawnCause.Landing, 0.1f);
            var limbs = SkydiveDownedLook.LimbPose(SkydiveRespawnCause.Landing, 0.1f);
            Assert.Greater(limbs.Weight, 0.5f, "대조: 쓰러진 팔다리는 실제로 꺾여 있다");

            var half = SkydiveDownedLook.FadePose(hit, 0.5f);
            Assert.AreEqual(Vector3.Lerp(hit.Scale, Vector3.one, 0.5f), half.Scale);
            var done = SkydiveDownedLook.FadePose(hit, 1f);
            Assert.AreEqual(Vector3.one, done.Scale);
            Assert.AreEqual(Vector3.zero, done.Offset);
            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.identity, done.Rotation), 1e-3f);

            Assert.AreEqual(limbs.Weight * 0.5f, SkydiveDownedLook.FadeLimbs(limbs, 0.5f).Weight, 1e-5f);
            Assert.AreEqual(0f, SkydiveDownedLook.FadeLimbs(limbs, 1f).Weight, 1e-6f);
            Assert.AreEqual(1f, SkydiveDownedLook.FadeLimbs(limbs, 1f).Stretch, 1e-6f);
        }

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

        //  셔터 판은 두꺼워(2.8m) 끼는 순간 몸 전체가 판 속인 일이 많다 — 위에서 보는 카메라에 선 영수증이 안 보인다(12-20 실판 촬영).
        //  그래서 선 장면부터 몸 위쪽 60%가 판 윗면 위로 나오게 올린다. 판 윗면까지 높이(paperLift) 2m = 발이 윗면보다 2m 아래.
        [Test]
        public void 판_속에_묻힌_선_영수증은_윗부분이_판_위로_나오게_올린다()
        {
            const float lift = 2f;
            var standing = SkydiveDownedLook.ModelPose(SkydiveRespawnCause.Door, 0.2f, 0f, lift);
            float stuckDepth = lift - standing.Offset.y;   // 몸 아랫부분이 판 윗면 아래에 남은 길이
            Assert.AreEqual(0.4f * 1.8f, stuckDepth, 0.05f, "몸 40%만 판 속에 꽂힌 채 선다");
        }

        [Test]
        public void 얕게_낀_선_영수증은_더_올리지_않는다()
        {
            //  발이 윗면 바로 아래면 이미 위로 나와 있다 — 예전 모습 그대로.
            var standing = SkydiveDownedLook.ModelPose(SkydiveRespawnCause.Door, 0.2f, 0f, 0.3f);
            Assert.AreEqual(0f, standing.Offset.y, 1e-3f);
        }

        [Test]
        public void 끼는_순간부터_멈춘_컷_사이에_올라온다()
        {
            //  한 프레임에 튀어 오르지 않게 눌리는 동안(그림 시간 0~0.09) 올린다 — 첫 순간은 제자리, 다 눌리면 다 올라와 있다.
            Assert.AreEqual(0f, SkydiveDownedLook.ModelPose(SkydiveRespawnCause.Door, 0f, 0f, 2f).Offset.y, 1e-3f);
            Assert.AreEqual(2f - 0.72f, SkydiveDownedLook.ModelPose(SkydiveRespawnCause.Door, 0.09f, 0f, 2f).Offset.y, 0.05f);
        }

        [Test]
        public void 묻힌_영수증도_넘어지면_판_윗면에_눕는다()
        {
            Assert.AreEqual(2f, SkydiveDownedLook.ModelPose(SkydiveRespawnCause.Door, 0.75f, 0f, 2f).Offset.y, 1e-3f);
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

        private static readonly SkydiveRespawnCause[] All = { SkydiveRespawnCause.Landing, SkydiveRespawnCause.Door, SkydiveRespawnCause.Laser };

        [Test]
        public void 쾅_순간을_잠깐_붙잡았다가_따라잡는다()
        {
            foreach (var cause in All)
            {
                float at = SkydiveDownedLook.HitStopAt(cause);
                Assert.AreEqual(at * 0.5f, SkydiveDownedLook.SceneTime(cause, at * 0.5f), 1e-5f, "붙잡기 전엔 그대로");
                Assert.AreEqual(at, SkydiveDownedLook.SceneTime(cause, at + 0.001f), 1e-5f, cause.ToString());
                Assert.AreEqual(at, SkydiveDownedLook.SceneTime(cause, at + SkydiveDownedLook.HitStop - 0.001f), 1e-5f, "멈춘 동안 그림이 안 움직인다");
                Assert.AreEqual(0.3f, SkydiveDownedLook.SceneTime(cause, 0.3f), 1e-5f, "뒤 박자는 그대로");
                float last = 0f;
                for (float t = 0f; t <= 1f; t += 0.002f)
                {
                    float s = SkydiveDownedLook.SceneTime(cause, t);
                    Assert.GreaterOrEqual(s, last - 1e-6f, "되감기지 않는다");
                    last = s;
                }
            }
            Assert.Greater(SkydiveDownedLook.HitStop, 0.04f, "4프레임쯤은 멈춰야 보인다");
        }

        [Test]
        public void 땅은_가장_넓게_퍼진_순간에_멈춘다()
        {
            float at = SkydiveDownedLook.HitStopAt(SkydiveRespawnCause.Landing);
            float peak = Pose(SkydiveRespawnCause.Landing, at).Scale.x;
            for (float t = 0f; t < 0.3f; t += 0.005f)
            {
                Assert.LessOrEqual(Pose(SkydiveRespawnCause.Landing, t).Scale.x, peak + 1e-4f);
            }
        }

        private static Vector3 Left(Vector3 right) => new Vector3(-right.x, right.y, right.z);

        [Test]
        public void 땅은_위에서_보면_대자로_뻗는다()
        {
            var limbs = SkydiveDownedLook.LimbPose(SkydiveRespawnCause.Landing, 0.3f);
            Assert.AreEqual(1f, limbs.Weight, 1e-4f);
            Assert.Greater(limbs.UpperArm.x, 0.7f, "팔은 옆으로");
            Assert.Less(Mathf.Abs(limbs.UpperArm.y), 0.3f, "바닥에 붙어");
            Assert.Less(limbs.UpperLeg.z, -0.5f, "다리는 뒤로 벌어진다 — 위에서 X자");
            Assert.Greater(limbs.UpperLeg.x, 0.2f);
            Assert.AreEqual(0f, SkydiveDownedLook.LimbPose(SkydiveRespawnCause.Landing, 0f).Weight, 1e-4f, "쾅 전엔 원래 자세");
            Assert.Greater(limbs.Stretch, 1.3f, "짧은 치비 팔다리가 머리 밖으로 나오게 늘인다");
            Assert.AreEqual(1f, SkydiveDownedLook.LimbPose(SkydiveRespawnCause.Landing, 0f).Stretch, 1e-4f);
        }

        [Test]
        public void 문은_유리에_붙은_대자_납작한_축으로는_안_뻗는다()
        {
            var limbs = SkydiveDownedLook.LimbPose(SkydiveRespawnCause.Door, 0.2f);
            foreach (var d in new[] { limbs.UpperArm, limbs.LowerArm, limbs.UpperLeg, limbs.LowerLeg })
            {
                Assert.Less(Mathf.Abs(d.z), 0.1f, "종잇장 축(Z)으로 뻗으면 얇아지지 않는다");
            }
            Assert.Greater(limbs.UpperArm.y, 0.3f, "팔은 위로 벌린다");
            Assert.Less(limbs.UpperLeg.y, -0.7f);
        }

        [Test]
        public void 레이저는_뻗친_팔이_뒤늦게_축_처진다()
        {
            var stiff = SkydiveDownedLook.LimbPose(SkydiveRespawnCause.Laser, 0.4f);
            var limp = SkydiveDownedLook.LimbPose(SkydiveRespawnCause.Laser, 0.75f);
            Assert.Greater(stiff.UpperArm.y, 0.3f);
            Assert.Greater(stiff.UpperArm.x, 0.7f);
            Assert.Less(limp.UpperArm.y, -0.8f);
        }

        [Test]
        public void 팔다리_방향은_길이_1()
        {
            foreach (var cause in All)
            {
                for (float t = 0f; t < 1f; t += 0.01f)
                {
                    var l = SkydiveDownedLook.LimbPose(cause, t);
                    foreach (var d in new[] { l.UpperArm, l.LowerArm, l.UpperLeg, l.LowerLeg })
                    {
                        Assert.AreEqual(1f, d.magnitude, 1e-3f);
                    }
                }
            }
        }

        [Test]
        public void 기절_표정은_그림판_6번째_칸()
        {
            Assert.AreEqual(new Vector4(1f / 3f, 0.5f, 2f / 3f, 0f), ChibiFaceAtlas.CellST(ChibiExpression.Dizzy));
        }

        [Test]
        public void 쓰러지면_기절_표정()
        {
            Assert.AreEqual(ChibiExpression.Dizzy, SkydiveLookRules.ChibiFace(SkydiveMotionState.Walking, 0f, false, true, downed: true));
            Assert.AreEqual(ChibiExpression.Surprise, SkydiveLookRules.ChibiFace(SkydiveMotionState.Walking, 0f, false, true, downed: false));
        }
    }
}
