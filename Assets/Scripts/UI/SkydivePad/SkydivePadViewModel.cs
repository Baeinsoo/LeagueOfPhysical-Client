using R3;

namespace LOP.UI
{
    /// <summary>
    /// 조작 패드의 상태와 커맨드. 터치 좌표 해석은 View가 하고, 여기서는 그 결과를
    /// 입력 매니저로 넘기고 화면에 보일 값을 노출한다.
    /// </summary>
    public class SkydivePadViewModel : System.IDisposable
    {
        // 슬라이더를 이만큼 왼쪽으로 밀면 패러세일이 펴진다. 도구라 반쯤 펼칠 수 없다.

        // 방향키 한 프레임이 손가락을 이만큼 끈 것과 같다(px). 드래그와 같은 경로로 넣어
        // 감속·한계각이 저절로 같아진다.
        private const float KeyLookSpeed = 8f;

        private readonly PlayerInputManager input;
        private readonly CameraController cameraController;
        private readonly IPlayerContext playerContext;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly SkydiveConfig config;
        private readonly SavePadField savePads;
        private readonly CatchTargetField catchTargets;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly ActorRegistry actorRegistry;
        private readonly SkydiveNotices notices = new SkydiveNotices();
        private readonly R3.CompositeDisposable subscriptions = new R3.CompositeDisposable();
        private readonly Subject<SkydiveNotice> noticeSubject = new Subject<SkydiveNotice>();
        private readonly Subject<Unit> flashSubject = new Subject<Unit>();
        private readonly System.Func<int, string> savePadLabel;
        private float sinceFull = 999f;

        //  시험 이음매 — 고리가 따라갈 카메라. 화면(View)이 쓰는 카메라와 같은 것이어야 "화면 오른쪽 위"가 맞다.
        internal System.Func<UnityEngine.Camera> cameraProvider;

        //  정령이 이보다 가까우면 "잡기!"를 띄운다 — 낙하 자세로 2초 안에 닿을 거리쯤.
        private const float CatchHintDistance = 40f;

        private readonly ReactiveProperty<float> staminaRatio = new ReactiveProperty<float>(1f);
        private readonly ReactiveProperty<bool> glideLocked = new ReactiveProperty<bool>(false);
        private readonly ReactiveProperty<bool> gliding = new ReactiveProperty<bool>(false);

        public ReadOnlyReactiveProperty<float> StaminaRatio => staminaRatio;

        /// <summary>패러세일을 못 펴는 중 — 시뮬이 거절하는 조건(탈진이거나 잔고 0, <c>StaminaSystem.TryStartGlide</c>)과 같다.</summary>
        public ReadOnlyReactiveProperty<bool> GlideLocked => glideLocked;

        /// <summary>시뮬에서 패러세일이 실제로 펴져 있다.</summary>
        public ReadOnlyReactiveProperty<bool> Gliding => gliding;

        /// <summary>띄울 알림(저장됨·정령 근처·되돌려짐). 한 번에 하나만 보이는 건 View가 정한다.</summary>
        public Observable<SkydiveNotice> Notices => noticeSubject;

        /// <summary>내 몸이 되돌려졌을 때 한 번 — 하얀 번쩍임용.</summary>
        public Observable<Unit> Flash => flashSubject;

        /// <summary>고리에 채울 비율(0~1).</summary>
        public float RingFill => staminaRatio.Value;
        public bool RingVisible { get; private set; }
        public bool RingWarning { get; private set; }
        public bool RingExhausted { get; private set; }

        public SkydivePadViewModel(PlayerInputManager input, CameraController cameraController,
                                   IPlayerContext playerContext,
                                   GameFramework.World.EntityRegistry entityRegistry,
                                   SkydiveConfig config,
                                   SavePadField savePads,
                                   CatchTargetField catchTargets,
                                   GameFramework.Runner.IRunner runner,
                                   ActorRegistry actorRegistry,
                                   SkydiveRespawnHandler respawnHandler)
        {
            this.actorRegistry = actorRegistry;
            respawnHandler?.Respawned.Subscribe(NotifyRespawn).AddTo(subscriptions);
            this.savePads = savePads;
            this.catchTargets = catchTargets;
            this.runner = runner;
            this.input = input;
            this.cameraController = cameraController;
            this.playerContext = playerContext;
            this.entityRegistry = entityRegistry;
            this.config = config;
            cameraProvider = () => this.cameraController != null && this.cameraController.MainCamera != null
                ? this.cameraController.MainCamera
                : UnityEngine.Camera.main;
            savePadLabel = id => this.savePads.TryGetLabel(id, out string label) ? label : null;
        }

