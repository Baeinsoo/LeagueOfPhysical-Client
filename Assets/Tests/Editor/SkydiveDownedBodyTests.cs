using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>쓰러진 몸에 하는 일이 옷·외형에 묻지 않는가 — 칠, 부착물, 크기, 팔다리.</summary>
    public class SkydiveDownedBodyTests
    {
        private readonly List<Object> spawned = new List<Object>();
        private GameObject visual;
        private Transform model;
        private Transform fx;

        [SetUp]
        public void SetUp()
        {
            visual = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Chibi/Chibi.prefab"));
            spawned.Add(visual);
            model = visual.transform.Find(ChibiRig.ModelChildName);
            fx = new GameObject("Fx").transform;
            fx.SetParent(visual.transform, false);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in spawned) if (o != null) Object.DestroyImmediate(o);
            spawned.Clear();
        }

        private Transform Bone(HumanBodyBones bone) => ChibiRig.AnimatorOf(visual).GetBoneTransform(bone);

        private GameObject Stick(string name, Transform parent)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * 0.1f;
            //  기본 도형 재질(URP Lit)은 _FxTint 칸이 없다 — 옷 칸 장신구가 실제로 그렇다.
            go.GetComponent<MeshRenderer>().sharedMaterial = new Material(go.GetComponent<MeshRenderer>().sharedMaterial);
            spawned.Add(go.GetComponent<MeshRenderer>().sharedMaterial);
            return go;
        }

        [Test]
        public void Look_로_시작하는_부착물은_전부_벗겨_날린다()
        {
            var hat = Stick("Look_hat", Bone(HumanBodyBones.Head));
            var pin = Stick("Look_accessory", Bone(HumanBodyBones.Chest) ?? Bone(HumanBodyBones.Spine));
            var other = Stick("Glasses", Bone(HumanBodyBones.Head));
            var body = SkydiveDownedBody.Capture(visual.transform, model);

            body.DetachAttachments(fx);

            Assert.AreEqual(2, body.Flying.Count);
            Assert.IsFalse(hat.GetComponent<Renderer>().enabled);
            Assert.IsFalse(pin.GetComponent<Renderer>().enabled);
            Assert.IsTrue(other.GetComponent<Renderer>().enabled, "Look_가 아니면 몸의 일부");
            Assert.IsTrue(body.Flying.All(f => f.Copy.parent == fx), "효과 뿌리 밑 — Model과 같이 납작해지지 않게");
            Assert.AreNotEqual(body.Flying[0].Direction, body.Flying[1].Direction, "하나씩 다른 방향");

            body.Restore();
            Assert.IsTrue(hat.GetComponent<Renderer>().enabled);
            Assert.IsTrue(pin.GetComponent<Renderer>().enabled);
            Assert.AreEqual(0, body.Flying.Count);
        }

        private static Color FxTint(Renderer r)
        {
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            return block.HasColor("_FxTint") ? block.GetColor("_FxTint") : Color.clear;
        }

        private SkinnedMeshRenderer BodyRenderer() =>
            model.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.sharedMaterials.Any(m => m != null && m.HasProperty("_FxTint")));

        [Test]
        public void 칠은_옷_무늬와_상관없이_몸_전체를_덮고_얼굴은_남긴다()
        {
            var r = BodyRenderer();
            var before = r.sharedMaterials;
            Assert.IsTrue(before.Any(m => m != null && m.HasProperty("_FaceMap")), "이 몸은 얼굴 그림이 몸 재질 칸에 있다");
            var body = SkydiveDownedBody.Capture(visual.transform, model);

            body.SetTint(SkydiveDownedLook.ScorchColor);

            var tint = FxTint(r);
            Assert.AreEqual(1f, tint.a, 1e-4f);
            Assert.AreEqual(SkydiveDownedLook.ScorchColor.b, tint.b, 1e-4f);
            CollectionAssert.AreEqual(before, r.sharedMaterials, "LOP/Toon·얼굴 재질은 바꿔 끼우지 않는다");
        }

        [Test]
        public void 칠_칸이_없는_재질은_쓰러진_동안만_툰_재질로_바꿔_낀다()
        {
            var prop = Stick("Backpack", Bone(HumanBodyBones.Spine));
            var original = prop.GetComponent<Renderer>().sharedMaterial;
            Assert.IsFalse(original.HasProperty("_FxTint"));
            var body = SkydiveDownedBody.Capture(visual.transform, model);

            body.SetTint(SkydiveDownedLook.ScorchColor);
            var swapped = prop.GetComponent<Renderer>().sharedMaterial;
            Assert.IsTrue(swapped.HasProperty("_FxTint"));
            Assert.AreEqual(1f, FxTint(prop.GetComponent<Renderer>()).a, 1e-4f);

            body.SetTint(null);
            Assert.AreSame(original, prop.GetComponent<Renderer>().sharedMaterial);
            Assert.AreEqual(0f, FxTint(prop.GetComponent<Renderer>()).a, 1e-4f);
        }

        [Test]
        public void 칠을_벗겨도_그사이_다른_칸_쓰기는_남는다()
        {
            var r = BodyRenderer();
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor("_TopColor", new Color(0.9f, 0.1f, 0.1f));
            r.SetPropertyBlock(block);
            var body = SkydiveDownedBody.Capture(visual.transform, model);

            body.SetTint(SkydiveDownedLook.ScorchColor);
            r.GetPropertyBlock(block);
            block.SetVector("_FaceMap_ST", new Vector4(0.25f, 0.5f, 0.75f, 0.1f));
            r.SetPropertyBlock(block);
            body.Restore();

            r.GetPropertyBlock(block);
            Assert.AreEqual(0f, block.GetColor("_FxTint").a, 1e-4f);
            Assert.AreEqual(0.9f, block.GetColor("_TopColor").r, 1e-4f);
            Assert.AreEqual(0.75f, block.GetVector("_FaceMap_ST").z, 1e-4f);
        }

        [Test]
        public void 엉덩방아로_납작해진_채_재도_원래_키로_잰다()
        {
            //  엉덩방아(Model 세로 0.5배) 중에 쓰러지면, 납작한 몸으로 재 효과가 반만 해지면 안 된다.
            var rest = SkydiveDownedBody.Capture(visual.transform, model);
            var squash = new Vector3(1.4f, 0.5f, 1.4f);
            model.localScale = Vector3.Scale(model.localScale, squash);
            var squashed = SkydiveDownedBody.Capture(visual.transform, model, squash);
            Assert.AreEqual(rest.Height, squashed.Height, rest.Height * 0.05f);
        }

        [Test]
        public void 기운_채_재도_쉬는_자세의_키로_잰다()
        {
            //  서버 반죽을 기다리며 엎드린(90도) 채 쓰러진 남의 몸 — 누운 몸으로 재면 효과가 작아진다(치비 엎드림 1.50→1.29m).
            var rest = SkydiveDownedBody.Capture(visual.transform, model);
            var restPose = (model.localPosition, model.localRotation, model.localScale);
            SkydivePoseTilt.ModelPose(SkydivePoseTilt.SpreadPitch, restPose.Item1, restPose.Item2, out var tiltPosition, out var tiltRotation);
            model.SetLocalPositionAndRotation(tiltPosition, tiltRotation);
            Assert.Less(SkydiveDownedBody.Capture(visual.transform, model).Height, rest.Height * 0.95f, "누운 몸은 작게 재진다(치비는 약 14%) — 시험이 기울기를 실제로 거는지");

            var tilted = SkydiveDownedBody.Capture(visual.transform, model, restPose: restPose);

            Assert.AreEqual(rest.Height, tilted.Height, rest.Height * 0.05f);
            Assert.Less(Quaternion.Angle(tiltRotation, model.localRotation), 0.01f, "재고 나면 지금 자세로 돌려놓는다");
            Assert.Less(Vector3.Distance(tiltPosition, model.localPosition), 1e-4f);
        }

        [Test]
        public void 걷어_낼_배율이_거의_0이면_나누지_않는다()
        {
            //  쓰러짐 장면 숨김 구간(배율 0)이나 그림이 막 바뀐 프레임의 옛 배율로 나누면 효과가 수천 배가 된다.
            var rest = SkydiveDownedBody.Capture(visual.transform, model);
            Assert.AreEqual(rest.Height, SkydiveDownedBody.Capture(visual.transform, model, Vector3.zero).Height, rest.Height * 0.05f);
            Assert.AreEqual(rest.Height, SkydiveDownedBody.Capture(visual.transform, model, new Vector3(1f, 0.02f, 1f)).Height, rest.Height * 0.05f);
        }

        [Test]
        public void 몸_크기를_재서_효과를_맞춘다()
        {
            var small = SkydiveDownedBody.Capture(visual.transform, model);
            Assert.That(small.Height, Is.InRange(1.36f, 1.55f), "치비 키(모델 0.475 × 3 = 1.43) — 화면 판정 상자로 재면 1.9가 나온다");

            model.localScale *= 2f;
            var big = SkydiveDownedBody.Capture(visual.transform, model);
            Assert.AreEqual(small.Height * 2f, big.Height, small.Height * 0.05f);
            Assert.AreEqual(big.Height / SkydiveDownedBody.ReferenceHeight, big.Size, 1e-4f);
        }

        [Test]
        public void 부착물은_키에_넣지_않는다()
        {
            var plain = SkydiveDownedBody.Capture(visual.transform, model).Height;
            var hat = Stick("Look_hat", Bone(HumanBodyBones.Head));
            hat.transform.localScale = Vector3.one * 3f;
            Assert.AreEqual(plain, SkydiveDownedBody.Capture(visual.transform, model).Height, 1e-3f);
        }

        private Vector3 InModel(HumanBodyBones from, HumanBodyBones to) =>
            (model.InverseTransformPoint(Bone(to).position) - model.InverseTransformPoint(Bone(from).position)).normalized;

        //  위팔 길이(어깨→팔꿈치) — 몸 공간.
        private float Reach() =>
            (model.InverseTransformPoint(Bone(HumanBodyBones.LeftLowerArm).position) - model.InverseTransformPoint(Bone(HumanBodyBones.LeftUpperArm).position)).magnitude;

        [Test]
        public void 팔다리는_원인별_자세로_뻗고_풀리면_돌아온다()
        {
            var animator = ChibiRig.AnimatorOf(visual);
            Assert.IsTrue(animator.isHuman);
            var arm = Bone(HumanBodyBones.LeftUpperArm);
            var restArm = arm.localRotation;
            var restScale = arm.localScale;
            float restReach = Reach();
            var body = SkydiveDownedBody.Capture(visual.transform, model);
            var limbs = SkydiveDownedLook.LimbPose(SkydiveRespawnCause.Landing, 0.3f);

            body.PoseLimbs(limbs);
            body.PoseLimbs(limbs);   // 매 프레임 불러도 쌓이지 않는다

            var left = new Vector3(-limbs.UpperArm.x, limbs.UpperArm.y, limbs.UpperArm.z);
            Assert.Greater(Vector3.Dot(InModel(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm), left), 0.98f);
            Assert.Greater(Vector3.Dot(InModel(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg), limbs.UpperLeg), 0.98f);
            Assert.Greater(Vector3.Dot(InModel(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot), limbs.LowerLeg), 0.98f);
            Assert.IsFalse(animator.enabled, "애니메이터가 덮어쓰지 않게 멈춘다");
            Assert.AreEqual(restReach * limbs.Stretch, Reach(), restReach * 0.05f, "위팔이 늘어난다");

            body.Restore();
            Assert.IsTrue(animator.enabled);
            Assert.AreEqual(0f, Quaternion.Angle(restArm, arm.localRotation), 0.01f);
            Assert.AreEqual(restScale, arm.localScale);
        }

        [Test]
        public void 무게_0이면_원래_자세_그대로()
        {
            var arm = Bone(HumanBodyBones.RightUpperArm);
            var rest = arm.localRotation;
            var body = SkydiveDownedBody.Capture(visual.transform, model);
            body.PoseLimbs(SkydiveDownedLook.LimbPose(SkydiveRespawnCause.Landing, 0f));
            Assert.AreEqual(0f, Quaternion.Angle(rest, arm.localRotation), 0.01f);
        }

        [Test]
        public void 휴머노이드가_아니면_팔다리는_건너뛴다()
        {
            var plain = new GameObject("Plain");
            spawned.Add(plain);
            var m = new GameObject("Model").transform;
            m.SetParent(plain.transform, false);
            var body = SkydiveDownedBody.Capture(plain.transform, m);
            Assert.DoesNotThrow(() => body.PoseLimbs(SkydiveDownedLook.LimbPose(SkydiveRespawnCause.Landing, 0.3f)));
            Assert.DoesNotThrow(() => body.Restore());
        }
    }
    /// <summary>얼굴 그림판 약속 — 6번째 칸(기절)이 비어 있으면 쓰러진 몸의 얼굴이 사라진다.</summary>
    public class ChibiFaceAtlasDrawnTests
    {
        [Test]
        public void 모든_얼굴_그림판에_기절_칸이_그려져_있다()
        {
            var atlases = new HashSet<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Art/Characters", "Assets/Characters" }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m == null || m.HasProperty("_FaceMap") == false || m.GetTexture("_FaceMap") == null) continue;
                atlases.Add(AssetDatabase.GetAssetPath(m.GetTexture("_FaceMap")));
            }
            foreach (var name in new[] { "Player_Face_Boy", "Player_Face_Girl" })
            {
                Assert.IsTrue(atlases.Any(p => p.Contains(name)), name + " 그림판을 찾아야 이 시험이 의미가 있다");
            }
            foreach (var path in atlases)
            {
                var tex = new Texture2D(2, 2);
                tex.LoadImage(System.IO.File.ReadAllBytes(path));
                var cell = ChibiFaceAtlas.CellST(ChibiExpression.Dizzy);
                int x0 = (int)(cell.z * tex.width), y0 = (int)(cell.w * tex.height);
                int w = (int)(cell.x * tex.width), h = (int)(cell.y * tex.height);
                var pixels = tex.GetPixels(x0, y0, w, h);
                int drawn = pixels.Count(p => p.a > 0.5f);
                Object.DestroyImmediate(tex);
                Assert.Greater(drawn, w * h / 100, path + " 기절 칸이 비어 있다");
            }
        }
    }
}
