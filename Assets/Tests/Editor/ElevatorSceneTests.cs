using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LOP.Tests
{
    //  게임 씬 복제 시 조용히 죽는 곳 — 스코프의 러너·카메라 참조, 씬 좌표계, 빌드 설정 등록.
    public class ElevatorSceneTests
    {
        const string ScenePath = "Assets/Scenes/Elevator.unity";

        [Test]
        public void 스코프가_러너와_카메라를_잡고_씬_좌표계가_있다()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                ElevatorLifetimeScope scope = null;
                bool coordinator = false;
                foreach (var go in scene.GetRootGameObjects())
                {
                    scope ??= go.GetComponentInChildren<ElevatorLifetimeScope>(true);
                    coordinator |= go.GetComponentInChildren<LOPGameSceneCoordinator>(true) != null;
                }
                Assert.IsNotNull(scope, "씬의 스코프가 엘리베이터 스코프다");
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                Assert.IsNotNull(typeof(GameLifetimeScope).GetField("runner", flags).GetValue(scope) as Object, "러너 참조");
                var camera = typeof(ElevatorLifetimeScope).GetField("cameraController", flags).GetValue(scope) as CameraController;
                Assert.IsNotNull(camera, "카메라 참조");
                Assert.IsFalse(camera.FollowTarget, "고정 시점");
                Assert.IsTrue(coordinator, "LOPGameSceneCoordinator");
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        [Test]
        public void 빌드_설정에_엘리베이터_씬이_켜져_있다()
        {
            Assert.IsTrue(EditorBuildSettings.scenes.Any(s => s.path == ScenePath && s.enabled));
        }
    }
}
