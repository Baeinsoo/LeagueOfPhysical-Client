using System.IO;
using LOP.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    /// <summary>
    /// 설정 셸 첫 두 항목(spec §3 "흔들림 끄기", §2 "상대 이름 보기"). 값은 기기에 남고, 화면은 지금 값이 눌린 모양을 보인다.
    /// </summary>
    public class SettingsViewTests
    {
        private const string Uxml = "Assets/UI/Shell/SettingsView.uxml";
        private const string Uss = "Assets/UI/Shell/SettingsView.uss";
        private static bool IsSelected(VisualElement option)
        {
            bool second = option.parent.ClassListContains("kit-switch--second");
            return option.ClassListContains(second ? "kit-switch__second" : "kit-switch__first");
        }

        private static readonly string[] Keys = { FlappyDisplayPrefs.ShakeOffKey, FlappyDisplayPrefs.ShowOpponentNamesKey, BrickWallStageLighting.HighFxKey, MoveStickPrefs.LockedKey };
        private readonly bool[] had = new bool[4];
        private readonly int[] saved = new int[4];
        private SettingsView view;

        [SetUp]
        public void SetUp()
        {
            for (int i = 0; i < Keys.Length; i++)
            {
                had[i] = PlayerPrefs.HasKey(Keys[i]);
                saved[i] = PlayerPrefs.GetInt(Keys[i], 0);
                PlayerPrefs.DeleteKey(Keys[i]);
            }
        }

        [TearDown]
        public void TearDown()
        {
            view?.Dispose();
            for (int i = 0; i < Keys.Length; i++)
            {
                if (had[i]) { PlayerPrefs.SetInt(Keys[i], saved[i]); }
                else { PlayerPrefs.DeleteKey(Keys[i]); }
            }
        }

        private VisualElement Open()
        {
            view = new SettingsView();
            var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Uxml).Instantiate();
            view.Initialize(root);
            view.OnOpen();
            return root;
        }

        [Test]
        public void 이동_조이스틱은_기본_따라오기이고_고정을_고르면_저장된다()
        {
            var root = Open();
            Assert.IsTrue(IsSelected(root.Q("settings-stick-follow")), "기본 따라오기");
            Assert.IsFalse(IsSelected(root.Q("settings-stick-locked")));

            view.SetMoveStickLocked(true);

            Assert.IsTrue(MoveStickPrefs.Locked);
            Assert.IsTrue(IsSelected(root.Q("settings-stick-locked")));
            Assert.IsFalse(IsSelected(root.Q("settings-stick-follow")));
        }

        [Test]
        public void 흔들림은_기본으로_켜져_있다()
        {
            Assert.IsFalse(FlappyDisplayPrefs.ShakeOff);
        }

        [Test]
        public void 셸_틀과_두_항목이_있다()
        {
            string x = File.ReadAllText(Uxml);
            ShellFrameTests.AssertShellFrame(x);
            foreach (var n in new[] { "settings-shake-row", "settings-shake-on", "settings-shake-off", "settings-names-row", "settings-names-hide", "settings-names-show", "settings-fx-row", "settings-fx-on", "settings-fx-off", "settings-stick-row", "settings-stick-follow", "settings-stick-locked" })
            {
                StringAssert.Contains($"name=\"{n}\"", x);
            }
            StringAssert.Contains("kit-switch", x);
        }

        [Test]
        public void 처음_열면_기본값이_눌려_있다()
        {
            var root = Open();

            Assert.IsTrue(IsSelected(root.Q("settings-shake-on")), "흔들림 켜기");
            Assert.IsFalse(IsSelected(root.Q("settings-shake-off")));
            Assert.IsTrue(IsSelected(root.Q("settings-names-hide")), "상대 이름 숨기기");
            Assert.IsFalse(IsSelected(root.Q("settings-names-show")));
        }

        [Test]
        public void 흔들림_끄기를_고르면_저장되고_눌림이_옮겨간다()
        {
            var root = Open();

            view.SetShakeOff(true);

            Assert.IsTrue(FlappyDisplayPrefs.ShakeOff);
            Assert.IsTrue(IsSelected(root.Q("settings-shake-off")));
            Assert.IsFalse(IsSelected(root.Q("settings-shake-on")));
        }

        [Test]
        public void 상대_이름_보기를_고르면_저장된다()
        {
            var root = Open();

            view.SetShowOpponentNames(true);

            Assert.IsTrue(FlappyDisplayPrefs.ShowOpponentNames);
            Assert.IsTrue(IsSelected(root.Q("settings-names-show")));
            Assert.IsFalse(IsSelected(root.Q("settings-names-hide")));
        }

        [Test]
        public void 연출_효과_버튼을_누르면_HighFx가_바뀌고_눌림이_옮겨간다()
        {
            var root = Open();
            Assert.IsTrue(BrickWallStageLighting.HighFx, "기본 켜짐");
            Assert.IsTrue(IsSelected(root.Q("settings-fx-on")));

            view.SetHighFx(false);

            Assert.IsFalse(BrickWallStageLighting.HighFx);
            Assert.IsTrue(IsSelected(root.Q("settings-fx-off")));
            Assert.IsFalse(IsSelected(root.Q("settings-fx-on")));

            view.SetHighFx(true);
            Assert.IsTrue(BrickWallStageLighting.HighFx);
        }

        [Test]
        public void 창_목록은_설정_화면을_쓴다()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<UIViewCatalog>("Assets/UI/UIViewCatalog.asset");
            Assert.IsTrue(catalog.TryGet(nameof(SettingsView), out var entry));
            Assert.AreEqual(Uxml, AssetDatabase.GetAssetPath(entry.uxml));
            Assert.AreEqual(Uss, AssetDatabase.GetAssetPath(entry.uss));
        }
    }
}