        /// <summary>방향 스틱. 값은 −1~1로 정규화된 것이 들어온다.</summary>
        public void Move(UnityEngine.Vector2 stick)
        {
            // 카메라가 보는 방향 기준으로 돌린다 — 화면에서 위로 밀면 화면 위쪽으로 간다.
            // 식은 GamePadViewModel.PushMovement와 같게 쓴다(같은 개념을 두 어휘로 적지 않는다).
            float yAngle = cameraController.MainCamera.transform.eulerAngles.y;
            var cameraRotation = UnityEngine.Quaternion.Euler(0, yAngle, 0);
            UnityEngine.Vector3 transformed = cameraRotation * new UnityEngine.Vector3(stick.x, 0, stick.y);
            input.SetMovement(transformed.x, transformed.z);
        }

        /// <summary>
        /// WASD로도 같은 방향 이동을 준다. 마우스가 하나뿐인 데스크톱에서는 스틱과 자세 슬라이더를
        /// 동시에 잡을 수 없어서, 이동을 키보드로 빼면 마우스가 슬라이더 전용이 된다.
        /// 안 누르고 있으면 0을 밀어야 몸이 멈춘다(스틱과 같은 held 모델).
        /// 선례: <see cref="GamePadViewModel"/>.FeedKeyboardMove.
        /// </summary>
        public void MoveByKeyboard()
        {
            var dir = UnityEngine.Vector2.zero;
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.wKey.isPressed) { dir.y += 1f; }
                if (keyboard.sKey.isPressed) { dir.y -= 1f; }
                if (keyboard.dKey.isPressed) { dir.x += 1f; }
                if (keyboard.aKey.isPressed) { dir.x -= 1f; }
            }

