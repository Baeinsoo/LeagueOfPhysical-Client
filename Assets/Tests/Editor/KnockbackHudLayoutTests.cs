using LOP.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    /// <summary>
    /// 화면 가운데 위에 함께 뜨는 글의 자리: 중계판 → 큰 글자("장외!") → 중계 자막 → "경기 종료!".
    /// 큰 글자는 월드 공간 글자라 HUD와 따로 놓이므로 여기서 같은 좌표로 옮겨 견준다.
    /// </summary>
    public class KnockbackHudLayoutTests
    {
        [Test]
        public void KoTexts_DoNotOverlap()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var host = new GameObject("knockback-hud-layout-test") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var document = host.AddComponent<UIDocument>();
                document.panelSettings = settings;
                var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/KnockbackHud/KnockbackHud.uxml").Instantiate();
                root.styleSheets.Add(AssetDatabase.LoadAssetAtPath<StyleSheet>("Assets/UI/KnockbackHud/KnockbackHud.uss"));
                root.style.position = Position.Absolute;
                root.style.left = root.style.top = 0;
                document.rootVisualElement.Add(root);
                root.Q<Label>("roster-text").text = "● ● ●";
                root.Q<Label>("ko-text").text = "선수1 > 선수2 장외!\n선수3 > 선수4 장외!\n선수5 > 선수6 장외!";
                root.Q<Label>("finish-text").text = "경기 종료!";
                //  16:9, 아이폰 17 프로(좌우·홈 막대 안전 영역), 아이패드(4:3)
                foreach (var (width, height, side, bottom) in new[] { (1920, 1080, 0, 0), (2622, 1206, 186, 63), (2048, 1536, 0, 32) })
                {
                    float scale = Mathf.Min(width / 1920f, height / 1080f);
                    Vector2 panel = new Vector2(width, height) / scale;
                    root.style.width = panel.x;
                    root.style.height = panel.y;
                    SafeArea.ApplyTo(root, SafeArea.Insets(new Rect(side, bottom, width - 2 * side, height - bottom), new Vector2Int(width, height), panel));
                    root.panel.Pick(Vector2.zero);

                    Rect roster = root.Q("roster-text").worldBound, ko = root.Q("ko-text").worldBound, finish = root.Q("finish-text").worldBound;
                    float top = root.worldBound.yMin;
                    float center = top + (1f - KnockbackPopWords.BigViewport.y) * panel.y;
                    float half = KnockbackPopWords.FontPx(KnockbackPopStyle.Big) * panel.y / 1080f * 0.5f;
                    string at = $"{width}x{height} 중계판 ~{roster.yMax - top:F0} · 큰 글자 {center - half - top:F0}~{center + half - top:F0} · 자막 {ko.yMin - top:F0}~{ko.yMax - top:F0} · 종료 {finish.yMin - top:F0}~{finish.yMax - top:F0}";
                    TestContext.WriteLine(at);
                    Assert.Greater(ko.height, 60f, "세 줄이 실제로 놓였다: " + at);
                    Assert.LessOrEqual(roster.yMax, center - half + 2f, at);
                    Assert.LessOrEqual(center + half, ko.yMin, at);
                    Assert.LessOrEqual(ko.yMax, finish.yMin, at);
                }
            }
            finally
            {
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(settings);
            }
        }
    }
}
