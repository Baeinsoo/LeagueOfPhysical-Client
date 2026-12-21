using LOP.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    public class LobbyLayoutTests
    {
        [Test]
        public void LobbyControlsStayInsideSafeArea()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var host = new GameObject("lobby-layout-test") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var document = host.AddComponent<UIDocument>();
                document.panelSettings = settings;
                var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/LobbyHome/LobbyHomeView.uxml").Instantiate();
                root.styleSheets.Add(AssetDatabase.LoadAssetAtPath<StyleSheet>("Assets/UI/Kit/Kit.uss"));
                root.styleSheets.Add(AssetDatabase.LoadAssetAtPath<StyleSheet>("Assets/UI/LobbyHome/LobbyHomeView.uss"));
                root.style.position = Position.Absolute;
                root.style.left = root.style.top = 0;
                document.rootVisualElement.Add(root);
                root.Q<Label>("game-chip-text").text = "넉백 생존전";
                root.Q<Label>("map-name").text = "용암 결투장";
                root.Q<Label>("coin-value").text = "4,429";
                root.Q<Label>("daily-count").text = "2/3";
                var frame = root.Q(className: SafeArea.ClassName);
                foreach (var (width, height, side, bottom) in new[] {
                    (1920,1080,0,0), (2532,1170,141,63), (2048,1536,0,32), (2622,1206,186,63) })
                {
                    float scale = Mathf.Min(width / 1920f, height / 1080f);
                    Vector2 panel = new Vector2(width, height) / scale;
                    root.style.width = panel.x;
                    root.style.height = panel.y;
                    var safe = new Rect(side, bottom, width - 2 * side, height - bottom);
                    SafeArea.ApplyTo(root, SafeArea.Insets(safe, new Vector2Int(width, height), panel));
                    LobbyHomeView.ApplyLayout(root, safe.size / scale);
                    foreach (bool ranked in new[] { false, true })
                    {
                        root.Q("lobbyhome-root").EnableInClassList("ranked", ranked);
                        // 화면 없는 CI에서도 실제 패널의 스타일과 레이아웃을 갱신한다.
                        root.panel.Pick(Vector2.zero);
                        var bounds = frame.worldBound;
                        Assert.AreEqual(safe.width / scale, bounds.width, 2);
                        var middle = ranked ? "ranked-chip" : "game-chip";
                        var controls = new[] { "player-plate", "coin-value", "nav-settings", "nav-shop", "nav-locker",
                            "nav-records", "nav-quests", "nav-season", "queue-casual", "queue-ranked", middle, "play-button", "ticker-text" };
                        for (int i = 0; i < controls.Length; i++)
                        {
                            var box = root.Q(controls[i]).worldBound;
                            string id = $"{width}x{height} ranked={ranked} {controls[i]} {box}";
                            Assert.Greater(box.width, 0, id);
                            Assert.Greater(box.height, 0, id);
                            Assert.IsTrue(bounds.Contains(box.min + Vector2.one) && bounds.Contains(box.max - Vector2.one), id);
                            for (int j = 0; j < i; j++)
                            {
                                var other = root.Q(controls[j]).worldBound;
                                other.xMin += 1;
                                other.xMax -= 1;
                                Assert.IsFalse(box.Overlaps(other), id + " overlaps " + controls[j]);
                            }
                        }
                        Assert.AreEqual(bounds.xMin + 32, root.Q("nav-shop").worldBound.xMin, 2);
                        Assert.AreEqual(bounds.xMax - 32, root.Q("nav-settings").worldBound.xMax, 2);
                        Assert.Greater(root.Q("nav-season").worldBound.yMin, root.Q("daily-meter").worldBound.yMax);
                    }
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
