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

        [Test]
        public void 화면_뿌리는_그대로_두고_safe_area_틀만_들인다()
        {
            //  뿌리를 들이면 3D 자리에 얹는 UI(스태미나 고리 등)의 좌표가 어긋나고 가장자리 띠에서 터치를 못 받는다(PR #132 리뷰).
            var root = new VisualElement();
            var glow = new VisualElement();
            var safe = new VisualElement();
            safe.AddToClassList(SafeArea.ClassName);
            root.Add(glow);
            root.Add(safe);

            int count = SafeArea.ApplyTo(root, new Vector4(10, 20, 30, 40));

            Assert.AreEqual(1, count, "양성 대조 — 틀을 찾았다");
            Assert.AreEqual(10f, safe.style.left.value.value);
            Assert.AreEqual(40f, safe.style.bottom.value.value);
            Assert.AreEqual(StyleKeyword.Null, root.style.left.keyword, "뿌리는 건드리지 않는다");
            Assert.AreEqual(StyleKeyword.Null, glow.style.left.keyword, "화면 끝까지 덮는 빛도 그대로");
        }

        [Test]
        public void 넉백_HUD의_모서리_글과_칸은_safe_area_틀_안에_있다()
        {
            var uxml = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/KnockbackHud/KnockbackHud.uxml");
            var root = uxml.Instantiate();
            var safe = root.Q(className: SafeArea.ClassName);

            Assert.IsNotNull(safe);
            foreach (var name in new[] { "top-panel", "danger-plate", "damage-text", "item-slots" })
            {
                Assert.IsNotNull(safe.Q(name), name + "는 안전 영역 안");
            }
            Assert.IsNull(safe.Q("vig"), "가장자리 빛은 화면 끝까지");
            Assert.IsNull(safe.Q("offscreen-layer"), "화면 밖 표시는 화면 좌표로 놓는다");
        }

        [Test]
        public void 넉백_HUD의_화면_밖_상대_화살표는_아이템_칸_위에_그린다()
        {
            var uxml = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/KnockbackHud/KnockbackHud.uxml");
            var hud = uxml.Instantiate().Q("hud-root");
            int arrows = hud.IndexOf(hud.Q("offscreen-layer"));
            int safe = hud.IndexOf(hud.Q(className: SafeArea.ClassName));
            Assert.GreaterOrEqual(arrows, 0);
            Assert.GreaterOrEqual(safe, 0);
            // 오른쪽 위 아이템 칸이 커져 위쪽·오른쪽 가장자리 화살표를 덮는다 — 다가오는 상대가 칸 밑에 묻히면 안 된다.
            Assert.Greater(arrows, safe, "나중 형제가 위에 그려진다");
        }
    }
}
