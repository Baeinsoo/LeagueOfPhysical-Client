using LOP.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    public class LobbyLayoutTests
    {
        /// <summary>filter가 걸린 요소는 부모의 투명도를 안 따라가, 출전 때 로비가 사라져도 "플레이" 글자만 남았다(폰 빌드 36).</summary>
        [Test]
        public void LobbyHasNoFilteredElement_SoRunOutFadesEverything()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var host = new GameObject("lobby-filter-test") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var document = host.AddComponent<UIDocument>();
                document.panelSettings = settings;
                var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/LobbyHome/LobbyHomeView.uxml").Instantiate();
                root.styleSheets.Add(AssetDatabase.LoadAssetAtPath<StyleSheet>("Assets/UI/Kit/Kit.uss"));
                root.styleSheets.Add(AssetDatabase.LoadAssetAtPath<StyleSheet>("Assets/UI/LobbyHome/LobbyHomeView.uss"));
                document.rootVisualElement.Add(root);
                root.panel.Pick(Vector2.zero);
                Assert.AreEqual(92, root.Q("play-label").resolvedStyle.fontSize, 0.1, "키트 스타일이 실제로 걸렸다");
                root.Query().ForEach(e => Assert.IsEmpty(e.resolvedStyle.filter ?? System.Array.Empty<FilterFunction>(), $"{e.name} {string.Join(" ", e.GetClasses())}"));
            }
            finally
            {
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(settings);
            }
        }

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
                        Assert.AreEqual(new Color32(33, 22, 66, 255), (Color32)root.Q(ranked ? "queue-ranked" : "queue-casual").resolvedStyle.color);
                        Assert.AreEqual(new Color32(229, 222, 255, 255), (Color32)root.Q(ranked ? "queue-casual" : "queue-ranked").resolvedStyle.color);
                        var play = root.Q<Button>("play-button");
                        var face = play.Q<KitPlate>();
                        Assert.AreEqual(PickingMode.Ignore, face.pickingMode);
                        Assert.AreEqual(play.worldBound.width, face.worldBound.width, 1);
                        Assert.AreEqual(play.worldBound.height, face.worldBound.height, 1);
                        Assert.AreEqual(root.Q("lobbyhome-root").ClassListContains("compact") ? 70 : ranked ? 78 : 92,
                            root.Q("play-label").resolvedStyle.fontSize, 0.1);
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
                // 다른 화면처럼 로비 스타일과 랭크 상태 없이 키트만 적용한다.
                root.styleSheets.Remove(AssetDatabase.LoadAssetAtPath<StyleSheet>("Assets/UI/LobbyHome/LobbyHomeView.uss"));
                var pair = root.Q(className: "kit-switch");
                root.Add(pair);
                root.Add(root.Q("xp-fill").parent);
                root.Add(root.Q("league-track"));
                pair.style.height = 143;
                pair.style.width = 480;
                pair.AddToClassList("kit-switch--second");
                root.panel.Pick(Vector2.zero);
                Assert.AreEqual(new Color32(33, 22, 66, 255), (Color32)pair.Q("queue-ranked").resolvedStyle.color);
                Assert.AreEqual(45, pair.Q("queue-ranked").resolvedStyle.fontSize, 0.1);
                Assert.AreEqual(17, root.Q("xp-fill").parent.resolvedStyle.height, 1);
                Assert.AreEqual(12, root.Q("league-track").resolvedStyle.height, 1);
            }
            finally
            {
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(settings);
            }
        }
    }
}
