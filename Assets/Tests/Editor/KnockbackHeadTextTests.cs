using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.Text;

namespace LOP.Tests
{
    /// <summary>
    /// 넉백 머리 위 글자가 폰에서 읽히는지(12-20 브롤스타즈와 같은 폰으로 비교).
    /// 크기는 USS의 px가 아니라 "아이폰 화면에서 몇 pt로 보이나"로 잰다 — 라벨은 거리에 비례해 커져 화면 크기가 일정하다.
    /// </summary>
    public class KnockbackHeadTextTests
    {
        private const string LabelUssPath = "Assets/Resources/UI/KnockbackDamageLabel.uss";
        private const string HudUssPath = "Assets/UI/KnockbackHud/KnockbackHud.uss";
        private const string OverheadFontPath = "Assets/UI/Kit/Fonts/BlackHanSans-Regular SDF Overhead.asset";
        private const string SharedFontPath = "Assets/UI/Kit/Fonts/BlackHanSans-Regular SDF Dynamic.asset";
        private const string KnockbackScenePath = "Assets/Scenes/Knockback.unity";
        private const string PanelSettingsPath = "Assets/Resources/UI/WorldSpaceNameplatePanelSettings.asset";
        private const float IPhoneLandscapeHeightPt = 402f;   // 가로 아이폰 17 Pro 화면 높이

        private static float ParseFloat(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        private static float YamlFloat(string path, string key)
        {
            var matches = Regex.Matches(File.ReadAllText(path), @"\n\s*" + Regex.Escape(key) + @":\s*([0-9.]+)");
            Assert.AreEqual(1, matches.Count, $"{path}에서 '{key}'를 하나만 찾아야 한다");
            return ParseFloat(matches[0].Groups[1].Value);
        }

        // 씬 카메라 시야각과 패널의 1m당 px를 실제 파일에서 읽는다 — 둘이 바뀌면 화면 크기도 바뀐다.
        private static float PointsOnIPhone(float fontPx)
        {
            float fov = YamlFloat(KnockbackScenePath, "field of view");
            float pixelsPerMeter = YamlFloat(PanelSettingsPath, "m_PixelsPerUnit");
            float screenFraction = fontPx / pixelsPerMeter * KnockbackDamageLabel.ScreenSizeFactor
                                   / (2f * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad));
            return screenFraction * IPhoneLandscapeHeightPt;
        }

        private static string Block(string ussPath, string selector)
        {
            string uss = Regex.Replace(File.ReadAllText(ussPath), @"/\*.*?\*/", "", RegexOptions.Singleline);
            var m = Regex.Match(uss, @"(^|[\s}])\." + Regex.Escape(selector) + @"\s*\{([^}]*)\}");
            Assert.IsTrue(m.Success, $"{ussPath}에 .{selector} 규칙이 없다");
            return m.Groups[2].Value;
        }

        private static float Px(string block, string property)
        {
            var m = Regex.Match(block, @"(^|[\s;])" + Regex.Escape(property) + @":\s*([0-9.]+)px");
            Assert.IsTrue(m.Success, $"{property}가 없다");
            return ParseFloat(m.Groups[2].Value);
        }

        // text-shadow: x y blur color — 0은 단위 없이 써도 된다.
        private static (float y, float blur, float alpha)? Shadow(string block)
        {
            var m = Regex.Match(block, @"text-shadow:\s*(-?[0-9.]+)(?:px)?\s+(-?[0-9.]+)(?:px)?\s+([0-9.]+)(?:px)?\s+rgba?\(([^)]*)\)");
            if (!m.Success) return null;
            var parts = m.Groups[4].Value.Split(',');
            float alpha = parts.Length == 4 ? ParseFloat(parts[3].Trim()) : 1f;
            return (ParseFloat(m.Groups[2].Value), ParseFloat(m.Groups[3].Value), alpha);
        }

        private static float PaddingRatio()
        {
            var font = AssetDatabase.LoadAssetAtPath<FontAsset>(OverheadFontPath);
            Assert.IsNotNull(font);
            return font.atlasPadding / (float)font.faceInfo.pointSize;
        }

        // 외곽선 + (아래 그림자 또는 150 이상 빨간 빛) 중 더 멀리 퍼지는 쪽이 글자 칸 여백 안에 들어가야 잘리지 않는다.
        private static float NeededPaddingRatio(string ussPath, string selector, bool glows)
        {
            string block = Block(ussPath, selector);
            float size = Px(block, "font-size");
            float outline = Px(block, "-unity-text-outline-width");
            var shadow = Shadow(block);
            float spread = shadow.HasValue ? shadow.Value.y + shadow.Value.blur : 0f;
            if (glows) spread = Mathf.Max(spread, KnockbackDamageLabel.HotGlowBlur);
            // 번짐 끝이 칸 경계에 딱 붙으면 흐린 꼬리가 잘린다 — 10% 여유.
            return (outline + spread) / size * 1.1f;
        }

