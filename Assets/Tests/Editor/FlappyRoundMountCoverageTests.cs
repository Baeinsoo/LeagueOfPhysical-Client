using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>
    /// 둥근 새 + 엎드린 기수가 판정 원(몸통 중심, 반지름 0.45)을 거의 다 덮고, 반지름의 38%까지만 삐져나온다.
    /// 2027-01-01 사용자가 판정은 그대로 두고 손으로 짚은 자세를 골라, 빈틈 0 · 25%였던 기준을 그 자세로 잰 값(최대 3.0% · 36%)에 맞췄다.
    /// 기울기는 몸통 중심을 축으로 돌므로 기울어도 같아야 한다.
    /// </summary>
    [TestFixture("Assets/Art/Mounts/WingBird/WingBirdYellow.prefab", ChibiBodyStyle.Boy)]
    [TestFixture("Assets/Art/Mounts/WingBird/WingBirdBlue.prefab", ChibiBodyStyle.Boy)]
    [TestFixture("Assets/Art/Mounts/WingBird/WingBirdBlue.prefab", ChibiBodyStyle.Girl)]
    public class FlappyRoundMountCoverageTests
    {
        private const string ChibiPath = "Assets/Characters/Chibi/Chibi.prefab";
        private readonly string BirdPath;
        private readonly ChibiBodyStyle style;

        public FlappyRoundMountCoverageTests(string birdPath, ChibiBodyStyle style)
        {
            BirdPath = birdPath;
            this.style = style;
        }
        private const float Radius = 0.45f;
        private const float MaxHoles = 0.035f, MaxReach = 1.38f;
        private static readonly Vector3 Center = new Vector3(0f, Radius, 0f);

        private GameObject rider;
        private GameObject bird;
        private Animator animator;
        private HumanPoseHandler handler;
        private Vector3 modelRest;

        [SetUp]
        public void SetUp()
        {
            rider = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ChibiPath));
            ChibiBodyStyles.Apply(rider, style);
            bird = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(BirdPath), rider.transform, false);
            animator = ChibiRig.AnimatorOf(rider);
            handler = new HumanPoseHandler(animator.avatar, animator.transform);
            modelRest = rider.transform.Find(ChibiRig.ModelChildName).localScale;
        }

        [TearDown]
        public void TearDown()
        {
            handler?.Dispose();
            Object.DestroyImmediate(rider);
        }

        private void Pose(float tilt)
        {
            var model = rider.transform.Find(ChibiRig.ModelChildName);
            var pose = new HumanPose();
            FlappyRoundMountPose.PlaceBird(bird.transform, Center, tilt);
            FlappyRoundMountPose.PoseRider(model, modelRest, handler, ref pose, animator, Center, tilt);
        }

        private void Measure(float tilt, out float holes, out float maxR)
        {
            Pose(tilt);
            MountSilhouette.Measure(new[] { rider }, Center, Radius, out holes, out maxR);
            Debug.Log($"[RoundMount] tilt {tilt}: holes {holes:P3}, maxR {maxR:F3} ({(maxR - Radius) / Radius:P0})");
        }

        [Test]
        public void 기울기_0에서_원_안을_거의_다_덮는다()
        {
            Measure(0f, out var holes, out _);
            Assert.LessOrEqual(holes, MaxHoles);
        }

        [Test]
        public void 기울기_0에서_38퍼센트_넘게_삐져나오지_않는다()
        {
            Measure(0f, out _, out var maxR);
            Assert.LessOrEqual(maxR, Radius * MaxReach);
        }

        [TestCase(25f)]
        [TestCase(-25f)]
        public void 기울어도_덮음이_같다(float tilt)
        {
            Measure(tilt, out var holes, out var maxR);
            Assert.LessOrEqual(holes, MaxHoles);
            Assert.LessOrEqual(maxR, Radius * MaxReach);
        }

        //  게임에선 날개가 늘 퍼덕인다 — 끝까지 올리고 내려도 같은 기준 안이어야 한다.
        [TestCase(1f)]
        [TestCase(-1f)]
        public void 날개를_끝까지_올리고_내려도_덮음이_같다(float stroke)
        {
            Pose(0f);
            foreach (var t in bird.GetComponentsInChildren<Transform>(true))
            {
                if ((t.name == "WingL" || t.name == "WingR") && t.GetComponent<Renderer>() == null)
                {
                    t.localRotation *= Quaternion.Euler(0f, 0f, (stroke > 0f ? FlappyWingMountView.WingUp : -FlappyWingMountView.WingDown));
                }
            }
            MountSilhouette.Measure(new[] { rider }, Center, Radius, out var holes, out var maxR);
            Debug.Log($"[RoundMount] wing {stroke}: holes {holes:P3}, maxR {maxR:F3}");
            Assert.LessOrEqual(holes, MaxHoles);
            Assert.LessOrEqual(maxR, Radius * MaxReach);
        }

        //  표정마다 아래 부리를 최대로 벌리고 그 표정 부품만 켜도 같은 기준 안이어야 한다(spec 2026-12-18 §4.4).
        [TestCase("Boost", FlappyMountFaceRules.BoostJaw, 0f)]
        [TestCase("Shock", FlappyMountFaceRules.ShockJaw, 0f)]
        [TestCase("Dizzy", FlappyMountFaceRules.DizzyJaw, FlappyMountFaceRules.DizzyTwist)]
        [TestCase("Panic", FlappyMountFaceRules.PanicJaw, 0f)]
        public void 표정마다_부리를_벌려도_덮음이_같다(string face, float jaw, float twist)
        {
            Pose(0f);
            foreach (var r in bird.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.StartsWith("Face")) r.gameObject.SetActive(r.name.StartsWith("Face" + face + "_"));
            }
            Transform beak = null;
            foreach (var t in bird.GetComponentsInChildren<Transform>(true)) if (t.name == "BeakLower" && t.GetComponent<Renderer>() == null) beak = t;
            Assert.IsNotNull(beak);
            beak.localRotation = FlappyMountFaceView.JawRotation(beak.localRotation, jaw, twist);
            MountSilhouette.Measure(new[] { rider }, Center, Radius, out var holes, out var maxR);
            Debug.Log($"[RoundMount] face {face}: holes {holes:P3}, maxR {maxR:F3}");
            Assert.LessOrEqual(holes, MaxHoles);
            Assert.LessOrEqual(maxR, Radius * MaxReach);
        }

        //  기절 별은 새와 엎드린 기수보다 카메라 쪽(−z)을 돌아야 몸에 묻히거나 기수 뒤로 숨지 않는다.
        [Test]
        public void 기절_별은_새와_기수보다_카메라_쪽에_있다()
        {
            Pose(0f);
            float nearest = MountSilhouette.NearestZ(new[] { rider }) - Center.z;
            Assert.Less(FlappyStunStars.FrontZ + FlappyStunStars.StarSize * 0.5f, nearest);
        }

        [Test]
        public void 기수_머리는_새_몸통_위에_있다()
        {
            Pose(0f);
            // 머리 뼈는 목 위 뿌리다(머리카락 꼭대기보다 0.4 m쯤 낮다). 엎드렸으니 엉덩이보다 앞, 새 등 높이에 있다.
            var head = animator.GetBoneTransform(HumanBodyBones.Head).position - Center;
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips).position - Center;
            Assert.That(head.y, Is.InRange(0f, 0.3f));
            Assert.That(head.x, Is.InRange(-0.2f, 0.3f));
            Assert.Greater(head.x, hips.x + 0.1f);
        }

        [Test]
        public void 다리_끝은_몸통_중심보다_아래에_있다()
        {
            Pose(0f);
            Assert.Less(animator.GetBoneTransform(HumanBodyBones.LeftFoot).position.y, Center.y + 0.1f);
            Assert.Less(animator.GetBoneTransform(HumanBodyBones.RightFoot).position.y, Center.y + 0.1f);
        }

        [Test]
        public void 당하는_동안에도_기절_별은_카메라_쪽에_있다([Values] FlappyCrashKind kind, [Values] FlappyCrashSide side)
        {
            var model = rider.transform.Find(ChibiRig.ModelChildName);
            var pose = new HumanPose();
            float nearest = float.MaxValue;
            for (float t = 0f; t < 1.2f; t += 0.1f)
            {
                var crash = FlappyCrashPose.At(kind, side, t, 1.2f);
                FlappyRoundMountPose.PlaceBird(bird.transform, Center, 0f, crash);
                FlappyRoundMountPose.PoseRider(model, modelRest, handler, ref pose, animator, Center, 0f, crash);
                nearest = Mathf.Min(nearest, MountSilhouette.NearestZ(new[] { rider }) - Center.z);
            }
            Debug.Log($"[RoundMount] {kind} nearest z {nearest:F3}");
            Assert.Less(FlappyStunStars.FrontZ, nearest);
        }

        [Test]
        public void 부딪혀_요동친_뒤에도_처음_자세로_돌아온다([Values] FlappyCrashKind kind, [Values] FlappyCrashSide side)
        {
            Pose(0f);
            var model = rider.transform.Find(ChibiRig.ModelChildName);
            var rest = animator.GetBoneTransform(HumanBodyBones.Hips).position;
            var hand = animator.GetBoneTransform(HumanBodyBones.RightHand).position;
            var birdScale = bird.transform.localScale;
            var modelScale = model.localScale;
            var pose = new HumanPose();
            float moved = 0f;
            for (float t = 0f; t < 1.5f; t += 1f / 30f)
            {
                var crash = FlappyCrashPose.At(kind, side, t, 1.2f);
                FlappyRoundMountPose.PlaceBird(bird.transform, Center, 0f, crash);
                FlappyRoundMountPose.PoseRider(model, modelRest, handler, ref pose, animator, Center, 0f, crash);
                var hips = animator.GetBoneTransform(HumanBodyBones.Hips).position;
                Assert.Less(Vector3.Distance(hips, Center), 1f, $"{t:F2}초: 기수가 새에서 떨어져 나갔다");
                moved = Mathf.Max(moved, Vector3.Distance(hips, rest));
            }
            Assert.Greater(moved, 0.05f, "당하는 동작이 안 보인다");
            Assert.Less(Vector3.Distance(animator.GetBoneTransform(HumanBodyBones.Hips).position, rest), 0.002f);
            Assert.Less(Vector3.Distance(animator.GetBoneTransform(HumanBodyBones.RightHand).position, hand), 0.002f);
            Assert.Less(Vector3.Distance(bird.transform.localScale, birdScale), 1e-4f);
            Assert.Less(Vector3.Distance(model.localScale, modelScale), 1e-4f);
        }
    }
}
