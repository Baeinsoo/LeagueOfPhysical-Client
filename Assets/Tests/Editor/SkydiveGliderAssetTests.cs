using NUnit.Framework;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>캐노피 아트 프리팹 — 뿌리 원점이 손잡이 가운데, 캐노피는 그 위에 정해진 크기로.</summary>
    public class SkydiveGliderAssetTests
    {
        private static GameObject Prefab() => AssetDatabase.LoadAssetAtPath<GameObject>(SkydiveGliderLook.Address);

        [Test]
        public void 주소에_프리팹이_있다()
        {
            Assert.IsNotNull(Prefab());
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            var entry = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(SkydiveGliderLook.Address));
            Assert.IsNotNull(entry, "어드레서블 등록");
            Assert.AreEqual(SkydiveGliderLook.Address, entry.address);
        }

        [Test]
        public void 스크립트가_없다()
        {
            Assert.AreEqual(0, Prefab().GetComponentsInChildren<MonoBehaviour>(true).Length);
        }

        [Test]
        public void 캐노피_크기와_높이()
        {
            var go = Object.Instantiate(Prefab());
            try
            {
                var renderers = go.GetComponentsInChildren<Renderer>();
                Assert.Greater(renderers.Length, 0);
                var b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                Assert.AreEqual(SkydiveGliderLook.CanopySpan, b.size.x, SkydiveGliderLook.CanopySpan * 0.1f, "가로 폭");
                Assert.AreEqual(SkydiveGliderLook.CanopyHeightAboveGrip, b.min.y, 0.05f, "아랫면 높이");
                Assert.AreEqual(0f, b.center.x, 0.05f, "좌우 가운데");
                Assert.AreEqual(0f, b.center.z, 0.05f, "앞뒤 가운데");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
