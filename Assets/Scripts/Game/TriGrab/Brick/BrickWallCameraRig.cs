using System;
using LOP.TriGrab.Brick;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 내 자리 뒤 위에서 내 탑을 본다. 한 방의 무게(<see cref="BrickJarFeel"/>)를 떨림·덜컥·순간 확대로 옮기고, 망치가 다 차면 한 걸음 넓게 본다.
    /// 선수 입장 동안엔 경기장을 크게 돌아 내 자리로 내려온다 — 진행은 판 여는 틱 기준이라 늦게 들어와도 이어서 돈다.
    /// 막판엔 살짝 다가가고(<see cref="BrickWallAliveFx.Tension"/>), 판이 끝나면 1등 탑 앞으로 옮겨 간다.
    /// 이 장면의 카메라 컨트롤러는 대상을 따라가지 않으므로(씬 설정) 이 클래스가 자리를 직접 정한다.
    /// </summary>
    public class BrickWallCameraRig : IStartable, IDisposable
    {
        //  손가락이 살짝 빗나가도 눌리게 작은 장독 바깥으로 넓힌 폭, 받침 아래로 넓힌 높이(m).
        private const float TouchOut = 0.45f, TouchDown = 0.3f, TouchZ = -0.34f;

        private readonly CameraController cameraController;
        private readonly BrickWallClientState state;
        private readonly BrickJarView view;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly BrickWallAliveFx alive;
        private KnockbackLateUpdateDriver driver;
        private bool shakeOff;

        public BrickWallCameraRig(CameraController cameraController, BrickWallClientState state, BrickJarView view = null,
            GameFramework.Runner.IRunner runner = null, BrickWallAliveFx alive = null)
        {
            this.cameraController = cameraController;
            this.state = state;
            this.view = view;
            this.runner = runner;
            this.alive = alive;
        }

        private Camera Camera => cameraController != null ? cameraController.MainCamera : null;

        public void Start()
        {
            shakeOff = FlappyDisplayPrefs.ShakeOff;
            driver = KnockbackLateUpdateDriver.Create("BrickWallCameraDriver", Place);
        }

        private void Place() => Place(Time.time, TriGrabRenderTicks.Local(runner));

        /// <summary>시각과 그리는 틱을 넣어 한 프레임(시험용).</summary>
        public void Place(float now, double tick)
        {
            var camera = Camera;
            var me = state.Me;
            if (camera == null || me == null || state.Match == null) return;
            int n = state.Match.Players.Count;
            float intro = BrickWallIntro.Progress(state, tick);
            var feel = view?.Feel;
            float hype = 0f, punch = 0f, close = 0f;
            Vector3 position;
            Quaternion rotation;
            if (alive != null && alive.FinaleSeat >= 0 && alive.FinaleSeat < n)
                BrickWallCameraPose.PlaceFinale(me.Seat, alive.FinaleSeat, n, now - alive.FinaleStart, out position, out rotation);
            else if (intro < 1f) BrickWallCameraPose.PlaceIntro(me.Seat, n, intro, out position, out rotation);
            else
            {
                bool live = state.Match.Phase == BrickPhase.Live;
                var shake = Vector2.zero;
                if (feel != null && live)
                {
                    if (!shakeOff) shake = BrickWallCameraPose.ShakeOffset(feel.Shake, feel.Kick, now);
                    hype = feel.Hype;
                    punch = feel.Punch;
                    close = feel.Close;
                }
                float tension = alive != null && live ? alive.Tension : 0f;
                BrickWallCameraPose.Place(me.Seat, n, shake, tension, hype, out position, out rotation);
            }
            camera.fieldOfView = BrickWallCameraPose.FieldOfViewFor(camera.aspect, hype, punch, close);
            camera.transform.SetPositionAndRotation(position, rotation);
        }

        /// <summary>
        /// 화면 자리(픽셀, 왼쪽 아래 원점)에 내 작은 장독이 있나: 0 왼쪽, 1 오른쪽, 없으면 <see cref="BrickJarTouch.None"/>.
        /// 장독 위로는 끝까지 넓혀 위쪽 층을 눌러도 같은 쪽으로 친다.
        /// </summary>
        public int JarAt(Vector2 screen)
        {
            var camera = Camera;
            if (camera == null || state.Me == null || state.Match == null) return BrickJarTouch.None;
            int n = state.Match.Players.Count;
            var tower = BrickWallSeats.TowerPos(state.Me.Seat, n);
            var turn = BrickJarLayout.StageRotation(state.Me.Seat, n);
            for (int dir = 0; dir < 2; dir++)
            {
                int side = BrickJarShape.Side(dir);
                var near = camera.WorldToScreenPoint(tower + turn * new Vector3(side * BrickJarShape.JarRadius, BrickJarShape.Pedestal - TouchDown, TouchZ));
                var far = camera.WorldToScreenPoint(tower + turn * new Vector3(side * (BrickJarShape.SmallX + BrickJarShape.SmallRadius + TouchOut), BrickJarShape.Pedestal, TouchZ));
                if ((screen.x - near.x) * side > 0f && (far.x - screen.x) * side > 0f && screen.y > near.y) return dir;
            }
            return BrickJarTouch.None;
        }

        public void Dispose()
        {
            if (driver != null) BrickWallLook.Kill(driver.gameObject);
        }
    }
}
