using LOP.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    /// <summary>
    /// 아이폰의 둥근 모서리·다이내믹 아일랜드에 UI가 잘리지 않게, 윈도우 매니저가 화면을 안전 영역만큼 안으로 들인다(12-13).
    /// 안전 영역은 화면 픽셀(왼쪽 아래 원점)이고 패널은 자기 단위(왼쪽 위 원점)라 옮겨서 쓴다.
    /// </summary>
    public class SafeAreaTests
    {
        //  아이폰 17 Pro 가로: 2622×1206 픽셀, 왼쪽(아일랜드)·오른쪽 186, 아래 63(홈 막대).
        private static readonly Vector2Int IPhone = new Vector2Int(2622, 1206);
        private static readonly Rect IPhoneSafe = new Rect(186, 63, 2622 - 372, 1206 - 63);

        [Test]
        public void 안전_영역이_화면_전체면_들이지_않는다()
        {
            var insets = SafeArea.Insets(new Rect(0, 0, 1920, 1080), new Vector2Int(1920, 1080), new Vector2(1920, 1080));
            Assert.AreEqual(Vector4.zero, insets);
        }

        [Test]
        public void 픽셀_안전_영역을_패널_단위로_옮기고_아래_원점을_위_원점으로_바꾼다()
        {
            //  패널이 화면의 절반 크기(배율 0.5)라고 하자.
            var panel = new Vector2(IPhone.x * 0.5f, IPhone.y * 0.5f);
            var insets = SafeArea.Insets(IPhoneSafe, IPhone, panel);

            Assert.AreEqual(93f, insets.x, 0.01f, "왼쪽");
            Assert.AreEqual(0f, insets.y, 0.01f, "위 — 안전 영역 위가 화면 위에 붙어 있다");
            Assert.AreEqual(93f, insets.z, 0.01f, "오른쪽");
            Assert.AreEqual(31.5f, insets.w, 0.01f, "아래 — 픽셀 원점이 아래라서 y=63이 아래 여백이다");
        }

        [Test]
        public void 화면_크기를_모르면_들이지_않는다()
        {
            Assert.AreEqual(Vector4.zero, SafeArea.Insets(IPhoneSafe, Vector2Int.zero, new Vector2(100, 100)));
        }

        [Test]
        public void 화면을_들이면_네_변이_여백만큼_떨어진다()
        {
            var root = new VisualElement();
            SafeArea.Apply(root, new Vector4(10, 20, 30, 40));

            Assert.AreEqual(10f, root.style.left.value.value);
            Assert.AreEqual(20f, root.style.top.value.value);
            Assert.AreEqual(30f, root.style.right.value.value);
            Assert.AreEqual(40f, root.style.bottom.value.value);
        }

        private sealed class HudView : UIView { public override UILayer Layer => UILayer.Window; }

        [Test]
        public void 경기_HUD는_들이고_배경을_끝까지_칠하는_화면은_그대로_둔다()
        {
            Assert.IsFalse(new HudView().FullBleed, "기본 — 들인다");
            Assert.IsTrue(new TitleView(null).FullBleed);
            Assert.IsTrue(new GameLoadingView(null, null, null).FullBleed);
            Assert.IsTrue(new ArcheryPadView(null).FullBleed, "활쏘기 조작판은 안전 영역을 스스로 계산한다 — 두 번 들이지 않는다");
        }
    }
}
