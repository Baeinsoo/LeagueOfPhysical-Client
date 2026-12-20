using System.IO;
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
        private const string UssPath = "Assets/Resources/UI/KnockbackDamageLabel.uss";
        private const string OverheadFontPath = "Assets/UI/Kit/Fonts/BlackHanSans-Regular SDF Overhead.asset";

        // 넉백 씬 카메라(Knockback.unity)의 세로 시야각, 월드 공간 패널의 1m당 px, 가로 아이폰 17 Pro 화면 높이(pt).
        private const float CameraFov = 50f;
        private const float PanelPixelsPerMeter = 100f;
        private const float IPhoneLandscapeHeightPt = 402f;

        private static float PointsOnIPhone(float fontPx)
        {
            float screenFraction = fontPx / PanelPixelsPerMeter * KnockbackDamageLabel.ScreenSizeFactor
                                   / (2f * Mathf.Tan(CameraFov * 0.5f * Mathf.Deg2Rad));
            return screenFraction * IPhoneLandscapeHeightPt;
        }

        private static string Block(string selector)
        {
            string uss = File.ReadAllText(UssPath);
            var m = Regex.Match(uss, @"(^|\n)\s*\." + Regex.Escape(selector) + @"\s*\{([^}]*)\}");
            Assert.IsTrue(m.Success, $".{selector} 규칙이 없다");
            return m.Groups[2].Value;
        }

        private static float FontPx(string selector)
        {
            var m = Regex.Match(Block(selector), @"font-size:\s*([0-9.]+)px");
            Assert.IsTrue(m.Success, $".{selector}에 font-size가 없다");
            return float.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        }

        [Test]
        public void 이름은_아이폰에서_애플_최소_글자_11pt_이상이다()
        {
            // 24px일 때 약 7.8pt — 브롤스타즈 이름(약 10pt)보다 작아 폰에서 가늘고 흐렸다.
            Assert.GreaterOrEqual(PointsOnIPhone(FontPx("name-text")), 11f);
        }

        [Test]
        public void 위험도_숫자가_이름보다_크다_판에서_먼저_읽어야_할_값이다()
        {
            Assert.Greater(FontPx("percent-text"), FontPx("name-text") * 1.2f);
        }

        [Test]
        public void 이름과_숫자_아래에_짙은_그림자가_있다_밝은_바닥에서도_떠_보이게()
        {
            foreach (var selector in new[] { "name-text", "percent-text" })
            {
                var m = Regex.Match(Block(selector), @"text-shadow:\s*([-0-9.]+)px\s+([-0-9.]+)px");
                Assert.IsTrue(m.Success, $".{selector}에 text-shadow가 없다");
                Assert.Greater(float.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), 0f,
                    $".{selector} 그림자는 아래로 내려가야 한다");
            }
        }

        [Test]
        public void 머리_위_글자는_여백이_넉넉한_전용_글꼴을_쓴다_다른_HUD_외곽선은_그대로()
        {
            var font = AssetDatabase.LoadAssetAtPath<FontAsset>(OverheadFontPath);
            Assert.IsNotNull(font);
            Assert.GreaterOrEqual(font.atlasPadding / (float)font.faceInfo.pointSize, 0.2f,
                "외곽선+그림자가 글자 칸 끝에서 잘리지 않으려면 여백이 글자 크기의 20% 이상이어야 한다");
            string guid = AssetDatabase.AssetPathToGUID(OverheadFontPath);
            StringAssert.Contains("guid=" + guid, File.ReadAllText(UssPath));
        }
    }
}
