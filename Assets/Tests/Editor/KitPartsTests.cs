using System.IO;
using LOP.UI;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    /// <summary>3부(타이틀)가 쓰는 키트 부품 — 무대·진행 막대·자막 띠·큰 판.</summary>
    public class KitPartsTests
    {
        [Test]
        public void SharedActionsHaveNonBlockingPlates()
        {
            foreach (var file in Directory.GetFiles("Assets/UI", "*.uxml", SearchOption.AllDirectories))
            {
                if (!File.ReadAllText(file).Contains("kit-action")) continue;
                var tree = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(file).Instantiate();
                var buttons = tree.Query<Button>(className: "kit-action").ToList();
                Assert.IsNotEmpty(buttons, file);
                foreach (var button in buttons)
                {
                    var plate = button.Q<KitPlate>(className: "kit-action__face");
                    Assert.IsNotNull(plate, file + " " + button.name);
                    Assert.AreEqual(PickingMode.Ignore, plate.pickingMode, file);
                    Assert.IsNotNull(button.Q<Label>(), file);
                }
            }
        }

        [Test]
        public void ShopAndLockerUseNonBlockingCardBackground()
        {
            var card = ShopView.BuildCard("테스트", 0, () => { }, out var state);
            var plate = card.Q<KitPlate>(className: "kit-choice");
            Assert.AreSame(plate, card[0]);
            Assert.AreEqual(PickingMode.Ignore, plate.pickingMode);
            Assert.AreSame(card, state.parent);
            Assert.IsNotNull(card.Q(className: "kit-card__art"));
        }

        private static string KitUss => File.ReadAllText("Assets/UI/Kit/Kit.uss");

        [Test]
        public void 무대는_키트에_있고_타이틀은_입구_그림을_쓴다()
        {
            StringAssert.Contains(".kit-stage__light", KitUss);
            StringAssert.Contains(".ranked .kit-stage__glow", KitUss);
            StringAssert.DoesNotContain("lobbyhome-stage", File.ReadAllText("Assets/UI/LobbyHome/LobbyHomeView.uss"));
            StringAssert.DoesNotContain("lobbyhome-stage", File.ReadAllText("Assets/UI/LobbyHome/LobbyHomeView.uxml"));
            var title = File.ReadAllText("Assets/UI/Title/TitleView.uxml");
            StringAssert.Contains("class=\"title-entrance\"", title);
            StringAssert.DoesNotContain("kit-stage", title);
            StringAssert.Contains("url(\"Entrance.png\")", File.ReadAllText("Assets/UI/Title/TitleView.uss"));
        }

        [Test]
        public void 진행_막대_자막_띠_큰_판이_키트에_있다()
        {
            StringAssert.Contains(".kit-progress__fill", KitUss);
            StringAssert.Contains(".kit-lt__tag", KitUss);
            StringAssert.Contains(".kit-panel__face", KitUss);
        }

        [Test]
        public void 진행_비율은_0과_1_사이로_자른다()
        {
            Assert.AreEqual(0f, KitProgress.Clamp01(-0.2f));
            Assert.AreEqual(0.4f, KitProgress.Clamp01(0.4f), 1e-6);
            Assert.AreEqual(1f, KitProgress.Clamp01(1.7f));
            Assert.AreEqual(0f, KitProgress.Clamp01(float.NaN));
        }

        [Test]
        public void 채움_폭은_비율만큼_퍼센트로_준다()
        {
            var fill = new VisualElement();
            KitProgress.SetRatio(fill, 0.6f);
            Assert.AreEqual(LengthUnit.Percent, fill.style.width.value.unit);
            Assert.AreEqual(60f, fill.style.width.value.value, 1e-4);
        }
    }
}
