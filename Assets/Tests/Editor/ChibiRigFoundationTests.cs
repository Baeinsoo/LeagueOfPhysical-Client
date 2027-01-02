using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>선수 뼈대의 기초 — 동작과 표정이 이 위에 쌓인다. 모델을 갈아 끼울 때마다 여기서 걸러진다.</summary>
    public class ChibiRigFoundationTests
    {
        private const string Path = "Assets/Characters/Chibi/Chibi.prefab";

        private GameObject go;
        private Animator animator;

        [SetUp]
        public void SetUp()
        {
            go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Path));
            animator = ChibiRig.AnimatorOf(go);
            ChibiShoulders.AttachTo(go);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(go);

        //  엄지가 검지로 등록돼 있으면 주먹을 쥘 때도, 밖에서 가져온 동작에서도 엄지가 엉뚱하게 꺾인다.
        [Test]
        public void 엄지는_엄지로_손가락은_가운뎃손가락으로_등록된다()
        {
            foreach (var (human, bone) in new[]
            {
                (HumanBodyBones.LeftThumbProximal, "Left_HandThumb1"), (HumanBodyBones.LeftThumbIntermediate, "Left_HandThumb2"),
                (HumanBodyBones.LeftMiddleProximal, "Left_HandIndex1"), (HumanBodyBones.LeftMiddleIntermediate, "Left_HandIndex2"),
                (HumanBodyBones.RightThumbProximal, "RightHandThumb1"), (HumanBodyBones.RightThumbIntermediate, "RightHandThumb2"),
                (HumanBodyBones.RightMiddleProximal, "RightHandIndex1"), (HumanBodyBones.RightMiddleIntermediate, "RightHandIndex2"),
            })
            {
                var t = animator.GetBoneTransform(human);
                Assert.IsNotNull(t, human.ToString());
                Assert.AreEqual(bone, t.name, human.ToString());
            }
            foreach (var none in new[] { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftLittleProximal, HumanBodyBones.RightIndexProximal, HumanBodyBones.RightLittleProximal })
            {
                Assert.IsNull(animator.GetBoneTransform(none), none.ToString());
            }
        }

        private static readonly string[] Motions = { "Idle", "Run", "Happy", "HappyTwirl", "Sad", "Fall", "SkySpread", "SkyDive", "SkyGlide" };

        private SkinnedMeshRenderer[] Parts => go.GetComponentsInChildren<SkinnedMeshRenderer>(true);

        private SkinnedMeshRenderer Part(string name) => Parts.Single(r => r.name == name);

        /// <summary>모든 동작을 여덟 순간씩 세워 본다.</summary>
        private void ForEachPose(System.Action<string> check)
        {
            foreach (var name in Motions)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Characters/Chibi/Anim/" + name + ".anim");
                Assert.IsNotNull(clip, name);
                for (int i = 0; i < 8; i++)
                {
                    clip.SampleAnimation(animator.gameObject, clip.length * i / 8f);
                    go.GetComponent<ChibiShoulders>()?.Tick();
                    check(name + " " + i + "/8");
                }
            }
        }

        private static Vector3[] Baked(SkinnedMeshRenderer r)
        {
            var mesh = new Mesh();
            r.BakeMesh(mesh, true);
            var points = mesh.vertices;
            Object.DestroyImmediate(mesh);
            for (int i = 0; i < points.Length; i++) points[i] = r.transform.TransformPoint(points[i]);
            return points;
        }

        //  보조 뼈가 안 돌면 팔을 들 때 어깨 살이 접힌 종이처럼 꺾인다.
        [Test]
        public void 팔을_들면_어깨_보조_뼈가_절반만_돈다()
        {
            foreach (var bone in new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm })
            {
                var arm = animator.GetBoneTransform(bone);
                var half = arm.parent.Find(arm.name + "Half");
                Assert.IsNotNull(half, arm.name);
                Quaternion armRest = arm.rotation, halfRest = half.rotation;
                arm.Rotate(Vector3.forward, 80f, Space.World);
                go.GetComponent<ChibiShoulders>().Tick();
                Assert.AreEqual(80f, Quaternion.Angle(armRest, arm.rotation), 0.1f);
                Assert.AreEqual(40f, Quaternion.Angle(halfRest, half.rotation), 0.1f);
                Assert.AreEqual(40f, Quaternion.Angle(half.rotation * Quaternion.Inverse(halfRest) * armRest, arm.rotation), 0.1f, "같은 쪽으로");
            }
        }

        //  스매시 아레나·카드 러시·말 활쏘기는 옷을 입히지 않고 캐릭터만 고른다. 거기서도 어깨가 돌아야 한다.
        [Test]
        public void 옷을_안_입히는_모드에서도_어깨_보조_뼈가_붙는다()
        {
            Object.DestroyImmediate(go.GetComponent<ChibiShoulders>());
            ChibiDresser.ShowBody(go, ChibiBodyStyles.OriginalParts(ChibiBodyStyle.Girl));
            ChibiDresser.ShowBody(go, ChibiBodyStyles.OriginalParts(ChibiBodyStyle.Boy));
            Assert.AreEqual(1, go.GetComponents<ChibiShoulders>().Length);
            Assert.IsTrue(Part("Head_Boy").gameObject.activeInHierarchy);
            Assert.IsFalse(Part("Head_Girl").gameObject.activeInHierarchy);
        }

        //  쓰러진 몸은 팔을 늘려 그린다. 보조 뼈만 제 길이면 어깨에서 끊겨 보인다.
        [Test]
        public void 팔을_늘리면_보조_뼈도_같이_늘어난다()
        {
            var arm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            arm.localScale = new Vector3(1f, 1.4f, 1f);
            go.GetComponent<ChibiShoulders>().Tick();
            Assert.AreEqual(1.4f, arm.parent.Find(arm.name + "Half").localScale.y, 0.001f);
        }

        //  민소매는 몸통에 붙은 옷이다. 팔을 따라가면 겨드랑이 천이 뾰족하게 끌려 올라간다 — 드러난 겨드랑이는 살이 메운다.
        [Test]
        public void 민소매는_팔을_따라가지_않는다()
        {
            var top = Part("Top_Boy");
            var arms = top.bones.Select(b => b.name.Contains("Arm")).ToArray();
            foreach (var w in top.sharedMesh.boneWeights)
                Assert.IsFalse((arms[w.boneIndex0] && w.weight0 > 0f) || (arms[w.boneIndex1] && w.weight1 > 0f) || (arms[w.boneIndex2] && w.weight2 > 0f) || (arms[w.boneIndex3] && w.weight3 > 0f));
        }

        //  상자 밖으로 나간 머리카락·손발은 몸이 화면 가장자리에 있을 때 통째로 사라진다.
        [Test]
        public void 어떤_동작에서도_몸이_화면_판정_상자를_벗어나지_않는다()
        {
            ForEachPose(pose =>
            {
                foreach (var r in Parts)
                {
                    var box = r.localBounds;
                    box.Expand(1e-4f);
                    foreach (var p in Baked(r)) Assert.IsTrue(box.Contains(r.rootBone.InverseTransformPoint(p)), r.name + " " + pose);
                }
            });
        }

        //  화질 단계가 점마다 쓰는 뼈 수를 줄이면(Medium = 폰, 전에는 2개) 어깨·엉덩이의 옷이 2~3 cm 어긋난다.
        //  렌더러의 quality로는 이 한도를 못 넘는다 — 단계마다 네 개여야 한다.
        [Test]
        public void 폰_화질에서도_몸이_PC와_똑같이_움직인다()
        {
            var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]).FindProperty("m_QualitySettings");
            for (int i = 0; i < settings.arraySize; i++)
            {
                var level = settings.GetArrayElementAtIndex(i);
                Assert.AreEqual((int)SkinWeights.FourBones, level.FindPropertyRelative("skinWeights").intValue, level.FindPropertyRelative("name").stringValue);
            }
        }

        //  한쪽 다리를 들 때 반대쪽 바지·신발이 딸려 오면 안 된다.
        [TestCase("_Boy")]
        [TestCase("_Girl")]
        public void 다리와_팔은_반대쪽_뼈를_따라가지_않는다(string suffix)
        {
            foreach (var part in new[] { "Skin", "Bottom", "Shoes" })
            {
                var r = Part(part + suffix);
                var side = r.bones.Select(b => b.name.StartsWith("Left_") ? 1 : b.name.StartsWith("Right") ? -1 : 0).ToArray();
                foreach (var w in r.sharedMesh.boneWeights)
                {
                    var used = new[] { (w.boneIndex0, w.weight0), (w.boneIndex1, w.weight1), (w.boneIndex2, w.weight2), (w.boneIndex3, w.weight3) }
                        .Where(b => b.Item2 > 0f).Select(b => side[b.Item1]).ToArray();
                    Assert.IsFalse(used.Contains(1) && used.Contains(-1), part + suffix);
                }
            }
        }

        //  가중치가 어긋나면 관절에서 살과 천이 길게 찢겨 늘어난다(고치기 전 8.3배).
        [TestCase("_Boy")]
        [TestCase("_Girl")]
        public void 어떤_동작에서도_살과_옷이_길게_늘어나지_않는다(string suffix)
        {
            var parts = new[] { "Skin", "Top", "Bottom", "Shoes" }.Select(p => Part(p + suffix)).ToArray();
            var edges = parts.Select(r =>
            {
                var v = r.sharedMesh.vertices;
                var t = r.sharedMesh.GetIndices(0);
                return Enumerable.Range(0, t.Length).Select(i => (a: t[i], b: t[i % 3 == 2 ? i - 2 : i + 1]))
                    .Select(e => (e.a, e.b, length: Vector3.Distance(r.localToWorldMatrix.MultiplyPoint3x4(v[e.a]), r.localToWorldMatrix.MultiplyPoint3x4(v[e.b]))))
                    .Where(e => e.length > 0.0024f).ToArray();
            }).ToArray();
            ForEachPose(pose =>
            {
                for (int i = 0; i < parts.Length; i++)
                {
                    var p = Baked(parts[i]);
                    Assert.Less(edges[i].Max(e => Vector3.Distance(p[e.a], p[e.b]) / e.length), 4.5f, parts[i].name + " " + pose);
                }
            });
        }

        /// <summary>
        /// 이 옷 속에 있어야 하는 살인가. 민소매 구멍으로 드나드는 팔 통(어깨에서 팔꿈치 쪽으로 뻗은 원통)은 아니다.
        /// 쉬는 자세의 자리로만 고른다 — 가중치로 고르면 가중치가 망가졌을 때 그 살이 시험에서 빠져 버린다.
        /// </summary>
        private bool[] StaysUnder(SkinnedMeshRenderer cloth, Vector3[] rest)
        {
            const float IntoArm = 0.005f, ArmRadius = 0.0132f, Widening = 0.17f;   // 모델 단위(키 0.475). 팔은 팔꿈치 쪽으로 조금 굵어진다
            var model = animator.transform;
            var arms = new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm }.Select(bone =>
            {
                var shoulder = model.InverseTransformPoint(animator.GetBoneTransform(bone).position);
                return (shoulder, along: (model.InverseTransformPoint(animator.GetBoneTransform(bone + 2).position) - shoulder).normalized);
            }).ToArray();
            return rest.Select(p => cloth.name != "Top_Boy" || !arms.Any(arm =>
            {
                var from = model.InverseTransformPoint(p) - arm.shoulder;
                float into = Vector3.Dot(from, arm.along);
                return into > IntoArm && (from - into * arm.along).magnitude < ArmRadius + Widening * into;
            })).ToArray();
        }

        //  살과 옷은 따로 된 메시다. 다르게 움직이면 소매가 벌어지거나 살이 옷 밖으로 나온다(고치기 전 6.6 cm).
        [TestCase("_Boy")]
        [TestCase("_Girl")]
        public void 옷이_덮은_살에서_떨어져_나가지_않는다(string suffix)
        {
            var skin = Part("Skin" + suffix);
            var cloths = new[] { "Top", "Bottom", "Shoes" }.Select(p => Part(p + suffix)).ToArray();
            var rest = Baked(skin);
            var outward = skin.sharedMesh.normals.Select(n => skin.transform.TransformDirection(n)).ToArray();
            var pairs = cloths.Select(cloth =>
            {
                var c = Baked(cloth);
                var under = StaysUnder(cloth, rest);
                return Enumerable.Range(0, rest.Length).Select(i =>
                {
                    int nearest = 0;
                    float best = float.MaxValue;
                    for (int k = 0; k < c.Length; k++)
                    {
                        float d = (c[k] - rest[i]).sqrMagnitude;
                        if (d < best) (best, nearest) = (d, k);
                    }
                    float gap = Mathf.Sqrt(best);
                    return (skin: i, cloth: nearest, gap, covered: under[i] && gap < 0.015f && Vector3.Dot(c[nearest] - rest[i], outward[i]) > gap * 0.6f);
                }).Where(e => e.covered).ToArray();
            }).ToArray();
            ForEachPose(pose =>
            {
                var s = Baked(skin);
                for (int i = 0; i < cloths.Length; i++)
                {
                    var c = Baked(cloths[i]);
                    Assert.Less(pairs[i].Max(e => Vector3.Distance(s[e.skin], c[e.cloth]) - e.gap), 0.05f, cloths[i].name + " " + pose);
                }
            });
        }

        //  위 시험은 거리만 본다. 여기서는 옷 겉으로 나온 길이를 잰다(고치기 전 소년 윗옷 3.2 cm).
        [TestCase("Top_Boy", "Skin_Boy")]
        [TestCase("Top_Girl", "Skin_Girl")]
        [TestCase("Shoes_Boy", "Skin_Boy")]
        [TestCase("Shoes_Girl", "Skin_Girl")]
        public void 살이_옷_밖으로_나오지_않는다(string clothName, string skinName)
        {
            SkinnedMeshRenderer cloth = Part(clothName), skin = Part(skinName);
            var faces = cloth.sharedMesh.triangles;
            Vector3[] c = Baked(cloth), s = Baked(skin);
            var under = StaysUnder(cloth, s);
            var pairs = Enumerable.Range(0, s.Length).Select(i =>
            {
                float best = 0.018f;
                int face = -1;
                Vector3 at = default;
                for (int f = 0; f < faces.Length; f += 3)
                {
                    Vector3 a = c[faces[f]], b = c[faces[f + 1]], d = c[faces[f + 2]];
                    if (((a + b + d) / 3f - s[i]).sqrMagnitude > 0.0036f) continue;
                    var bary = Closest(s[i], a, b, d);
                    float away = Vector3.Distance(bary.x * a + bary.y * b + bary.z * d, s[i]);
                    if (away < best) (best, face, at) = (away, f, bary);
                }
                return (skin: i, face, at, away: best);
            }).Where(e => under[e.skin] && e.face >= 0 && Out(e.skin, e.face, e.at) < -Mathf.Max(0.0006f, 0.6f * e.away)).ToArray();
            Assert.Greater(pairs.Length, 20, "옷에 덮인 살");

            float worst = 0f;
            string when = "";
            ForEachPose(pose =>
            {
                (c, s) = (Baked(cloth), Baked(skin));
                float most = pairs.Max(e => Out(e.skin, e.face, e.at));
                if (most > worst) (worst, when) = (most, pose);
            });
            Assert.Less(worst, 0.008f, when);

            float Out(int i, int f, Vector3 bary)
            {
                Vector3 a = c[faces[f]], b = c[faces[f + 1]], d = c[faces[f + 2]];
                return Vector3.Dot(s[i] - (bary.x * a + bary.y * b + bary.z * d), Vector3.Cross(b - a, d - a).normalized);
            }
        }

        /// <summary>세모 위에서 p에 가장 가까운 점. 세 꼭짓점을 섞는 비율로 돌려준다.</summary>
        private static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a;
            float d1 = Vector3.Dot(ab, p - a), d2 = Vector3.Dot(ac, p - a);
            if (d1 <= 0f && d2 <= 0f) return new Vector3(1f, 0f, 0f);
            float d3 = Vector3.Dot(ab, p - b), d4 = Vector3.Dot(ac, p - b);
            if (d3 >= 0f && d4 <= d3) return new Vector3(0f, 1f, 0f);
            float d5 = Vector3.Dot(ab, p - c), d6 = Vector3.Dot(ac, p - c);
            if (d6 >= 0f && d5 <= d6) return new Vector3(0f, 0f, 1f);
            float vc = d1 * d4 - d3 * d2, vb = d5 * d2 - d1 * d6, va = d3 * d6 - d5 * d4;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f) return new Vector3(1f - d1 / (d1 - d3), d1 / (d1 - d3), 0f);
            if (vb <= 0f && d2 >= 0f && d6 <= 0f) return new Vector3(1f - d2 / (d2 - d6), 0f, d2 / (d2 - d6));
            float w = (d4 - d3) / (d4 - d3 + d5 - d6);
            if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) return new Vector3(0f, 1f - w, w);
            return new Vector3(va, vb, vc) / (va + vb + vc);
        }

        [TestCase(HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftThumbIntermediate)]
        [TestCase(HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightThumbIntermediate)]
        public void 손바닥에_물건_쥘_자리가_있다(HumanBodyBones handBone, HumanBodyBones knuckleBone, HumanBodyBones thumbBone)
        {
            var hand = animator.GetBoneTransform(handBone);
            var grip = ChibiHandSpots.Grip(hand);
            Assert.AreNotSame(hand, grip, "손목이 아니라 손바닥");
            var knuckle = animator.GetBoneTransform(knuckleBone).position;
            Assert.Less(Vector3.Distance(grip.position, knuckle), Vector3.Distance(grip.position, hand.position), "손목보다 손가락 뿌리에 가깝다");
            Assert.Less(Vector3.Distance(grip.position, knuckle), 0.06f, "손가락 뿌리 바로 앞(게임 크기 m)");
            var thumb = Vector3.ProjectOnPlane(animator.GetBoneTransform(thumbBone).position - hand.position, knuckle - hand.position).normalized;
            Assert.Greater(Vector3.Dot(grip.up, thumb), 0.5f, "위 = 엄지 쪽");

            //  주먹을 쥐면 자리는 손가락과 손바닥 사이에 있고, 손가락이 손바닥 앞(+Z)을 덮는다.
            var hinge = Vector3.Cross(knuckle - hand.position, grip.forward).normalized;
            foreach (var bone in new[] { knuckleBone, knuckleBone + 1 })
                animator.GetBoneTransform(bone).Rotate(hinge, 80f, Space.World);
            foreach (var skin in new[] { "Skin_Boy", "Skin_Girl" })
            {
                var points = Baked(Part(skin));
                Assert.Less(points.Min(p => Vector3.Distance(p, grip.position)), 0.03f, skin + " 손안에 들어온다");
                Assert.Greater(points.Where(p => Vector3.Distance(p, grip.position) < 0.09f).Max(p => Vector3.Dot(p - grip.position, grip.forward)), 0.015f, skin + " 손가락이 앞을 덮는다");
            }
        }
    }
}
