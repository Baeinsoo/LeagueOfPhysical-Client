using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>얼굴·머리 모양·몸·고글을 따로 고르기 — 번호가 부위가 되고, 어떤 조합이든 몸 한 벌만 켜진다.</summary>
    public class ChibiPartsTests
    {
        private static readonly CosmeticCatalog Cosmetics =
            new CosmeticCatalog(TestEconomyTables.Cosmetics, TestEconomyTables.CosmeticSlots, TestEconomyTables.Currencies);
        private static readonly AppearanceCatalog Appearance = new AppearanceCatalog(TestEconomyTables.AppearanceColors, TestEconomyTables.AppearanceParts);

        private GameObject body;

        [SetUp]
        public void MakeBody() => body = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Chibi/Chibi.prefab"));

        [TearDown]
        public void RemoveBody() => Object.DestroyImmediate(body);

        private static PlayerLook Look(int style, int face = 0, int hair = 0, string hat = null, int hairColor = 0) => new PlayerLook(
            hat == null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["hat"] = hat }, "테스터", 1,
            new CharacterAppearance(0, hairColor, style, 0, face, hair));

        private static ChibiParts Parts(PlayerLook look) => ChibiLookApplier.PartsFor(look, Cosmetics, Appearance);

        private string[] Shown() => body.GetComponentsInChildren<SkinnedMeshRenderer>().Select(r => r.name).OrderBy(n => n).ToArray();

        [Test]
        public void 안_고르면_몸의_원래_것이다()
        {
            Assert.AreEqual(new ChibiParts("Boy", "Boy", "Boy", "Boy"), Parts(Look(1)));
            Assert.AreEqual(new ChibiParts("Girl", "Girl", "Girl", null), Parts(Look(2)));
            Assert.AreEqual(new ChibiParts("Boy", "Boy", "Boy", "Boy"), ChibiLookApplier.PartsFor(null, null, null));
        }

        //  옷 색을 입히지 않는 모드(넉백·카드 러시·말 활쏘기)는 몸만 고르고 색은 재질 그대로 둔다.
        [TestCase("Boy", "Girl")]
        [TestCase("Girl", "Boy")]
        [TestCase("Boy", "Boy")]
        public void 색을_안_입혀도_눈썹은_머리카락과_같은_색이다(string face, string hair)
        {
            ChibiBodyStyles.Apply(body, new ChibiParts("Boy", hair == "Boy" ? "Girl" : "Boy", face, null));
            ChibiBodyStyles.Apply(body, new ChibiParts("Boy", face, hair, null));

            var head = body.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r => r.name == "Head_" + face);
            var block = new MaterialPropertyBlock();
            head.GetPropertyBlock(block);
            Assert.AreEqual((Color32)ChibiBodyStyles.DefaultHairColor(hair).Value, (Color32)block.GetColor("_HairColor"));
        }

        [Test]
        public void 고른_얼굴과_머리_모양은_몸과_상관없다()
        {
            Assert.AreEqual(new ChibiParts("Girl", "Boy", "Boy", null), Parts(Look(2, face: 401, hair: 501)));
            Assert.AreEqual(new ChibiParts("Boy", "Girl", "Girl", "Boy"), Parts(Look(1, face: 402, hair: 502)));
        }

        [Test]
        public void 고른_얼굴형은_몸에_그대로_입혀진다()
        {
            var look = new PlayerLook(null, "테스터", 1, new CharacterAppearance(0, 0, 2, 303, 0, 0));
            Assert.AreEqual(HeadShapes.Of("Egg"), Parts(look).Shape);

            ChibiDresser.Dress(body, null, look, Cosmetics, Appearance);
            Assert.AreEqual(HeadShapes.Of("Egg"), body.GetComponent<ChibiHeadFit>().Shape);
            ChibiDresser.Dress(body, null, Look(2), Cosmetics, Appearance);
            Assert.IsTrue(body.GetComponent<ChibiHeadFit>().Shape.IsDefault, "기본으로 되돌리면 남지 않는다");
        }

        //  표에만 있으면 고를 수 있는데 기본 모습으로 보이고, 코드에만 있으면 고를 수 없다.
        [Test]
        public void 표의_얼굴형과_코드의_얼굴형이_같다()
        {
            CollectionAssert.AreEquivalent(HeadShapes.Names, Appearance.Parts(AppearanceCatalog.HeadShapePart).Select(p => p.AssetName));
        }

        [Test]
        public void 표에_없거나_부위가_틀린_번호는_몸의_원래_것이다()
        {
            Assert.AreEqual(new ChibiParts("Girl", "Girl", "Girl", null), Parts(Look(2, face: 999, hair: 401)));
        }

        [TestCase(1, null, "Boy")]
        [TestCase(1, "hat_none", "Boy")]
        [TestCase(1, "hat_bare", null)]
        [TestCase(1, "hat_goggles", "Boy")]
        [TestCase(1, "hat_cube_red", null)]
        [TestCase(1, "hat_from_the_future", "Boy")]
        [TestCase(2, null, null)]
        [TestCase(2, "hat_none", null)]
        [TestCase(2, "hat_bare", null)]
        [TestCase(2, "hat_goggles", "Boy")]
        [TestCase(2, "hat_cube_red", null)]
        public void 고글은_모자_칸이_정한다(int style, string hat, string want) => Assert.AreEqual(want, Parts(Look(style, hat: hat)).Goggles);

        [Test]
        public void 어떤_조합이든_머리_하나_머리카락_하나_몸_한_벌만_켜진다()
        {
            //  앞 조합의 흔적이 남지 않는지도 보려고 몸 하나에 차례로 입힌다.
            foreach (int style in new[] { 1, 2 })
            foreach (var face in Appearance.Parts(AppearanceCatalog.FacePart))
            foreach (var hair in Appearance.Parts(AppearanceCatalog.HairStylePart))
            foreach (string hat in new[] { "hat_bare", "hat_goggles" })
            {
                ChibiBodyStyles.Apply(body, Parts(Look(style, face.Id, hair.Id, hat)));
                string b = style == 1 ? "Boy" : "Girl";
                var want = new List<string> { "Head_" + face.AssetName, "Hair_" + hair.AssetName, "Skin_" + b, "Top_" + b, "Bottom_" + b, "Shoes_" + b };
                if (hat == "hat_goggles") want.Add("Goggles_Boy");
                CollectionAssert.AreEquivalent(want, Shown());
            }
        }

        [Test]
        public void 이_몸에_없는_모양이면_원래_것을_켠다()
        {
            ChibiBodyStyles.Apply(body, new ChibiParts("Girl", "Robot", "Mohawk", "Ski"));
            CollectionAssert.AreEquivalent(new[] { "Head_Girl", "Hair_Girl", "Skin_Girl", "Top_Girl", "Bottom_Girl", "Shoes_Girl" }, Shown());
        }

        [Test]
        public void 머리색을_안_고르면_쓰고_있는_머리_모양의_색이고_나머지는_몸의_색이다()
        {
            var boy = ChibiBodyStyles.DefaultColors(ChibiBodyStyle.Boy);
            var girl = ChibiBodyStyles.DefaultColors(ChibiBodyStyle.Girl);
            var colors = ChibiLookApplier.ColorsFor(Look(1, hair: 502), Cosmetics, Appearance);
            Assert.AreEqual(girl.Hair, colors.Hair);
            Assert.AreEqual((boy.Top, boy.Skin, boy.Bottom), (colors.Top, colors.Skin, colors.Bottom));
            Assert.AreEqual(Appearance.Hair(204), ChibiLookApplier.ColorsFor(Look(1, hair: 502, hairColor: 204), Cosmetics, Appearance).Hair);
        }

        [Test]
        public void 표의_모든_모양이_프리팹에_있다()
        {
            var names = body.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r => r.name).ToArray();
            foreach (var f in Appearance.Parts(AppearanceCatalog.FacePart)) CollectionAssert.Contains(names, "Head_" + f.AssetName);
            foreach (var h in Appearance.Parts(AppearanceCatalog.HairStylePart)) CollectionAssert.Contains(names, "Hair_" + h.AssetName);
            foreach (var item in TestEconomyTables.Cosmetics.DataList)
                if (item.AssetKind == ChibiLookApplier.GogglesHatKind) CollectionAssert.Contains(names, "Goggles_" + item.AssetKey);
        }
    }
}
