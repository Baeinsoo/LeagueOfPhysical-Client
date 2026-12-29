using System;
using LOP.TriGrab.Brick;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 선수 입장 동안 되풀이하는 짧은 예시: 파란색으로 칠한 "빨강"이 보이고, 파랗게 번지고, 망치가 "파랑" 장독을 친다.
    /// 경기장에서 멀리 떨어진 곳에 탑 하나를 세워 따로 찍고, HUD가 그 그림을 띄운다. 입장이 끝나면 치운다.
    /// </summary>
    public sealed class BrickJarLesson : IStartable, IDisposable
    {
        public const float Loop = 1.3f;
        private const float BleedAt = 0.3f, SwingAt = 0.72f;
        private const int Red = 0, Blue = 2;
        private static readonly Vector3 Place = new Vector3(0f, 0f, 2000f);

        private readonly BrickWallClientState state;
        private readonly BrickJarView view;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly BrickPlayer player = new BrickPlayer { EntityId = "lesson", Seat = 0 };
        private KnockbackLateUpdateDriver driver;
        private GameObject root;
        private Camera camera;
        private BrickJarStage stage;
        private BrickJarSeat seat;
        private BrickMatch match;
        private float clock;

        public BrickJarLesson(BrickWallClientState state, BrickJarView view, GameFramework.Runner.IRunner runner = null)
        {
            this.state = state;
            this.view = view;
            this.runner = runner;
        }

        /// <summary>예시 그림. 입장 중이 아니면 null.</summary>
        public RenderTexture Image { get; private set; }
        /// <summary>예시 탑(시험용).</summary>
        public BrickJarSeat Seat => seat;

        public void Start() => driver = KnockbackLateUpdateDriver.Create("BrickJarLessonDriver",
            () => Refresh(Time.time, Mathf.Min(Time.deltaTime, 0.05f), state.Received && BrickWallIntro.Progress(state, TriGrabRenderTicks.Local(runner)) < 1f));

        /// <summary>한 프레임(시험은 시각을 직접 넣는다).</summary>
        public void Refresh(float now, float dt, bool on)
        {
            if (!on || view?.Look == null)
            {
                Clear();
                return;
            }
            if (root == null) Build();

            clock += dt;
            if (clock >= Loop)
            {
                clock = 0f;
                player.Idx = player.Hits = 0;
            }
            else if (clock >= SwingAt && player.Idx == 0)
            {
                player.Idx = player.Hits = 1;
                player.LastTick++;
                player.LastDir = match.Sequence.At(0, 0).Answer;
                player.LastOk = true;
            }
            //  탑은 "오래 머뭇거렸다"고 여기면 글씨 색을 번지게 한다 — 예시에선 때맞춰 그렇게 여기게 한다.
            bool bleed = clock >= BleedAt && player.Idx == 0;
            seat.Step(new BrickJarSeat.Frame
            {
                Match = match, Player = player, Tick = 100000d, OpenTick = bleed ? 0 : 100000, Now = now, Dt = dt, Live = true,
                Eye = camera.transform.rotation, EyeForward = camera.transform.forward,
            });
            stage.Fx.Step(dt, camera, null, false);
        }

        private void Build()
        {
            root = new GameObject("BrickJarLesson");
            root.transform.position = Place;
            match = new BrickMatch(1u, BrickConfig.Height);
            var cell = match.Sequence.At(0, 0);
            cell.Word = Red;
            cell.Ink = Blue;
            cell.Answer = 1;
            cell.Options[0] = Red;
            cell.Options[1] = Blue;
            cell.Paints[0] = Blue;
            cell.Paints[1] = Red;

            stage = new BrickJarStage { Look = view.Look, Fx = new BrickJarFx(view.Look), Feel = new BrickJarFeel() };
            player.Idx = 0;
            clock = 0f;
            seat = new BrickJarSeat(stage, root.transform, player, true, false);

            Image = new RenderTexture(640, 400, 24) { name = "BrickJarLesson", antiAliasing = 2 };
            camera = new GameObject("Camera").AddComponent<Camera>();
            camera.transform.SetParent(root.transform, false);
            camera.transform.localPosition = new Vector3(0f, 2.55f, -7.4f);
            camera.transform.localRotation = Quaternion.LookRotation(new Vector3(0f, 1.72f, 0f) - camera.transform.localPosition);
            camera.fieldOfView = 24f;
            camera.farClipPlane = 25f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = BrickWallLook.Hex("#2d2150");
            camera.targetTexture = Image;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
        }

        private void Clear()
        {
            //  판을 나갈 때는 장면이 먼저 사라져 root·camera가 이미 없다. 그래도 그림판과 조각은 치운다.
            if (stage == null) return;
            seat.Destroy();
            stage.Fx.Dispose();
            if (camera != null) camera.targetTexture = null;
            BrickWallLook.Kill(root);
            Image.Release();
            BrickWallLook.Kill(Image);
            root = null;
            seat = null;
            stage = null;
            Image = null;
        }

        public void Dispose()
        {
            if (driver != null) BrickWallLook.Kill(driver.gameObject);
            Clear();
        }
    }
}
