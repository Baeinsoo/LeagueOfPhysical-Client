using LOP.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    /// <summary>조작판 화면: 슬라이더가 늘 보이고, 옛 상태줄이 없고, 알림이 교체된다. 패널 없이 트리만 연다.</summary>
    public class SkydivePadViewTests
    {
        private const string Uxml = "Assets/UI/SkydivePad/SkydivePad.uxml";

        private static (SkydivePadView view, SkydivePadViewModel vm, VisualElement root) Open()
        {
            var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Uxml).Instantiate();
            var vm = new SkydivePadViewModel(null, null, null, null, default, null, null, null, null, null);
            var view = new SkydivePadView(vm);
            view.Initialize(root);
            view.OnOpen();
            return (view, vm, root);
        }

        [Test]
        public void PostureTrack_VisibleAtIdle()
        {
            var (_, _, root) = Open();
            var track = root.Q("posture-track");
            Assert.AreNotEqual(Visibility.Hidden, track.style.visibility.value);
            Assert.IsFalse(track.ClassListContains("posture-track--active"));
            Assert.IsNotNull(root.Q("posture-icon-glide"));
            Assert.IsNotNull(root.Q("posture-icon-spread"));
            Assert.IsNotNull(root.Q("posture-icon-dive"));
            Assert.IsNotNull(root.Q("posture-glide-zone"));
        }

        [Test]
        public void PostureTrack_ReturnsHome_OnRelease()
        {
            var (view, _, root) = Open();
            var track = root.Q("posture-track");

            view.PressSlider(new Vector2(40f, 50f));
            Assert.IsTrue(track.ClassListContains("posture-track--active"));
            Assert.AreEqual(StyleKeyword.Undefined, track.style.left.keyword);

            view.ReleaseSlider();
            Assert.IsFalse(track.ClassListContains("posture-track--active"));
            Assert.AreEqual(StyleKeyword.Null, track.style.left.keyword);
            Assert.AreEqual(StyleKeyword.Null, track.style.top.keyword);
        }

        [Test]
        public void GlideIcon_On_WhenPastThreshold()
        {
            var (view, _, root) = Open();
            var icon = root.Q("posture-icon-glide");
            view.PressSlider(new Vector2(100f, 100f));
            view.MoveSlider(-0.3f);
            Assert.IsFalse(icon.ClassListContains("posture-icon-glide--on"));
            view.MoveSlider(-0.5f);
            Assert.IsTrue(icon.ClassListContains("posture-icon-glide--on"));
            view.ReleaseSlider();
            Assert.IsFalse(icon.ClassListContains("posture-icon-glide--on"));
        }

        [Test]
        public void NoStatusLabel()
        {
            var (_, _, root) = Open();
            Assert.IsNull(root.Q("status"));
            Assert.IsNull(root.Q("status-label"));
            Assert.IsNull(root.Q("stamina-track"));
            Assert.IsNull(root.Q("stamina-fill"));
        }

        [Test]
        public void Notice_Replaces_Previous()
        {
            var (view, vm, root) = Open();
            var band = root.Q<Label>("notice-band");
            Assert.AreEqual(PickingMode.Ignore, band.pickingMode);

            vm.Notify(new SkydiveNotice(SkydiveNoticeKind.Saved, "A"));
            view.Advance(1.5f);
            vm.Notify(new SkydiveNotice(SkydiveNoticeKind.CatchNear, "B"));
            Assert.AreEqual("B", band.text);

            view.Advance(1.0f);   // A였다면 지났을 시각 — B는 아직 보인다
            Assert.AreEqual(1f, band.resolvedStyleOrInline());
            view.Advance(1.5f);
            Assert.AreEqual(0f, band.resolvedStyleOrInline());
        }

        [Test]
        public void Flash_OnRespawn_IgnoresPicking()
        {
            var (view, vm, root) = Open();
            var flash = root.Q("respawn-flash");
            Assert.AreEqual(PickingMode.Ignore, flash.pickingMode);
            vm.NotifyRespawn(SkydiveRespawnCause.Laser);
            Assert.Greater(flash.style.opacity.value, 0.5f);
            view.Advance(0.4f);
            Assert.AreEqual(0f, flash.style.opacity.value);
        }
    }

    internal static class OpacityExt
    {
        public static float resolvedStyleOrInline(this VisualElement e) => e.style.opacity.value;
    }
}
