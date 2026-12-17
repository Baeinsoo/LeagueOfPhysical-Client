using NUnit.Framework;
using UnityEditor;

namespace LOP.Tests
{
    /// <summary>
    /// iOS 빌드가 애플 업로드 검사를 통과하는 데 필요한 Player Settings.
    /// </summary>
    public class IosPlayerSettingsTests
    {
        //  개발 빌드엔 com.unity.pipeline(0.6~)이 엔진 어셈블리를 통째로 남겨 카메라(WebCam) 코드가 실린다.
        //  앱이 카메라를 안 써도 목적 문구가 없으면 애플이 ITMS-90683으로 빌드를 거절한다(12-17 빌드 26).
        [Test]
        public void 카메라_사용_목적_문구가_있다()
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(PlayerSettings.iOS.cameraUsageDescription));
        }
    }
}
