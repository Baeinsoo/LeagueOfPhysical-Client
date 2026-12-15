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

        private static readonly string[] PoseNames = { "glide", "spread", "dive" };

        //  켜진 자세: 그 아이콘 묶음과 레일 구간만 켜지고 나머지는 꺼진다.
        private static void AssertLit(VisualElement root, string lit)
        {
            foreach (var n in PoseNames)
            {
                Assert.AreEqual(n == lit, root.Q("posture-pose-" + n).ClassListContains("posture-pose--on"), "아이콘 " + n);
                Assert.AreEqual(n == lit, root.Q("posture-zone-" + n).ClassListContains("posture-zone--on"), "구간 " + n);
            }
        }

        private static (SkydivePadView view, SkydivePadViewModel vm, VisualElement root, LOP.Stamina stamina, LOP.Posture posture) OpenWithDiver()
        {
            var registry = new GameFramework.World.EntityRegistry();
            var diver = new GameFramework.World.Entity("me");
            var stamina = new LOP.Stamina { Current = 50f };
            var posture = new LOP.Posture();
            diver.Add(stamina);
            diver.Add(posture);
            registry.Add(diver);
            var vm = new SkydivePadViewModel(null, null, new FakeContext { entityId = "me" }, registry,
                SkydiveCorrectionFixture.Config(), null, null, null, null, null);
            var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Uxml).Instantiate();
            var view = new SkydivePadView(vm);
            view.Initialize(root);
            view.OnOpen();
            return (view, vm, root, stamina, posture);
        }

        [Test]
        public void PostureTrack_VisibleAtIdle()
        {
            var (_, _, root) = Open();
            var track = root.Q("posture-track");
            Assert.AreNotEqual(Visibility.Hidden, track.style.visibility.value);
            Assert.IsFalse(track.ClassListContains("posture-track--active"));
            Assert.AreEqual(SkydivePose.Glide, root.Q<PostureGlyphElement>("posture-glyph-glide").Pose);
            Assert.AreEqual(SkydivePose.Spread, root.Q<PostureGlyphElement>("posture-glyph-spread").Pose);
            Assert.AreEqual(SkydivePose.Dive, root.Q<PostureGlyphElement>("posture-glyph-dive").Pose);
            Assert.AreEqual(2, root.Query(className: "posture-tick").ToList().Count, "문턱 눈금 둘");
            AssertLit(root, "spread");
            Assert.IsFalse(root.Q("posture-pose-glide").ClassListContains("posture-pose--locked"));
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

        //  누른 자리가 레일 가운데(중립)여야 한다 — 아이콘 줄은 그 위에 뜬다.
        [Test]
        public void 누른_자리에_레일_가운데가_온다()
        {
            var (view, _, root) = Open();
            var track = root.Q("posture-track");
            view.PressSlider(new Vector2(500f, 300f));
            Assert.AreEqual(500f - SkydivePadView.TrackWidth * 0.5f, track.style.left.value.value, 0.01f);
            Assert.AreEqual(300f - SkydivePadView.RailCenterY, track.style.top.value.value, 0.01f);
        }

        //  가운데 자세 이름은 "낙하" — 느림(패러세일)·보통(낙하)·빠름(다이브)으로 읽힌다.
        [Test]
        public void 자세_이름은_패러세일_낙하_다이브다()
        {
            var (_, _, root, _, _) = OpenWithDiver();
            Assert.AreEqual("패러세일", root.Q<Label>("posture-name-glide").text);
            Assert.AreEqual("낙하", root.Q<Label>("posture-name-spread").text);
            Assert.AreEqual("다이브", root.Q<Label>("posture-name-dive").text);
        }

        //  다이브·낙하는 민 쪽으로, 패러세일은 시뮬이 실제로 폈을 때만 켜진다.
        [Test]
        public void 민_쪽의_자세가_켜지고_패러세일은_실제로_폈을_때만()
        {
            var (view, vm, root, _, posture) = OpenWithDiver();
            view.PressSlider(new Vector2(100f, 100f));

            view.MoveSlider(-0.3f);
            AssertLit(root, "spread");
            view.MoveSlider(-0.9f);
            AssertLit(root, "spread");   // 아직 안 폈다 — 발판 위, 기절 중, 한 틱 전
            posture.Gliding = true;
            vm.Refresh(0.1f);
            AssertLit(root, "glide");
            view.MoveSlider(0.5f);
            posture.Gliding = false;
            vm.Refresh(0.1f);
            AssertLit(root, "dive");

            view.ReleaseSlider();
            AssertLit(root, "spread");
        }

        //  탈진: 손잡이는 민 자리 그대로, 켜지는 것은 실제 자세(낙하). 패러세일엔 자물쇠.
        [Test]
        public void 탈진이면_왼쪽으로_밀어도_낙하가_켜지고_패러세일이_잠긴다()
        {
            var (view, vm, root, stamina, posture) = OpenWithDiver();
            var handle = root.Q("posture-handle");
            var glide = root.Q("posture-pose-glide");
            view.PressSlider(new Vector2(100f, 100f));
            view.MoveSlider(-0.9f);
            posture.Gliding = true;
            vm.Refresh(0.1f);
            AssertLit(root, "glide");   // 양성 대조 — 탈진 전에는 패러세일이 켜진다

            stamina.Exhausted = true;
            posture.Gliding = false;    // 시뮬이 접는다
            vm.Refresh(0.1f);
            AssertLit(root, "spread");
            Assert.IsTrue(glide.ClassListContains("posture-pose--locked"));
            float rail = root.Q("posture-rail").contentRect.width * 0.5f;
            Assert.AreEqual(rail - 0.9f * SkydivePadView.HandleTravel, handle.style.left.value.value, 0.01f, "손잡이는 민 자리");

            stamina.Exhausted = false;
            vm.Refresh(0.1f);
            Assert.IsFalse(glide.ClassListContains("posture-pose--locked"));
        }

        //  시뮬은 잔고 0이면 탈진 표시와 무관하게 못 편다(TryStartGlide) — 자물쇠도 같이 보여야 한다.
        [Test]
        public void 잔고가_0이면_탈진이_아니어도_자물쇠()
        {
            var (_, vm, root, stamina, _) = OpenWithDiver();
            stamina.Current = 0f;
            vm.Refresh(0.1f);
            Assert.IsTrue(root.Q("posture-pose-glide").ClassListContains("posture-pose--locked"));
            stamina.Current = 30f;
            vm.Refresh(0.1f);
            Assert.IsFalse(root.Q("posture-pose-glide").ClassListContains("posture-pose--locked"));
        }

        [Test]
        public void 탈진은_밀지_않아도_자물쇠를_보인다()
        {
            var (_, vm, root, stamina, _) = OpenWithDiver();
            stamina.Exhausted = true;
            vm.Refresh(0.1f);
            Assert.IsTrue(root.Q("posture-pose-glide").ClassListContains("posture-pose--locked"));
            AssertLit(root, "spread");
        }

        //  문턱 눈금과 구간 경계는 손잡이가 자세를 바꾸는 자리(±0.45 × 이동 거리)와 같아야 한다.
        [Test]
        public void 눈금과_구간_경계가_자세가_바뀌는_자리에_있다()
        {
            var (_, _, root) = Open();
            float mid = SkydivePadView.TrackWidth * 0.5f;
            float step = PostureGlyphRules.Threshold * SkydivePadView.HandleTravel;
            Assert.AreEqual(mid - step, SkydivePadView.TickCenter(root.Q("posture-tick-glide")), 0.01f);
            Assert.AreEqual(mid + step, SkydivePadView.TickCenter(root.Q("posture-tick-dive")), 0.01f);
            Assert.AreEqual(mid - step, root.Q("posture-zone-glide").style.width.value.value, 0.01f);
            Assert.AreEqual(mid - step, root.Q("posture-zone-spread").style.left.value.value, 0.01f);
            Assert.AreEqual(2f * step, root.Q("posture-zone-spread").style.width.value.value, 0.01f);
            Assert.AreEqual(mid - step, root.Q("posture-zone-dive").style.width.value.value, 0.01f);
        }

        [Test]
        public void 자세_그림은_터치를_막지_않는다()
        {
            var (_, _, root) = Open();
            var track = root.Q("posture-track");
            Assert.AreEqual(PickingMode.Ignore, track.pickingMode);
            foreach (var e in track.Query<VisualElement>().ToList())
            {
                Assert.AreEqual(PickingMode.Ignore, e.pickingMode, e.name);
            }
        }

        [TestCase(-0.9f, true, SkydivePose.Glide)]
        [TestCase(-0.9f, false, SkydivePose.Spread)]
        [TestCase(-0.3f, false, SkydivePose.Spread)]
        [TestCase(0.9f, false, SkydivePose.Dive)]
        [TestCase(0f, true, SkydivePose.Glide)]
        [TestCase(0f, false, SkydivePose.Spread)]
        public void 패러세일은_시뮬이_폈을_때만_켜진다(float slider, bool gliding, SkydivePose expected)
        {
            Assert.AreEqual(expected, PostureGlyphRules.ActivePose(slider, gliding));
        }

        //  크기는 뷰 상수 하나에서 온다 — USS와 상수가 어긋날 자리를 없앤다.
        [Test]
        public void 조작판_크기는_뷰_상수에서_온다()
        {
            var (_, _, root) = Open();
            var track = root.Q("posture-track");
            var rail = root.Q("posture-rail");
            var handle = root.Q("posture-handle");
            Assert.AreEqual(SkydivePadView.TrackWidth, track.style.width.value.value);
            Assert.AreEqual(SkydivePadView.TrackWidth, rail.style.width.value.value);
            Assert.AreEqual(SkydivePadView.RailCenterY, rail.style.top.value.value + rail.style.height.value.value * 0.5f, 0.01f);
            Assert.AreEqual(SkydivePadView.HandleSize, handle.style.width.value.value);
            Assert.AreEqual(SkydivePadView.HandleSize, handle.style.height.value.value);
            Assert.AreEqual(rail.style.height.value.value * 0.5f - SkydivePadView.HandleSize * 0.5f, handle.style.top.value.value, 0.01f, "손잡이가 레일 높이 가운데");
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

        //  이동 스틱은 넉백 표준을 따른다: 손을 안 대도 왼쪽 아래에 흐리게 보이고, 가운데 원은 손잡이를 밀어야 드러난다.
        [Test]
        public void 이동_스틱은_가만히_있을_때도_흐리게_보인다()
        {
            var (_, _, root) = Open();
            var bg = root.Q("joystick-bg");
            Assert.AreNotEqual(Visibility.Hidden, bg.style.visibility.value);
            Assert.AreEqual(MoveStickLook.RestingOpacity, bg.style.opacity.value, 0.001f);
        }

        [Test]
        public void 이동_스틱을_누르면_또렷하고_떼면_다시_흐려진다()
        {
            var (view, _, root) = Open();
            var bg = root.Q("joystick-bg");
            view.PressStick(1, new Vector2(200f, 300f));
            Assert.AreEqual(1f, bg.style.opacity.value, 0.001f);
            view.ReleaseStick(1);
            Assert.AreEqual(MoveStickLook.RestingOpacity, bg.style.opacity.value, 0.001f);
        }

        [Test]
        public void 이동_스틱_가운데_원은_손잡이를_밀어야_드러난다()
        {
            var (view, _, root) = Open();
            var dot = root.Q("joystick-center-dot");
            Assert.IsNotNull(dot);
            view.PressStick(1, new Vector2(200f, 300f));
            Assert.AreEqual(0f, dot.style.opacity.value, 0.001f, "누르기만 했을 때");
            view.MoveStick(1, new Vector2(200f + SkydivePadView.StickRadius, 300f));
            Assert.AreEqual(1f, dot.style.opacity.value, 0.001f, "끝까지 밀었을 때");
        }

        [Test]
        public void 두번째_손가락은_이동_스틱을_빼앗지_않는다()
        {
            var (view, _, root) = Open();
            var bg = root.Q("joystick-bg");
            view.PressStick(1, new Vector2(200f, 300f));
            float left = bg.style.left.value.value;
            view.PressStick(2, new Vector2(400f, 100f));
            Assert.AreEqual(left, bg.style.left.value.value, 0.001f);
            view.MoveStick(2, new Vector2(500f, 100f));
            Assert.AreEqual(left, bg.style.left.value.value, 0.001f);
        }

        //  PC에서 창 밖에서 마우스를 떼면 뗌 신호가 안 온다 — 같은 포인터가 다시 누르면 새 자리에서 잡혀야 한다.
        [Test]
        public void 뗌을_놓친_같은_포인터가_다시_누르면_새_자리에서_잡힌다()
        {
            var (view, _, root) = Open();
            var bg = root.Q("joystick-bg");
            view.PressStick(0, new Vector2(200f, 300f));
            float first = bg.style.left.value.value;
            Assert.IsTrue(view.PressStick(0, new Vector2(400f, 300f)));
            Assert.AreEqual(first + 200f, bg.style.left.value.value, 0.001f);
        }

        //  쉬는 자리는 화면 비율(넉백과 같은 곳)이고, 스틱 영역이 화면 위에서 떨어져 있으면 그만큼 빼서 영역 좌표로 바꾼다.
        [Test]
        public void 이동_스틱이_쉬는_자리는_넉백과_같은_화면_자리다()
        {
            Vector2 inArea = SkydivePadView.StickRestInArea(new Vector2(1920f, 1080f), new Vector2(0f, 324f));
            Assert.AreEqual(1920f * 0.14f, inArea.x, 0.01f);
            Assert.AreEqual(1080f * 0.77f - 324f, inArea.y, 0.01f);
        }

        [Test]
        public void Radii_MatchKnockbackScale()
        {
            var (_, _, root) = Open();
            Assert.AreEqual(147f, SkydivePadView.StickRadius);
            Assert.AreEqual(200f, SkydivePadView.SliderRadius);
        }

        //  끝까지 밀어도 손잡이가 레일 밖으로 안 나간다.
        [Test]
        public void 끝까지_밀어도_손잡이가_레일_안이다()
        {
            Assert.AreEqual(SkydivePadView.TrackWidth * 0.5f - SkydivePadView.HandleSize * 0.5f, SkydivePadView.HandleTravel);
        }

        [Test]
        public void SliderFullRight_PlacesHandleAtTrackRightEnd()
        {
            var (view, _, root) = Open();
            var handle = root.Q("posture-handle");
            view.PressSlider(new Vector2(500f, 300f));
            view.MoveSlider(1f);
            // 패널 밖이라 크기는 0으로 본다 — 중심이 트랙 중심에서 손잡이 이동 거리만큼 오른쪽이다.
            float expectedLeft = root.Q("posture-rail").contentRect.width * 0.5f + SkydivePadView.HandleTravel;
            Assert.AreEqual(expectedLeft, handle.style.left.value.value, 0.01f);
        }

        [Test]
        public void Refresh_WhileDowned_HidesRing()
        {
            var registry = new GameFramework.World.EntityRegistry();
            var ctx = new FakeContext { entityId = "me" };
            var diver = new GameFramework.World.Entity("me");
            diver.Add(new LOP.Posture { Gliding = true });
            registry.Add(diver);
            var vm = new SkydivePadViewModel(null, null, ctx, registry, default, null, null, null, null, null);
            vm.Refresh(0.1f);
            Assert.IsTrue(vm.RingVisible);

            diver.Add(new LOP.SkydiveDowned());
            vm.Refresh(0.1f);

            Assert.IsFalse(vm.RingVisible);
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

        //  고리의 탈진 색은 시뮬의 스태미나 탈진을 그대로 따른다(화면이 짐작하지 않는다).
        [Test]
        public void 고리_탈진은_스태미나의_탈진을_따른다()
        {
            var registry = new GameFramework.World.EntityRegistry();
            var ctx = new FakeContext { entityId = "me" };
            var diver = new GameFramework.World.Entity("me");
            var stamina = new LOP.Stamina { Current = 50f, Exhausted = true };
            diver.Add(stamina);
            diver.Add(new LOP.Posture());
            registry.Add(diver);
            var vm = new SkydivePadViewModel(null, null, ctx, registry, SkydiveCorrectionFixture.Config(), null, null, null, null, null);

            vm.Refresh(0.1f);
            Assert.IsTrue(vm.RingExhausted, "반 찼어도 탈진이면 빨강");
            stamina.Exhausted = false;
            vm.Refresh(0.1f);
            Assert.IsFalse(vm.RingExhausted);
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
