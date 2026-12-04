using System;
using LOP.TriGrab.Brick;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 내 자리 뒤 위(탑에서 바깥 4.9 m, 높이 3.6 m)에서 원 가운데 쪽 아래를 본다. 틀리게 쓸면 0.35초 흔들린다.
    /// 이 장면의 카메라 컨트롤러는 대상을 따라가지 않으므로(씬 설정) 이 클래스가 자리를 직접 정한다.
    /// </summary>
    public class BrickWallCameraRig : IStartable, IDisposable
    {
        private readonly CameraController cameraController;
        private readonly BrickWallClientState state;
        private readonly BrickSwingTracker tracker = new BrickSwingTracker();
        private float shakeStart = -100f;
        private KnockbackLateUpdateDriver driver;

        public BrickWallCameraRig(CameraController cameraController, BrickWallClientState state)
        {
            this.cameraController = cameraController;
            this.state = state;
        }

        public void Start()
        {
            driver = KnockbackLateUpdateDriver.Create("BrickWallCameraDriver", Place);
        }

        private void Place()
        {
            var camera = cameraController != null ? cameraController.MainCamera : null;
            var me = state.Me;
            if (camera == null || me == null || state.Match == null) return;
            if (tracker.Detect(me, out var swing) && !swing.Ok) shakeStart = Time.time;
            int n = state.Match.Players.Count;
            float shake = BrickWallCameraPose.Shake(Time.time - shakeStart);
            float side = shake > 0f ? Mathf.Sin(Time.time * 90f) * BrickWallCameraPose.ShakeAmplitude * shake : 0f;
            BrickWallCameraPose.Place(me.Seat, n, side, out var position, out var rotation);
            camera.fieldOfView = BrickWallCameraPose.FieldOfView;
            camera.transform.SetPositionAndRotation(position, rotation);
        }

        /// <summary>내 맨 아래 벽돌 앞면이 지금 화면 어디인가. 카메라 화면 픽셀(원점 왼쪽 아래) — UI Toolkit 패널 좌표(원점 왼쪽 위)가 아니다. 상태·카메라가 없으면 false. 보기 판 자리 잡기용.</summary>
        public bool TryMyBottomBrickScreen(out Vector2 screenPixels)
        {
            screenPixels = default;
            var camera = cameraController != null ? cameraController.MainCamera : null;
            if (camera == null || state.Me == null || state.Match == null) return false;
            var p = camera.WorldToScreenPoint(BrickWallLayout.BottomBrickFront(state.Me.Seat, state.Match.Players.Count));
            if (p.z <= 0f) return false;
            screenPixels = new Vector2(p.x, p.y);
            return true;
        }

        public void Dispose()
        {
            if (driver != null) UnityEngine.Object.Destroy(driver.gameObject);
        }
    }
}