            // 대각선으로 눌러도 빨라지지 않게 정규화한다 — 스틱은 반지름으로 클램프돼 이미 그렇다.
            Move(dir == UnityEngine.Vector2.zero ? UnityEngine.Vector2.zero : dir.normalized);
        }

        /// <summary>
        /// 자세 슬라이더. −1(완전히 왼쪽)~+1(완전히 오른쪽). 오른쪽이 다이브, 왼쪽이 패러세일이다.
        /// </summary>
        public void Posture(float slider)
        {
            bool glide = PostureGlyphRules.PoseOf(slider) == SkydivePose.Glide;
            // input?.는 입력 매니저 없이 여는 시험용이다.
            input?.SetPosing(true);
            input?.SetGlide(glide);
            input?.SetPosture(slider > 0f ? slider : 0f);
        }

        /// <summary>손을 떼면 낙하 자세로 돌아온다. 스카이다이빙 상태 자체는 착지 전까지 유지된다.</summary>
        public void ReleasePosture()
        {
            input?.SetPosing(false);
            input?.SetGlide(false);
            input?.SetPosture(0f);
        }

        /// <summary>매 프레임 월드에서 읽어 화면 값을 갱신한다(연속 상태는 pull).</summary>
        /// <summary>낙하 속도선 세기(0~1) — 떨어지는 속도로 정한다(<see cref="SkydiveLookRules.SpeedLines"/>).</summary>
        public float SpeedLines { get; private set; }

        public void Notify(SkydiveNotice notice) => noticeSubject.OnNext(notice);

        public void NotifyRespawn(SkydiveRespawnCause cause)
        {
            Notify(notices.Respawned(cause));
            flashSubject.OnNext(Unit.Default);
        }

        //  머리 뼈 찾기는 몸 그림이 바뀔 때만 한다(매 프레임 뼈를 훑지 않게).
        private UnityEngine.GameObject _headVisual;
        private UnityEngine.Transform _headModel;
        private UnityEngine.Transform _headBone;

        /// <summary>내 몸 머리 오른쪽 옆 월드 좌표(화면 기준). 몸 그림이나 카메라가 아직 없으면 false.</summary>
        public bool TryGetRingAnchor(out UnityEngine.Vector3 world)
        {
            world = default;
            if (actorRegistry == null || playerContext == null || string.IsNullOrEmpty(playerContext.entityId)
                || !actorRegistry.TryGet(playerContext.entityId, out var actor) || actor == null
                || actor.visualGameObject == null)
            {
                return false;
            }
            var cam = cameraProvider?.Invoke();
            if (cam == null)
            {
                return false;
            }
            var visual = actor.visualGameObject;
            if (visual != _headVisual || _headModel == null)
            {
                _headVisual = visual;
                _headModel = visual.transform.Find(ChibiRig.ModelChildName) ?? visual.transform;
                _headBone = ChibiLookApplier.FindHead(visual);
            }
            var crown = ChibiHeadSpots.Crown(_headModel, _headBone);
            world = StaminaRingRules.Anchor(crown, cam.transform.right, cam.transform.up);
            return true;
        }

        public void Refresh(float deltaTime)
        {
            var entity = string.IsNullOrEmpty(playerContext.entityId)
                ? null
                : entityRegistry.Get(playerContext.entityId);
            if (entity == null)
            {
                RingVisible = false;
                RingWarning = false;
                RingExhausted = false;
                glideLocked.Value = false;
                this.gliding.Value = false;
                return;
            }

            var stamina = entity.Get<Stamina>();
            if (stamina != null && config.StaminaMax > 0f)
            {
                staminaRatio.Value = stamina.Current / config.StaminaMax;
            }
            sinceFull = staminaRatio.Value < 1f ? 0f : sinceFull + deltaTime;
            bool gliding = entity.Get<LOP.Posture>()?.Gliding ?? false;
            //  쓰러진 동안은 고리가 붙을 Model 정수리가 납작하거나 0 크기다.
            RingVisible = entity.Has<LOP.SkydiveDowned>() == false && StaminaRingRules.Visible(staminaRatio.Value, gliding, sinceFull);
            RingWarning = StaminaRingRules.Warning(staminaRatio.Value);
            RingExhausted = stamina != null && stamina.Exhausted;
            glideLocked.Value = stamina != null && (stamina.Exhausted || stamina.Current <= 0f);
            this.gliding.Value = gliding;

            var velocity = entity.Get<GameFramework.World.Velocity>();
            SpeedLines = velocity == null ? 0f : LOP.SkydiveLookRules.SpeedLines(-velocity.Linear.Y);

            PollNotices(entity);
        }

        private void PollNotices(GameFramework.World.Entity entity)
        {
            var save = entity.Get<LOP.SkydiveServerSave>();
            if (save != null && savePads != null)
            {
                var n = notices.ObserveSave(save.PadId, save.Received,
                    savePadLabel);
                if (n.HasValue) { Notify(n.Value); }
            }

            var near = notices.ObserveCatch(IsCatchNear(entity));
            if (near.HasValue) { Notify(near.Value); }
        }

        //  정령이 가까운가 — 결승 전에만. 정령 자리는 시뮬과 같은 식(틱)으로 구한다.
        private bool IsCatchNear(GameFramework.World.Entity entity)
        {
            if (catchTargets == null || catchTargets.All.Count == 0 || runner?.tickUpdater == null)
            {
                return false;
            }
            if ((entity.Get<LOP.FinishState>()?.Finished ?? false) || (entity.Get<LOP.FinishPlacement>()?.Value ?? 0) > 0)
            {
                return false;
            }
            var me = GameFramework.World.EntityMotionExtensions.GetPosition(entity);
            long tick = runner.tickUpdater.tick;
            foreach (var t in catchTargets.All)
            {
                if (UnityEngine.Vector3.Distance(LOP.CatchTargetGeometry.PositionAt(t, tick), me) <= CatchHintDistance)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>카메라 드래그. 화면에서 끈 거리를 그대로 넘긴다.</summary>
        public void CameraLook(UnityEngine.Vector2 delta) => cameraController.ProcessTouchInput(delta);

        /// <summary>
        /// 데스크톱 편의: 방향키로 카메라. 매 프레임 호출된다.
        /// 카메라를 키로도 받는 이유 — 마우스가 하나뿐인데 패러세일이 홀드라, 활공 중에는
        /// 마우스가 슬라이더에 묶여 화면을 끌 손이 없다.
        /// </summary>
        public void PollKeyboard()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            var look = UnityEngine.Vector2.zero;
            if (keyboard.rightArrowKey.isPressed) { look.x += 1f; }
            if (keyboard.leftArrowKey.isPressed) { look.x -= 1f; }
            if (keyboard.upArrowKey.isPressed) { look.y += 1f; }
            if (keyboard.downArrowKey.isPressed) { look.y -= 1f; }
            if (look != UnityEngine.Vector2.zero)
            {
                CameraLook(look.normalized * KeyLookSpeed);
            }
        }

        public void Dispose()
        {
            staminaRatio.Dispose();
            glideLocked.Dispose();
            gliding.Dispose();
            subscriptions.Dispose();
            noticeSubject.Dispose();
            flashSubject.Dispose();
        }
    }
}
