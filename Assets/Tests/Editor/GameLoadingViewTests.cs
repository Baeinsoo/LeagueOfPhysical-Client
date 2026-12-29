using System.IO;
using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>로딩판 — 종목 소개판 요소와 하얀 빛.</summary>
    public class GameLoadingViewTests
    {
        [Test]
        public void 종목_소개판_요소가_있다()
        {
            var uxml = File.ReadAllText("Assets/UI/Overlay/GameLoadingView.uxml");
            foreach (var name in new[] { "loading-tag", "loading-title", "loading-map", "loading-desc", "loading-dots", "loading-flash" })
                StringAssert.Contains($"name=\"{name}\"", uxml);
            StringAssert.DoesNotContain("loading_screen", File.ReadAllText("Assets/UI/Overlay/GameLoadingView.uss"));
        }

        [Test]
        public void 이기는_법_그림은_만들어_둔_종목에만_나온다()
        {
            for (int mode = 5; mode <= 13; mode++) Assert.IsTrue(LOP.UI.WinDemo.Has(mode, 0), mode.ToString());
            foreach (int map in new[] { 23, 24, 27 }) Assert.IsTrue(LOP.UI.WinDemo.Has(14, map), map.ToString());
            Assert.IsFalse(LOP.UI.WinDemo.Has(14, 0), "브레인 러시는 경기장마다 하는 일이 달라 경기장을 모르면 비운다");
            Assert.IsFalse(LOP.UI.WinDemo.Has(0, 0), "종목을 아직 모를 때");

            var demo = new LOP.UI.WinDemo();
            demo.Show(0, 0);
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.None, demo.style.display.value);
            demo.Show(11, 15);
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.Flex, demo.style.display.value);
            StringAssert.Contains("loading-demo", File.ReadAllText("Assets/UI/Overlay/GameLoadingView.uxml"));
        }

        [Test]
        public void 마스터데이터가_아직_없어도_던지지_않고_입장_중()
        {
            //  재접속이면 입구 씬에서 마스터데이터를 읽기 전에 로딩판이 열린다. 여기서 던지면 닫을 수 없는 판이 남는다(리뷰 지적).
            var text = LOP.UI.GameLoadingView.ComposeText(0, 0, 0, null, null);
            Assert.AreEqual(LOP.UI.LoadingBoardText.Entering, text.Title);
        }

        [Test]
        public void 하얀_빛이_걷히며_판이_드러난다()
        {
            var uss = File.ReadAllText("Assets/UI/Overlay/GameLoadingView.uss");
            StringAssert.Contains(".loading-flash--on { opacity: 1; }", uss);
            //  열리는 순간부터 하양 — 판 전체가 투명에서 차오르고(3D 위로 하얀 빛), 그다음 하양이 걷힌다.
            StringAssert.Contains(".loading-root--enter { opacity: 0; }", uss);
            var uxml = File.ReadAllText("Assets/UI/Overlay/GameLoadingView.uxml");
            StringAssert.Contains("loading-flash loading-flash--on", uxml);
            StringAssert.Contains("loading-root loading-root--enter", uxml);
            StringAssert.Contains("transition-property: opacity;", uss);
        }
    }
}
