using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LOP.Tests
{
    public class ChibiPrefabTests
    {
        private const string Path = "Assets/Characters/Chibi/Chibi.prefab";

        [Test]
        public void 프리팹은_휴머노이드_애니메이터와_필요한_파라미터를_가진다()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            Assert.IsNotNull(prefab, Path);
            var animator = ChibiRig.AnimatorOf(prefab);
            Assert.IsNotNull(animator);
            Assert.IsTrue(animator.avatar != null && animator.avatar.isHuman);
            var controller = (UnityEditor.Animations.AnimatorController)animator.runtimeAnimatorController;
            CollectionAssert.IsSubsetOf(new[] { "Run", "Hit", "Happy", "Sad" }, controller.parameters.Select(p => p.name).ToArray());
        }

        [Test]
        public void 프리팹에는_커스텀_스크립트가_없다()
        {
            //  서버 파드도 이 프리팹을 로드한다 — 클라 전용 스크립트가 붙어 있으면 서버에서 "missing script"가 된다.
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            Assert.IsNotNull(prefab, Path);
            var custom = prefab.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m != null).ToArray();
            Assert.IsEmpty(custom);
        }

        private static SkinnedMeshRenderer Find(GameObject go, string name) =>
            go.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == name);

        private static readonly string[] BoyParts = { "Head_Boy", "Hair_Boy", "Skin_Boy", "Top_Boy", "Bottom_Boy", "Shoes_Boy", "Goggles_Boy" };
        private static readonly string[] GirlParts = { "Head_Girl", "Hair_Girl", "Skin_Girl", "Top_Girl", "Bottom_Girl", "Shoes_Girl" };

        //  옷·신발을 갈아입힐 수 있게 부위마다 메시가 따로다.
        [Test]
        public void 두_캐릭터의_부위가_따로_있고_처음엔_소년만_켜져_있다()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var all = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            CollectionAssert.AreEquivalent(BoyParts.Concat(GirlParts), all.Select(r => r.name));
            CollectionAssert.AreEquivalent(BoyParts, all.Where(r => r.gameObject.activeSelf).Select(r => r.name));
            Assert.AreSame(Find(prefab, "Head_Boy"), ChibiFace.ModelFaceRenderer(prefab));
        }

        [TestCase("_Boy")]
        [TestCase("_Girl")]
        public void 표정은_머리만_그리고_머리카락과_옷은_그리지_않는다(string suffix)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var head = Find(prefab, "Head" + suffix).sharedMaterials.Single();
            Assert.AreEqual("LOP/ToonCharacter", head.shader.name);
            Assert.AreEqual("Player_SkinMask", head.GetTexture("_RegionMask").name, "머리카락 없는 살 머리");
            Assert.AreEqual("Player_Face" + suffix, head.GetTexture("_FaceMap").name);
            Assert.AreEqual("Player_FaceMask" + suffix, head.GetTexture("_FaceMask").name);
            Assert.AreEqual(1f, head.GetFloat("_UseFace"));
            Vector4 normal = ChibiFaceAtlas.CellST(ChibiExpression.Normal);
            Assert.AreEqual(normal, head.GetVector("_FaceMap_ST"));
            Assert.AreEqual(normal, head.GetVector("_FaceEyes_ST"));
            Assert.Greater(head.GetFloat("_OutlineWidth"), 0f);

            var hair = Find(prefab, "Hair" + suffix).sharedMaterials.Single();
            Assert.AreEqual("Player_Hair" + suffix, hair.GetTexture("_BaseMap").name);
            Assert.AreEqual("Player_HairMask" + suffix, hair.GetTexture("_RegionMask").name);
            Assert.AreEqual(1f, hair.GetFloat("_HairInGreen"));
            Assert.AreEqual(0f, hair.GetFloat("_UseFace"));

            foreach (var part in new[] { "Skin", "Top", "Bottom", "Shoes" })
            {
                var m = Find(prefab, part + suffix).sharedMaterials.Single();
                Assert.AreEqual("LOP/ToonCharacter", m.shader.name, part);
                Assert.AreEqual(0f, m.GetFloat("_UseFace"), part);
                Assert.AreEqual(0f, m.GetFloat("_HairInGreen"), part);
            }
        }

        //  고르지 않은 색이면 그림 그대로 나와야 한다 — 셰이더는 "고른 색 − 처음 색"만큼만 바꾸므로 두 값이 같아야 한다.
        [TestCase(ChibiBodyStyle.Boy)]
        [TestCase(ChibiBodyStyle.Girl)]
        public void 재질의_처음_색은_캐릭터의_처음_색과_같다(ChibiBodyStyle style)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var own = ChibiBodyStyles.DefaultColors(style);
            foreach (var part in new[] { "Head", "Hair", "Skin", "Top", "Bottom", "Shoes" })
            {
                var m = Find(prefab, part + ChibiBodyStyles.SuffixOf(style)).sharedMaterial;
                foreach (var (name, want) in new[] { ("Skin", own.Skin), ("Top", own.Top), ("Bottom", own.Bottom), ("Hair", own.Hair) })
                {
                    Assert.AreEqual((Color32)want, (Color32)m.GetColor("_" + name + "Color"), part + " " + name);
                    Assert.AreEqual((Color32)want, (Color32)m.GetColor("_Own" + name + "Color"), part + " 처음 " + name);
                }
            }
        }

        //  가까이서는 곱게, 멀어지면 가볍게 — 여덟 명이 한 화면에 선다.
        [Test]
        public void 부위마다_멀리서_쓸_가벼운_단계가_있다()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            foreach (var parts in new[] { BoyParts, GirlParts })
            {
                long near = 0, far = 0;
                foreach (var name in parts)
                {
                    var mesh = Find(prefab, name).sharedMesh;
                    near += mesh.GetIndexCount(0) / 3;
                    far += mesh.GetLod(0, mesh.lodCount - 1).indexCount / 3;
                }
                Assert.Less(near, 30000, "가까이");
                Assert.Less(far, 8000, "멀리");
            }
        }

        //  머리카락은 갈아 끼우는 물건이다 — 벗겨도 머리는 뒤통수와 정수리까지 막힌 온전한 모양이고, 어느 머리카락이든 머리 뼈만 따라간다.
        [TestCase("_Boy")]
        [TestCase("_Girl")]
        public void 머리카락을_벗겨도_머리가_온전하다(string suffix)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var mesh = Find(prefab, "Head" + suffix).sharedMesh;
            var points = mesh.vertices;
            var faces = mesh.GetIndices(0);
            var center = mesh.bounds.center;
            foreach (var way in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back,
                new Vector3(1, 1, 1), new Vector3(-1, 1, 1), new Vector3(1, -1, 1), new Vector3(1, 1, -1), new Vector3(-1, -1, 1), new Vector3(1, -1, -1), new Vector3(-1, 1, -1), new Vector3(-1, -1, -1) })
            {
                Assert.IsTrue(Enumerable.Range(0, faces.Length / 3).Any(f => Hits(center, way, points[faces[f * 3]], points[faces[f * 3 + 1]], points[faces[f * 3 + 2]])), way + " 쪽이 뚫렸다");
            }

            var hair = Find(prefab, "Hair" + suffix);
            foreach (var w in hair.sharedMesh.boneWeights)
            {
                var bone = hair.bones[w.boneIndex0];
                Assert.IsTrue(bone.name == "Head" || bone.parent.name == "Head", bone.name);
            }
        }

        private static bool Hits(Vector3 from, Vector3 way, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, p = Vector3.Cross(way, ac), s = from - a, q = Vector3.Cross(s, ab);
            float det = Vector3.Dot(ab, p);
            if (Mathf.Abs(det) < 1e-12f) return false;
            float u = Vector3.Dot(s, p) / det, v = Vector3.Dot(way, q) / det;
            return u >= -1e-4f && v >= -1e-4f && u + v <= 1.0001f && Vector3.Dot(ac, q) / det > 0f;
        }

        //  팔·다리·목이 조각이면 옷을 바꿀 때마다 이음매에 빈 곳이 생긴다. 살은 이어진 한 덩어리다(옷이 늘 덮는 곳만 뺀다).
        [TestCase("_Boy")]
        [TestCase("_Girl")]
        public void 팔과_목이_한_덩어리로_이어져_있다(string suffix)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var skin = Find(prefab, "Skin" + suffix);
            var points = skin.sharedMesh.vertices;
            var faces = skin.sharedMesh.GetIndices(0);
            var ids = new System.Collections.Generic.Dictionary<Vector3Int, int>();
            var id = points.Select(p =>
            {
                var key = Vector3Int.RoundToInt(p / skin.sharedMesh.bounds.size.magnitude * 1e5f);
                if (!ids.TryGetValue(key, out int n)) ids[key] = n = ids.Count;
                return n;
            }).ToArray();
            var parent = Enumerable.Range(0, ids.Count).ToArray();
            int Root(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
            for (int i = 0; i < faces.Length; i += 3)
            {
                parent[Root(id[faces[i]])] = Root(id[faces[i + 1]]);
                parent[Root(id[faces[i + 1]])] = Root(id[faces[i + 2]]);
            }
            var weights = skin.sharedMesh.boneWeights;
            int PieceOf(string bone)
            {
                int b = System.Array.FindIndex(skin.bones, x => x.name == bone);
                return Root(id[Enumerable.Range(0, weights.Length).First(i => weights[i].boneIndex0 == b && weights[i].weight0 > 0.9f)]);
            }
            Assert.AreEqual(PieceOf("Left_Arm"), PieceOf("RightArm"), "두 팔");
            Assert.AreEqual(PieceOf("Left_Arm"), PieceOf("Left_Hand"), "팔과 손");
        }

        [Test]
        public void 머리카락_끝을_흔들_뼈가_있다()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var head = ChibiRig.AnimatorOf(prefab).GetBoneTransform(HumanBodyBones.Head);
            foreach (var name in new[] { "HairTop_Boy", "HairTop_Girl", "HairLow_Girl" }) Assert.IsNotNull(head.Find(name), name);
        }

        //  에디터(기본 설정)와 기기·서버 번들(플랫폼 설정)이 같은 크기로 줄여 가져와야 화면에서 본 얼굴 화질이 기기와 같다.
        [TestCase("Boy")]
        [TestCase("Girl")]
        public void 표정_아틀라스는_모든_빌드에서_2048로_같게_들어간다(string who)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath("Assets/Art/Characters/Player/Textures/Player_Face_" + who + ".png");
            Assert.IsNotNull(importer);
            Assert.AreEqual(2048, importer.GetDefaultPlatformTextureSettings().maxTextureSize, "기본(에디터)");
            foreach (var platform in new[] { "Standalone", "Android", "iPhone" })
            {
                var settings = importer.GetPlatformTextureSettings(platform);
                int effective = settings.overridden ? settings.maxTextureSize : importer.GetDefaultPlatformTextureSettings().maxTextureSize;
                Assert.AreEqual(2048, effective, platform);
            }
        }

        //  발은 뿌리 높이(바닥)에 닿고, 키는 옛 몸과 비슷하다(캡슐 1.5 m 안).
        [TestCase("_Boy")]
        [TestCase("_Girl")]
        public void 키는_옛_몸과_비슷하고_발이_바닥에_닿는다(string suffix)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Path));
            try
            {
                Assert.AreEqual(0f, WorldHeights(Find(go, "Shoes" + suffix)).Min(), 0.01f, "발");
                Assert.That(WorldHeights(Find(go, "Hair" + suffix)).Max(), Is.InRange(1.36f, 1.5f), "정수리");
            }
            finally { Object.DestroyImmediate(go); }
        }

        private static float[] WorldHeights(SkinnedMeshRenderer renderer)
        {
            var baked = new Mesh();
            renderer.BakeMesh(baked, true);
            var heights = baked.vertices.Select(v => renderer.transform.TransformPoint(v).y).ToArray();
            Object.DestroyImmediate(baked);
            return heights;
        }

        [Test]
        public void 머리_뼈에_모자_자리가_정수리에_있다()
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Path));
            try
            {
                var head = ChibiRig.AnimatorOf(go).GetBoneTransform(HumanBodyBones.Head);
                var spot = head.Find(ChibiLookApplier.HatAnchorName);
                Assert.IsNotNull(spot);
                Assert.That(Vector3.Dot(spot.up, Vector3.up), Is.GreaterThan(0.999f), "모자 자리의 위가 세상 위");
                Assert.That(Vector3.Dot(spot.forward, Vector3.forward), Is.GreaterThan(0.999f), "모자 자리의 앞이 몸 앞");
                float top = WorldHeights(Find(go, "Hair_Boy")).Max();
                Assert.That(spot.position.y, Is.InRange(top - 0.15f, top - 0.01f), "정수리 높이(삐죽 솟은 끝은 빼고)");
            }
            finally { Object.DestroyImmediate(go); }
        }

        //  뿌리는 크기 1 — 쓰는 화면(로비 자리·거인·경기)이 뿌리 크기를 정한다. 모델 배율(0.475m → 1.43m)은 자식이 맡는다.
        [Test]
        public void 뿌리는_크기_1이고_모델_자식이_배율과_애니메이터를_가진다()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            Assert.AreEqual(Vector3.one, prefab.transform.localScale);
            Assert.AreEqual(1, prefab.GetComponents<Component>().Length, "뿌리는 Transform뿐");

            var model = prefab.transform.Find("Model");
            Assert.IsNotNull(model, "자식 Model");
            Assert.AreEqual(3f, model.localScale.x, 1e-4f);
            Assert.IsNotNull(model.GetComponent<Animator>());
            Assert.AreSame(model.GetComponent<Animator>(), ChibiRig.AnimatorOf(prefab));
        }

        [Test]
        public void 원격_캐릭터_그룹에_경로로_등록된다()
        {
            var settings = UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.Settings;
            var entry = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(Path));
            Assert.IsNotNull(entry);
            Assert.AreEqual(Path, entry.address);
            Assert.AreEqual("Character", entry.parentGroup.Name);
        }

        [Test]
        public void 떨어지는_동작이_있다()
        {
            //  PolyOne "Jumping Down"은 루프가 아니다 — 빌더가 루프를 켠 복사본(Fall)을 만들어 쓴다(원본은 안 건드림).
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var controller = (UnityEditor.Animations.AnimatorController)ChibiRig.AnimatorOf(prefab).runtimeAnimatorController;
            CollectionAssert.Contains(controller.parameters.Select(p => p.name).ToArray(), "Falling");
            var fall = controller.layers[0].stateMachine.states.Select(s => s.state).FirstOrDefault(s => s.name == "Fall");
            Assert.IsNotNull(fall);
            Assert.AreEqual("Fall", fall.motion.name);
            Assert.IsTrue(fall.motion.isLooping);
        }

        [Test]
        public void 달리기와_대기가_반복된다()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var controller = (UnityEditor.Animations.AnimatorController)ChibiRig.AnimatorOf(prefab).runtimeAnimatorController;
            foreach (var name in new[] { "Run", "Idle" })
            {
                var state = controller.layers[0].stateMachine.states.Select(s => s.state).FirstOrDefault(s => s.name == name);
                Assert.IsNotNull(state, name);
                Assert.IsTrue(state.motion.isLooping, name + " 클립이 반복되지 않는다");
            }
        }

        //  이 몸에 맞춰 손본 동작이 폴더에 있다 — 빌더가 PolyOne 원본으로 덮으면 다듬은 것이 사라진다.
        [Test]
        public void 동작은_이_몸에_맞춘_클립을_쓴다()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var controller = (UnityEditor.Animations.AnimatorController)ChibiRig.AnimatorOf(prefab).runtimeAnimatorController;
            foreach (var name in new[] { "Idle", "Run", "Happy", "HappyTwirl", "Sad", "Fall" })
            {
                var state = controller.layers[0].stateMachine.states.Select(s => s.state).Single(s => s.name == name);
                Assert.AreEqual("Assets/Characters/Chibi/Anim/" + name + ".anim", AssetDatabase.GetAssetPath(state.motion));
            }
        }

        //  부위 상자가 작으면 화면 가장자리에서 몸은 보이는데 뻗은 손발만 먼저 사라진다.
        [Test]
        public void 부위들은_온몸을_감싸는_같은_상자를_쓴다()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            foreach (var parts in new[] { BoyParts, GirlParts })
            {
                var first = Find(prefab, parts[0]).localBounds;
                foreach (var name in parts)
                {
                    var part = Find(prefab, name);
                    Assert.AreEqual(first, part.localBounds, name);
                    Assert.AreEqual("Hips", part.rootBone.name, name);
                }
                Assert.Greater(first.size.x, 0.45f, "머리끝부터 발끝까지(모델 단위 키 0.475)");
            }
        }

        //  깜박일 때 셰이더는 경계 위(눈)만 감은 눈 칸으로 바꾸고, 얼굴형은 눈과 입을 따로 옮긴다.
        //  그림이 적어 둔 끝을 넘으면 뜬 눈 조각이 남거나 웃는 입이 잘린다.
        [Test]
        public void 표정_그림의_눈과_입은_적어_둔_끝을_넘지_않는다([Values("Boy", "Girl")] string who)
        {
            float border = LOP.ChibiFacePlacement.For(default).eyes.w;
            Assert.That(border, Is.InRange(LOP.ChibiFacePlacement.MouthTop, LOP.ChibiFacePlacement.EyeBottom));

            var face = new Texture2D(2, 2);
            try
            {
                face.LoadImage(System.IO.File.ReadAllBytes($"Assets/Art/Characters/Player/Textures/Player_Face_{who}.png"));
                float cell = face.width / 3f;
                void AssertEmpty(float bottom, float top, float left, float right)
                {
                    for (int i = 0; i < 9; i++)
                    for (float y = bottom; y < top; y += 0.001f)
                    for (float x = left; x <= right; x += 0.001f)
                    {
                        float alpha = face.GetPixel((int)((i % 3 + x) * cell), (int)((2 - i / 3 + y) * cell)).a;
                        Assert.That(alpha, Is.LessThan(0.1f), $"{(LOP.ChibiExpression)i} ({x:F2}, {y:F3})");
                    }
                }
                //  가운데(입이 있는 폭)는 입 위 끝과 눈 아래 끝 사이가 비어 있다.
                AssertEmpty(LOP.ChibiFacePlacement.MouthTop, LOP.ChibiFacePlacement.EyeBottom - 0.001f, 0.3f, 0.7f);
                //  옆쪽은 홍조 아래가 비어 있다 — 홍조가 통째로 눈을 따라간다.
                AssertEmpty(0.05f, LOP.ChibiFacePlacement.BlushBottom, 0.1f, 0.299f);
                AssertEmpty(0.05f, LOP.ChibiFacePlacement.BlushBottom, 0.701f, 0.9f);
            }
            finally { Object.DestroyImmediate(face); }
        }

        //  셰이더는 C# 상수를 못 읽어 같은 숫자를 따로 적는다.
        [Test]
        public void 셰이더의_눈과_입_경계가_코드와_같다()
        {
            string shader = System.IO.File.ReadAllText("Assets/Shaders/LOP/LOPToonCharacter.shader");
            string Number(float v) => v.ToString("0.0###", System.Globalization.CultureInfo.InvariantCulture);
            string border = Number(LOP.ChibiFacePlacement.For(default).eyes.w), blush = Number(LOP.ChibiFacePlacement.BlushBottom);
            StringAssert.Contains($"(0, 0, 0, {border})", shader);
            StringAssert.Contains($"? eye.y > {blush} : f.y > _EyeMove.w", shader);
            StringAssert.Contains($"> 0.2 ? {blush} : {border})", shader);
        }

        //  깜박이는 동안 얼굴 위쪽은 감은 눈 칸, 아래쪽은 원래 칸을 읽는다. 볼 표시가 칸마다 다르면 깜박일 때마다 볼도 깜박인다.
        [TestCase("Boy", 0.71f, 0.8f)]
        [TestCase("Girl", 0.2f, 0.29f)]
        [TestCase("Girl", 0.71f, 0.8f)]
        public void 볼_표시는_아홉_표정에서_똑같다(string who, float left, float right)
        {
            var face = new Texture2D(2, 2);
            try
            {
                face.LoadImage(System.IO.File.ReadAllBytes($"Assets/Art/Characters/Player/Textures/Player_Face_{who}.png"));
                float cell = face.width / 3f;
                Vector4 Ink(int i)
                {
                    var sum = Vector4.zero;
                    for (float y = 0.235f; y < 0.27f; y += 0.001f)
                    for (float x = left; x < right; x += 0.001f)
                    {
                        var c = face.GetPixel((int)((i % 3 + x) * cell), (int)((2 - i / 3 + y) * cell));
                        sum += new Vector4(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
                    }
                    return sum;
                }

                var normal = Ink(0);
                Assert.That(normal.w, Is.GreaterThan(100f), "보통 얼굴에 볼 표시가 있다");
                for (int i = 1; i < 9; i++)
                {
                    var ink = Ink(i);
                    Assert.That(ink.w / normal.w, Is.EqualTo(1f).Within(0.1f), $"{(LOP.ChibiExpression)i} 볼 표시의 양");
                    Assert.That((ink / ink.w - normal / normal.w).magnitude, Is.LessThan(0.03f), $"{(LOP.ChibiExpression)i} 볼 표시의 색");
                }
            }
            finally { Object.DestroyImmediate(face); }
        }

        //  눈알에 비치는 데가 있으면 숯이 됐을 때나 피부색을 바꿨을 때 그 색이 눈 속에 얼룩으로 보인다.
        [Test]
        public void 소녀의_어지러운_눈알에는_비치는_데가_없다([Values(0.306f, 0.694f)] float centerX)
        {
            var face = new Texture2D(2, 2);
            try
            {
                face.LoadImage(System.IO.File.ReadAllBytes("Assets/Art/Characters/Player/Textures/Player_Face_Girl.png"));
                float cell = face.width / 3f;
                for (float r = 0f; r <= 0.95f; r += 0.05f)
                for (float a = 0f; a < Mathf.PI * 2f; a += 0.1f)
                {
                    float x = centerX + Mathf.Cos(a) * r * 0.1f, y = 0.392f + Mathf.Sin(a) * r * 0.108f;
                    Assert.That(face.GetPixel((int)((2 + x) * cell), (int)((1 + y) * cell)).a, Is.GreaterThan(0.95f), $"({x:F2}, {y:F2})");
                }
            }
            finally { Object.DestroyImmediate(face); }
        }

        //  머리카락은 따로 된 메시라 남는 데 없이 머리색을 받는다 — 표시가 빠진 면은 색을 바꿔도 원래 색으로 남는다.
        [Test]
        public void 머리카락은_빠짐없이_머리색을_받는다([Values("Boy", "Girl")] string who)
        {
            var mask = new Texture2D(2, 2);
            try
            {
                mask.LoadImage(System.IO.File.ReadAllBytes($"Assets/Art/Characters/Player/Textures/Player_HairMask_{who}.png"));
                Assert.That(mask.GetPixels32().Count(c => c.r > 0 || c.g < 255 || c.b > 0), Is.Zero);
            }
            finally { Object.DestroyImmediate(mask); }
        }
    }
}
