using NUnit.Framework;
using UnityEditor;

namespace LOP.Tests
{
    /// <summary>
    /// 카탈로그의 화면 UXML이 모두 내용이 있는 트리로 만들어지는가. UXML 주석에 "--"가 들어가면 XML이 깨져
    /// 에러 없이 빈 트리가 되고, 창은 열렸는데 화면엔 아무것도 없다(12-19 연결 표시에서 실제로 겪음).
    /// </summary>
    public class UIViewCatalogUxmlTests
    {
        [Test]
        public void EveryCatalogUxml_InstantiatesNonEmpty()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<LOP.UI.UIViewCatalog>("Assets/UI/UIViewCatalog.asset");
            Assert.IsNotNull(catalog);
            var so = new SerializedObject(catalog);
            var entries = so.FindProperty("entries");
            Assert.Greater(entries.arraySize, 10, "양성 대조 — 카탈로그를 실제로 읽었다");
            for (int i = 0; i < entries.arraySize; i++)
            {
                var e = entries.GetArrayElementAtIndex(i);
                string name = e.FindPropertyRelative("viewName").stringValue;
                var uxml = e.FindPropertyRelative("uxml").objectReferenceValue as UnityEngine.UIElements.VisualTreeAsset;
                Assert.IsNotNull(uxml, name);
                Assert.Greater(uxml.Instantiate().childCount, 0, $"{name}: UXML이 빈 트리다(주석의 \"--\" 등 XML 오류)");
            }
        }
    }
}