        private static string FontGuidOf(string block)
        {
            var m = Regex.Match(block, @"-unity-font-definition:\s*url\([^)]*guid=([0-9a-f]+)");
            return m.Success ? m.Groups[1].Value : null;
        }

        [Test]
        public void 이름은_아이폰에서_애플_최소_글자_11pt_이상이다()
        {
            // 24px일 때 약 7.8pt — 브롤스타즈 이름(약 10pt)보다 작아 폰에서 가늘고 흐렸다.
            Assert.GreaterOrEqual(PointsOnIPhone(Px(Block(LabelUssPath, "name-text"), "font-size")), 11f);
        }

        [Test]
        public void 위험도_숫자가_이름보다_크다_판에서_먼저_읽어야_할_값이다()
        {
            Assert.Greater(Px(Block(LabelUssPath, "percent-text"), "font-size"),
                           Px(Block(LabelUssPath, "name-text"), "font-size") * 1.2f);
        }

        [Test]
        public void 이름과_숫자_아래에_옅은_그림자가_있다_바닥에서_떠_보이되_검은_덩어리는_아니게()
        {
            foreach (var selector in new[] { "name-text", "percent-text" })
            {
                var shadow = Shadow(Block(LabelUssPath, selector));
                Assert.IsTrue(shadow.HasValue, $".{selector}에 text-shadow가 없다");
                Assert.Greater(shadow.Value.y, 0f, $".{selector} 그림자는 아래로 내려가야 한다");
                Assert.LessOrEqual(shadow.Value.y, 2f, $".{selector} 그림자가 길면 글자 아래쪽만 두꺼워 보인다");
                Assert.That(shadow.Value.alpha, Is.InRange(0.3f, 0.5f), $".{selector} 그림자 진하기");
            }
        }

        [Test]
        public void 외곽선은_글자_크기의_5에서_7퍼센트다_두꺼우면_한글_안쪽까지_검게_차고_얇으면_초록_바닥에_묻힌다()
        {
            foreach (var selector in new[] { "name-text", "percent-text" })
            {
                string block = Block(LabelUssPath, selector);
                Assert.That(Px(block, "-unity-text-outline-width") / Px(block, "font-size"), Is.InRange(0.05f, 0.07f), selector);
            }
        }

        [Test]
        public void 머리_위_라벨은_전용_글꼴을_쓰고_줄마다_덮어쓰지_않는다()
        {
            string guid = AssetDatabase.AssetPathToGUID(OverheadFontPath);
            Assert.AreEqual(guid, FontGuidOf(Block(LabelUssPath, "label-root")));
            Assert.IsNull(FontGuidOf(Block(LabelUssPath, "name-text")));
            Assert.IsNull(FontGuidOf(Block(LabelUssPath, "percent-text")));
        }

        [Test]
        public void HUD_내_위험도_숫자도_전용_글꼴을_쓴다_150_이상_빨간_빛이_잘리지_않게()
        {
            Assert.AreEqual(AssetDatabase.AssetPathToGUID(OverheadFontPath), FontGuidOf(Block(HudUssPath, "damage-text")));
        }

        [Test]
        public void 전용_글꼴_여백이_외곽선과_그림자_빨간_빛을_다_담는다()
        {
            float padding = PaddingRatio();
            Assert.GreaterOrEqual(padding, NeededPaddingRatio(LabelUssPath, "name-text", glows: false), "이름");
            Assert.GreaterOrEqual(padding, NeededPaddingRatio(LabelUssPath, "percent-text", glows: true), "머리 위 숫자");
            Assert.GreaterOrEqual(padding, NeededPaddingRatio(HudUssPath, "damage-text", glows: true), "HUD 숫자");
        }

        [Test]
        public void 전용_글꼴_재질의_GradientScale은_여백_더하기_1이다_안_맞으면_외곽선_굵기가_틀어진다()
        {
            var font = AssetDatabase.LoadAssetAtPath<FontAsset>(OverheadFontPath);
            Assert.AreEqual(font.atlasPadding + 1, font.material.GetFloat("_GradientScale"));
        }

        [Test]
        public void 전용_글꼴은_공용_글꼴과_같은_대체_글꼴을_쓴다()
        {
            var overhead = AssetDatabase.LoadAssetAtPath<FontAsset>(OverheadFontPath);
            var shared = AssetDatabase.LoadAssetAtPath<FontAsset>(SharedFontPath);
            CollectionAssert.AreEqual(shared.fallbackFontAssetTable.Select(f => f == null ? null : AssetDatabase.GetAssetPath(f)).ToList(),
                                      overhead.fallbackFontAssetTable.Select(f => f == null ? null : AssetDatabase.GetAssetPath(f)).ToList(),
                                      "공용 글꼴에 대체 글꼴을 붙였으면 머리 위 사본에도 같이 붙인다");
            Assert.AreEqual(shared.sourceFontFile, overhead.sourceFontFile);
        }
    }
}
