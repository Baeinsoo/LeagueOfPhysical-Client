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
            Assert.IsNotNull(root.Q("posture-glide-zone"));
            Assert.IsNotNull(root.Q("posture-dive-zone"));
            Assert.AreEqual(SkydivePose.Glide, root.Q<PostureGlyphElement>("posture-end-glide").Pose);
            Assert.AreEqual(SkydivePose.Dive, root.Q<PostureGlyphElement>("posture-end-dive").Pose);
            Assert.AreEqual(SkydivePose.Spread, root.Q<PostureGlyphElement>("posture-handle-glyph").Pose, "쉴 때는 대자");
            Assert.IsNull(root.Q("posture-icon-row"), "위쪽 아이콘 줄은 없앴다");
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

        //  손잡이가 지금 자세를 보여 준다 — 그림과 테두리 색(클래스)이 같이 바뀐다.
        [Test]
        public void 손잡이가_밀린_쪽의_자세를_보여_주고_떼면_대자로()
        {
            var (view, _, root) = Open();
            var handle = root.Q("posture-handle");
            var glyph = root.Q<PostureGlyphElement>("posture-handle-glyph");
            view.PressSlider(new Vector2(100f, 100f));

            view.MoveSlider(-0.3f);
            Assert.AreEqual(SkydivePose.Spread, glyph.Pose);
            view.MoveSlider(-0.5f);
            Assert.AreEqual(SkydivePose.Glide, glyph.Pose);
            Assert.IsTrue(handle.ClassListContains("posture-handle--glide"));
            view.MoveSlider(0.5f);
            Assert.AreEqual(SkydivePose.Dive, glyph.Pose);
            Assert.IsTrue(handle.ClassListContains("posture-handle--dive"));
            Assert.IsFalse(handle.ClassListContains("posture-handle--glide"));

            view.ReleaseSlider();
            Assert.AreEqual(SkydivePose.Spread, glyph.Pose);
            Assert.IsFalse(handle.ClassListContains("posture-handle--dive"));
        }

        [Test]
        public void 자세_그림은_터치를_막지_않는다()
        {
            var (_, _, root) = Open();
            foreach (var name in new[] { "posture-end-glide", "posture-end-dive", "posture-handle-glyph" })
            {
                Assert.AreEqual(PickingMode.Ignore, root.Q(name).pickingMode, name);
            }
        }

        [TestCase(-1f, SkydivePose.Glide)]
        [TestCase(-0.45f, SkydivePose.Glide)]
        [TestCase(-0.44f, SkydivePose.Spread)]
        [TestCase(0f, SkydivePose.Spread)]
        [TestCase(0.44f, SkydivePose.Spread)]
        [TestCase(0.45f, SkydivePose.Dive)]
        [TestCase(1f, SkydivePose.Dive)]
        public void 슬라이더_값으로_보일_자세를_정한다(float slider, SkydivePose expected)
        {
            Assert.AreEqual(expected, PostureGlyphRules.PoseOf(slider));
        }

        [Test]
        public void Radii_MatchKnockbackScale()
        {
            var (_, _, root) = Open();
            Assert.AreEqual(147f, SkydivePadView.StickRadius);
            Assert.AreEqual(200f, SkydivePadView.SliderRadius);
        }

        //  끝까지 밀어도 손잡이(80)가 트랙(400) 밖으로 안 나가고, 중심이 끝 그림 중심(40/360)에 온다.
        [Test]
        public void 끝까지_밀어도_손잡이가_트랙_안이고_끝_그림_위에_온다()
        {
            Assert.AreEqual(400f * 0.5f - 80f * 0.5f, SkydivePadView.HandleTravel);
        }

        [Test]
        public void SliderFullRight_PlacesHandleAtTrackRightEnd()
        {
            var (view, _, root) = Open();
            var handle = root.Q("posture-handle");
            view.PressSlider(new Vector2(500f, 300f));
            view.MoveSlider(1f);
            // 패널 밖이라 크기는 0으로 본다 — 중심이 트랙 중심에서 손잡이 이동 거리만큼 오른쪽이다.
            float expectedLeft = root.Q("posture-track").contentRect.width * 0.5f + SkydivePadView.HandleTravel;
            Assert.AreEqual(expectedLeft, handle.style.left.value.value, 0.01f);
        }

        [Test]
        public void Refresh_WithoutEntity_ClearsRing()
        {
            var registry = new GameFramework.World.EntityRegistry();
            var ctx = new FakeContext { entityId = "me" };
            var diver = new GameFramework.World.Entity("me");
            diver.Add(new LOP.Posture { Gliding = true });
            registry.Add(diver);
            var vm = new SkydivePadViewModel(null, null, ctx, registry, default, null, null, null, null, null);

            vm.Refresh(0.1f);
            Assert.IsTrue(vm.RingVisible);

            registry.Remove("me");
            vm.Refresh(0.1f);
            Assert.IsFalse(vm.RingVisible);
            Assert.IsFalse(vm.RingWarning);
        }

        //  바닥나면 탈진이 켜지고, 25%를 넘어도 다 찰 때까지 유지된다(뷰모델 배선).
        [Test]
        public void 바닥나면_다_찰_때까지_탈진()
        {
            var registry = new GameFramework.World.EntityRegistry();
            var ctx = new FakeContext { entityId = "me" };
            var diver = new GameFramework.World.Entity("me");
            var stamina = new LOP.Stamina { Current = 0f };
            diver.Add(stamina);
            diver.Add(new LOP.Posture());
            registry.Add(diver);
            var vm = new SkydivePadViewModel(null, null, ctx, registry, SkydiveCorrectionFixture.Config(), null, null, null, null, null);

            vm.Refresh(0.1f);
            Assert.IsTrue(vm.RingExhausted);
            stamina.Current = 30f;
            vm.Refresh(0.1f);
            stamina.Current = 50f;
            vm.Refresh(0.1f);
            Assert.IsTrue(vm.RingExhausted, "조금씩 반 찼어도 탈진");
            Assert.IsFalse(vm.RingWarning);
            stamina.Current = 80f;
            vm.Refresh(0.1f);
            Assert.IsTrue(vm.RingExhausted);
            stamina.Current = 100f;
            vm.Refresh(0.1f);
            Assert.IsFalse(vm.RingExhausted, "다 차면 풀린다");

            stamina.Current = 0f;
            vm.Refresh(0.1f);
            Assert.IsTrue(vm.RingExhausted);
            stamina.Current = 92f;
            vm.Refresh(0.1f);
            Assert.IsFalse(vm.RingExhausted, "되살아나기처럼 한 번에 찼으면 100%를 못 봤어도 풀린다");
        }

        private class FakeContext : IPlayerContext
        {
            public GameFramework.ISession session { get; set; }
            public string entityId { get; set; }
            public LOPActor actor { get; set; }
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
            Assert.AreEqual(1f, band.InlineOpacity());
            view.Advance(1.5f);
            Assert.AreEqual(0f, band.InlineOpacity());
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
        public static float InlineOpacity(this VisualElement e) => e.style.opacity.value;
    }
}
