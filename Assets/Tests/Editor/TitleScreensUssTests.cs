using System.IO;
using LOP.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    /// <summary>로그인·연결 실패 — 키트로 바뀌었고, View가 찾는 이름은 그대로인지.</summary>
    public class TitleScreensUssTests
    {
        [TestCase("Title/TitleView")]
        [TestCase("Overlay/GameLoadingView")]
        [TestCase("LobbyHome/LobbyHomeView")]
        [TestCase("Locker/LockerView")]
        [TestCase("Shop/ShopView")]
        [TestCase("Quest/QuestView")]
        [TestCase("Shell/ProfileView")]
        [TestCase("Shell/SettingsView")]
        [TestCase("Shell/ShellView")]
        public void BroadcastStripUsesSharedPlateAndSafeArea(string view)
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>($"Assets/UI/{view}.uxml").Instantiate();
            var frame = tree.Q(className: SafeArea.ClassName);
            Assert.IsNotNull(frame, view);
            var ticker = frame.Q(className: "kit-ticker");
            Assert.IsNotNull(ticker, view);
            Assert.IsNotNull(ticker.Q<Label>(className: "kit-ticker__text"));
            Assert.AreEqual(PickingMode.Ignore, ticker.Q<KitPlate>(className: "kit-ticker__tag-face").pickingMode);
            Assert.AreEqual(PickingMode.Ignore, ticker.Q(className: "kit-ticker__bleed").pickingMode);
        }

        [Test]
        public void 옛_그림과_옛_카드를_쓰지_않는다()
        {
            foreach (var p in new[] { "Assets/UI/Login/LoginView.uss", "Assets/UI/ServerUnreachable/ServerUnreachableView.uss" })
                StringAssert.DoesNotContain("title_screen", File.ReadAllText(p));
            foreach (var p in new[] { "Assets/UI/Login/LoginView.uxml", "Assets/UI/ServerUnreachable/ServerUnreachableView.uxml" })
            {
                var x = File.ReadAllText(p);
                StringAssert.Contains("class=\"kit ", x);
                StringAssert.DoesNotContain("\"card ", x);
                StringAssert.DoesNotContain("btn--primary", x);
            }
        }

        [Test]
        public void 로그인_화면이_찾는_이름이_있다()
        {
            var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Login/LoginView.uxml").Instantiate();
            Assert.IsNotNull(root.Q<Button>("guest-login"));
            Assert.IsNotNull(root.Q<Button>("gpgs-login"));
            Assert.IsNotNull(root.Q<Button>("gamecenter-login"));
            Assert.IsNotNull(root.Q<Label>("login-error"));
        }

        [Test]
        public void 연결_실패_화면이_찾는_이름이_있다()
        {
            var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/ServerUnreachable/ServerUnreachableView.uxml").Instantiate();
            Assert.IsNotNull(root.Q<Label>("unreachable-message"));
            Assert.IsNotNull(root.Q<Button>("unreachable-retry"));
        }
    }
}
