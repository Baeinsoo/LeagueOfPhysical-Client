using System.Collections.Generic;
using LOP.UI;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    /// <summary>
    /// 에디터에서 UI 에셋이 다시 들어오면(재생 중 동적 폰트에 새 글자가 붙어 TextCore가 폰트 에셋을 다시 가져오는 경우)
    /// UIDocument가 화면을 새로 지으며 코드로 붙인 밴드를 떼어 낸다. 그 뒤에 연 창(결과판·[확인])이 안 보였다(12-04).
    /// 윈도우 매니저는 떨어진 밴드를 원래 순서로 다시 붙인다 — 안에 열려 있던 창은 그대로.
    /// </summary>
    public class WindowManagerBandsTests
    {
        private static List<VisualElement> Bands(VisualElement root, int count)
        {
            var bands = new List<VisualElement>();
            for (int i = 0; i < count; i++)
            {
                var band = new VisualElement { name = "band-" + i };
                root.Add(band);
                bands.Add(band);
            }
            return bands;
        }

        [Test]
        public void 화면을_새로_지어_밴드가_떨어지면_순서대로_다시_붙고_안의_창은_남는다()
        {
            var root = new VisualElement();
            var bands = Bands(root, 3);
            var openView = new VisualElement { name = "result-view" };
            bands[1].Add(openView);

            root.Clear();
            Assert.AreEqual(0, root.childCount, "양성 대조 - 새로 지으면 밴드가 다 떨어진다");

            WindowManager.AttachBands(root, bands);

            Assert.AreEqual(3, root.childCount);
            for (int i = 0; i < 3; i++) Assert.AreSame(bands[i], root[i], "z 순서 " + i);
            Assert.AreSame(bands[1], openView.parent, "열려 있던 창은 밴드 안에 그대로");
        }

        [Test]
        public void 새_뿌리가_생겨도_밴드를_옮겨_붙인다()
        {
            var oldRoot = new VisualElement();
            var bands = Bands(oldRoot, 2);
            var newRoot = new VisualElement();

            WindowManager.AttachBands(newRoot, bands);

            Assert.AreEqual(2, newRoot.childCount);
            Assert.AreEqual(0, oldRoot.childCount);
            Assert.AreEqual(1f, newRoot.style.flexGrow.value, "뿌리가 화면을 채운다");
        }

        [Test]
        public void 이미_붙어_있으면_그대로_둔다()
        {
            var root = new VisualElement();
            var bands = Bands(root, 2);
            var other = new VisualElement { name = "not-a-band" };
            root.Add(other);

            WindowManager.AttachBands(root, bands);

            Assert.AreEqual(3, root.childCount, "밴드가 두 번 붙지 않는다");
            Assert.AreSame(bands[0], root[0]);
            Assert.AreSame(bands[1], root[1]);
        }
    }
}
