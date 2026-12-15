using LOP.EditorTools.Automation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace LOP.Tests
{
    /// <summary>EditorAutomationDriver의 좌표 Pick 후보 판정(리뷰 M1) — 월드 공간 패널(간판·이름표)은 화면 정규화 좌표 Pick에서 빠진다.</summary>
    public class EditorAutomationDriverTests
    {
        private GameObject _go;
        private PanelSettings _settings;

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
            if (_settings != null) Object.DestroyImmediate(_settings);
        }

        private UIDocument MakeDocument(PanelRenderMode renderMode)
        {
            _settings = ScriptableObject.CreateInstance<PanelSettings>();
            _settings.renderMode = renderMode;
            _go = new GameObject("doc");
            var document = _go.AddComponent<UIDocument>();
            document.panelSettings = _settings;
            return document;
        }

        [Test]
        public void 화면_공간_패널은_좌표_Pick_후보다()
        {
            var screen = MakeDocument(PanelRenderMode.ScreenSpaceOverlay);

            Assert.IsTrue(EditorAutomationDriver.IsScreenSpaceDocument(screen));
        }

        [Test]
        public void 월드_공간_패널은_좌표_Pick에서_빠진다()
        {
            var world = MakeDocument(PanelRenderMode.WorldSpace);

            Assert.IsFalse(EditorAutomationDriver.IsScreenSpaceDocument(world));
        }

        [Test]
        public void panelSettings이_없으면_화면_공간으로_본다()
        {
            _go = new GameObject("doc");
            var document = _go.AddComponent<UIDocument>();

            Assert.IsTrue(EditorAutomationDriver.IsScreenSpaceDocument(document));
        }

        [Test]
        public void 캡처_실패_사유는_리플렉션_포장을_벗긴_원래_예외_문구다()
        {
            var wrapped = new System.Reflection.TargetInvocationException(new System.InvalidOperationException("No camera found to capture."));
            Assert.AreEqual("화면 캡처 실패: No camera found to capture.", EditorAutomationDriver.CaptureFailureReason(wrapped));
        }

        [Test]
        public void 포장되지_않은_예외는_그_문구를_그대로_쓴다()
        {
            Assert.AreEqual("화면 캡처 실패: boom", EditorAutomationDriver.CaptureFailureReason(new System.ArgumentException("boom")));
        }

        [Test]
        public void 파이프라인_캡처_함수를_찾는다()
        {
            Assert.IsNotNull(EditorAutomationDriver.FindCaptureMethod(EditorAutomationDriver.CaptureCommandsType, out var why), why);
        }

        [Test]
        public void 캡처_함수가_없으면_예외_없이_사유를_돌려준다()
        {
            Assert.IsNull(EditorAutomationDriver.FindCaptureMethod("No.Such.CaptureCommands, No.Such.Assembly", out var why));
            StringAssert.Contains("No.Such.CaptureCommands", why);
        }

        [Test]
        public void 캡처_함수의_모양이_바뀌면_찾지_않고_사유를_돌려준다()
        {
            var typeName = typeof(FakeCaptureCommandsOldShape).AssemblyQualifiedName;
            Assert.IsNull(EditorAutomationDriver.FindCaptureMethod(typeName, out var why));
            StringAssert.Contains("모양", why);
        }

        [Test]
        public void 캡처_결과에서_그림이_없으면_예외_없이_사유를_돌려준다()
        {
            Assert.IsNull(EditorAutomationDriver.ReadPng(new FakeCaptureResultWithoutBase64(), out var why));
            StringAssert.Contains("Base64", why);
        }

        //  0.7 이후 바뀐 모양을 흉내 낸 가짜 — 이름은 같고 인자·반환 모양이 다르다.
        static class FakeCaptureCommandsOldShape
        {
            public static object CaptureGameView(int width) => null;
        }

        class FakeCaptureResultWithoutBase64
        {
            public string Image { get; set; }
        }
    }
}
