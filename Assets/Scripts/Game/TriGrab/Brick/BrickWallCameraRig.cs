using System;
using LOP.TriGrab.Brick;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 내 자리 뒤 위(탑에서 바깥 5.4 m, 높이 3.8 m)에서 원 가운데 쪽 아래를 본다.
    /// 내가 틀리면 0.35초 약하게 흔들린다(<see cref="BrickWallCameraPose.ShakeFor"/>). 맞혔을 때는 흔들지 않는다.
    /// 선수 입장 동안엔 경기장을 크게 돌아 내 자리로 내려온다(<see cref="BrickWallCameraPose.PlaceIntro"/>) — 진행은 판 여는 틱 기준이라 늦게 들어와도 이어서 돈다.
    /// 막판(남은 3개)엔 살짝 다가가고(<see cref="BrickWallAliveFx.Tension"/>), 판이 끝나면 1등 탑 앞으로 옮겨 간다(<see cref="BrickWallCameraPose.PlaceFinale"/>).
    /// 이 장면의 카메라 컨트롤러는 대상을 따라가지 않으므로(씬 설정) 이 클래스가 자리를 직접 정한다.
    /// </summary>
    public class BrickWallCameraRig : IStartable, IDisposable
    {
        private readonly CameraController cameraController;
        private readonly BrickWallClientState state;
        private readonly BrickWallTowersView towers;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly BrickWallAliveFx alive;
        private float shakeUntil = -100f;
        private KnockbackLateUpdateDriver driver;

        public BrickWallCameraRig(CameraController cameraController, BrickWallClientState state, BrickWallTowersView towers = null,
            GameFramework.Runner.IRunner runner = null, BrickWallAliveFx alive = null)
        {
            this.runner = runner;
            this.alive = alive;
            this.cameraController = cameraController;
            this.state = state;
            this.towers = towers;
        }

        public void Start()
        {
            if (towers != null) towers.Fx += OnFx;
            driver = KnockbackLateUpdateDriver.Create("BrickWallCameraDriver", Place);
        }

        private void OnFx(BrickWallFxEvent e) => Kick(e, Time.time);

        /// <summary>그림 사건 하나를 받아 흔들림을 건다(겹치면 더 긴 쪽).</summary>
        public void Kick(BrickWallFxEvent e, float now)
        {
            float seconds = BrickWallCameraPose.ShakeFor(e);
            if (seconds > 0f) shakeUntil = Mathf.Max(shakeUntil, now + seconds);
        }

        /// <summary>지금 흔들림 자리(옆, 위 — m). 흔들림이 없으면 0.</summary>
        public Vector2 ShakeAt(float now) => BrickWallCameraPose.ShakeOffset(ShakeLeft(now), now);

        /// <summary>지금 남은 흔들림(초). 판이 끝났거나 판 상태가 없으면 흔들림을 거두고 0.</summary>
        public float ShakeLeft(float now)
        {
            if (state.Match == null || state.Match.Phase == BrickPhase.Over) shakeUntil = -100f;
            return Mathf.Max(0f, shakeUntil - now);
        }

        private void Place()
        {
            var camera = cameraController != null ? cameraController.MainCamera : null;
            var me = state.Me;
            if (camera == null || me == null || state.Match == null) return;
            int n = state.Match.Players.Count;
            float intro = BrickWallIntro.Progress(state, TriGrabRenderTicks.Local(runner));
            Vector3 position;
            Quaternion rotation;
            if (alive != null && alive.FinaleSeat >= 0 && alive.FinaleSeat < n)
                BrickWallCameraPose.PlaceFinale(me.Seat, alive.FinaleSeat, n, Time.time - alive.FinaleStart, out position, out rotation);
            else if (intro < 1f) BrickWallCameraPose.PlaceIntro(me.Seat, n, intro, out position, out rotation);
            else
            {
                var shake = ShakeAt(Time.time);
                float tension = alive != null && state.Match.Phase == BrickPhase.Live ? alive.Tension : 0f;
                BrickWallCameraPose.Place(me.Seat, n, shake.x, shake.y, tension, out position, out rotation);
            }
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

        /// <summary>내 맨 아래 벽돌 얼굴판의 화면 네모(픽셀, 왼쪽 아래 원점).</summary>
        public bool TryMyFaceScreenRect(out Rect screenPixels)
        {
            screenPixels = default;
            var camera = cameraController != null ? cameraController.MainCamera : null;
            if (camera == null || state.Me == null || state.Match == null) return false;
            var v = BrickWallPopLayout.FaceRect(camera, state.Me.Seat, state.Match.Players.Count);
            Vector2 min = camera.ViewportToScreenPoint(v.min), max = camera.ViewportToScreenPoint(v.max);
            screenPixels = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return true;
        }

        public void Dispose()
        {
            if (towers != null) towers.Fx -= OnFx;
            if (driver != null) BrickWallLook.Kill(driver.gameObject);
        }
    }
}
