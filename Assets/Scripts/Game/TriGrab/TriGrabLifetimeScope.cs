using LOP.UI;
using MessagePipe;
using Mirror;
using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 삼색 그랩 덩어리(클라) — 피하기와 같은 캐릭터 월드에 걷기 하나(이 모드만 7 m/s). 카드 정체·손·두더지는 서버 상태,
    /// 카드 자리는 서버가 보낸 자리를 원격 몸과 같은 시각으로 보간해 그린다(판정은 서버). 내 손만 쏜 순간 미리 그린다.
    /// </summary>
    public class TriGrabLifetimeScope : GameLifetimeScope
    {
        [SerializeField] private CameraController cameraController;

        //  테스트가 맵을 정해 줄 때만 쓴다. 0이면 방 데이터(IRoomDataStore)에서 읽는다.
        [SerializeField, HideInInspector] private int mapIdOverride;
        private int resolvedMapId = -1;

        // 이 모드는 점수다 — 체력 바는 헷갈린다.
        protected override bool ShowHealthBars => false;

        //  장독 와장창·손바닥 수련은 HUD가 남의 이름·남은 수를 직접 보이고, 내 이름표는 문제를 가린다.
        protected override bool ShowNameplates => !IsBrickWallMap && !IsPalmMap;

        protected override void ConfigureGame(IContainerBuilder builder)
        {
            builder.RegisterComponent(cameraController);

            // DodgeLifetimeScope와 같은 월드 배선 — 보정 핸들러가 구체 LOPWorld를 직접 본다.
            builder.Register<LOPWorld>(c => new LOPWorld(
                c.Resolve<GameFramework.World.EntityRegistry>(),
                c.Resolve<GameFramework.World.WorldEventBuffer>(),
                c.Resolve<MovementSystem>(),
                c.Resolve<AbilitySystem>(),
                c.Resolve<StatusEffectSystem>(),
                c.Resolve<AbilityEffectExecutor>(),
                //  몸끼리는 서로 지나간다 — 이동 sweep은 맵(Default)만 보고, 몸끼리 밀어내기도 하지 않는다.
                //  좁은 길에서 내 예측은 남의 몸을 과거 자리(보간)로 보고 서버는 지금 자리로 봐서, 몸에 막혔다 풀릴 때마다
                //  되감기로 1 m 넘게 튀었다(12-03 판 실측). 서버와 같은 설정이어야 한다.
                new KinematicMoveSystem(c.Resolve<GameFramework.Physics.ICollisionQuery>(), UnityEngine.LayerMask.GetMask("Default")),
                new MotionBridge(UnityEngine.LayerMask.GetMask("Default"), 0, 1f),
                c.Resolve<AbilityActivator>()), Lifetime.Singleton).As<GameFramework.World.IWorld>().AsSelf();
            builder.Register<IServerCorrectionHandler, LOPServerCorrectionHandler>(Lifetime.Singleton);
            builder.Register<CharacterCreator>(Lifetime.Singleton);
            builder.Register<ICharacterCreator>(c => new TriGrabCharacterCreator(
                c.Resolve<CharacterCreator>(), c.Resolve<GameFramework.World.EntityRegistry>()), Lifetime.Singleton);

            // 내 몸만 예측한다 — 남은 보간으로 충분하다(스펙 §6).
            builder.Register<IEntitySyncPolicy>(c =>
                new OwnerPredictedSyncPolicy(() => c.Resolve<IGameDataStore>().userEntityId), Lifetime.Singleton);
            // 외삽 대상이 없어 값은 안 쓰이지만 EntityBinder의 생성자 의존이라 등록은 필요하다.
            builder.Register<IExtrapolationAcceleration, ZeroExtrapolationAcceleration>(Lifetime.Singleton);

            if (IsBrickWallMap)
            {
                ConfigureBrickWall(builder);
            }
            else if (IsPalmMap)
            {
                ConfigurePalm(builder);
            }
            else
            {
                ConfigureRing(builder);
            }

            builder.Register<IRaceStartLook, PlainRaceStartLook>(Lifetime.Singleton);
            builder.Register<RaceStartViewModel>(Lifetime.Transient);
            builder.Register<RaceStartView>(Lifetime.Transient);
            builder.Register<LeaveMatchConfirmViewModel>(Lifetime.Transient);
            builder.Register<LeaveMatchConfirmView>(Lifetime.Transient);
            builder.Register(c => new MatchLeaveRequester(c.Resolve<ISubscriber<LeaveMatchToC>>(),
                message => NetworkClient.Send(new CustomMirrorMessage { payload = message })), Lifetime.Singleton);
        }

        public const int PalmMapId = 27;

        private bool IsBrickWallMap => CurrentMapId == BrickWallSeats.BrickWallMapId;
        private bool IsPalmMap => CurrentMapId == PalmMapId;

        /// <summary>
        /// 이번 판의 맵. 컨테이너를 만들기 전이라 부모(Room) 컨테이너에서 방 데이터를 직접 읽는다.
        /// 읽을 수 없으면 원판(23) — 기존 판이 바뀌지 않게 하는 쪽으로 기운다.
        /// </summary>
        private int CurrentMapId
        {
            get
            {
                if (resolvedMapId < 0)
                {
                    resolvedMapId = mapIdOverride;
                    if (resolvedMapId == 0)
                    {
                        //  부모가 없는 건 단독 구성(시험)뿐이다 — 방 안에서는 늘 Room이 부모다.
                        resolvedMapId = Parent == null ? 0 : MapIdOf(Parent.Container.Resolve<IRoomDataStore>());
                    }
                }
                return resolvedMapId;
            }
        }

        /// <summary>방 데이터에서 이번 판 맵 id. 읽을 수 없으면 0(원판으로 간다) — 조용히 넘기지 않고 에러를 남긴다.</summary>
        public static int MapIdOf(IRoomDataStore store)
        {
            var match = store?.match;
            if (match?.rounds == null || match.rounds.Length == 0)
            {
                Debug.LogError("[TriGrab] 방 데이터에 매치 라운드가 없어 맵을 알 수 없다 — 원판으로 연다");
                return 0;
            }
            return match.rounds[MatchSceneResolver.CurrentRoundIndex(match.rounds.Length)].mapId;
        }

        //  장독 경기장은 내 자리에 맞춰 돌므로 소개 자리도 함께 돈다.
        protected override void RegisterLineupStage(IContainerBuilder builder)
        {
            if (IsBrickWallMap) builder.Register<IMatchLineupStage, BrickWallLineupStage>(Lifetime.Singleton);
            else base.RegisterLineupStage(builder);
        }

        private void ConfigureBrickWall(IContainerBuilder builder)
        {
            //  판이 열리는 때는 서버 Live 상태가 아니라 월드의 출발 틱으로 안다(왕복 시간만큼 먼저 안다).
            builder.Register(c => new BrickWallClientState(c.Resolve<IGameDataStore>(),
                () => c.Resolve<GameFramework.World.IWorld>().GameplayStartTick), Lifetime.Singleton);
            builder.Register(c =>
            {
                var input = c.Resolve<PlayerInputManager>();
                var state = c.Resolve<BrickWallClientState>();
                return new BrickWallSwipeInput(() => input.NextInputTick, yaw => input.SetFire(yaw), state.CanSwipe,
                    () => state.Me != null ? LOP.TriGrab.Brick.BrickAim.QuestionOf(state.Me) : 0);
            }, Lifetime.Singleton);
            builder.Register<BrickWallPredictSystem>(Lifetime.Singleton);
            builder.RegisterEntryPoint<BrickWallStateHandler>();

            //  틱 끝에 문다 — 내 쓸기가 이번 틱 입력 버퍼에 들어간 뒤에 읽는다(ProcessInput은 그보다 앞).
            builder.RegisterBuildCallback(container =>
                container.Resolve<GameFramework.Runner.IRunner>()
                    .RegisterSystem<LOP.Event.LOPRunner.Update.End>(container.Resolve<BrickWallPredictSystem>()));

            builder.RegisterEntryPoint<BrickJarView>().AsSelf();
            builder.RegisterEntryPoint<BrickJarLesson>().AsSelf();
            builder.RegisterEntryPoint<BrickWallCameraRig>().AsSelf();
            builder.RegisterEntryPoint<BrickWallArenaDecor>().AsSelf();
            builder.RegisterEntryPoint<BrickWallAudio>().As<IBrickWallSound>().AsSelf();
            builder.Register<IHaptics>(_ => Haptics.ForThisDevice(), Lifetime.Singleton);
            builder.RegisterEntryPoint<BrickJarHaptics>();
            builder.RegisterEntryPoint<BrickWallAliveFx>().AsSelf();
            builder.RegisterEntryPoint<BrickWallStageLighting>().AsSelf();
            builder.RegisterEntryPoint<BrickWallHudCoordinator>();
            builder.RegisterEntryPoint<BrickWallRecordReporter>().AsSelf();
            builder.Register<BrickWallHudViewModel>(Lifetime.Transient);
            builder.Register<BrickWallHudView>(Lifetime.Transient);
        }

        private void ConfigurePalm(IContainerBuilder builder)
        {
            builder.Register(c => new PalmClientState(c.Resolve<IGameDataStore>(),
                () => c.Resolve<GameFramework.World.IWorld>().GameplayStartTick), Lifetime.Singleton);
            builder.Register(c =>
            {
                var input = c.Resolve<PlayerInputManager>();
                var state = c.Resolve<PalmClientState>();
                return new BrickWallSwipeInput(() => input.NextInputTick, yaw => input.SetFire(yaw), state.CanSwipe);
            }, Lifetime.Singleton);
            builder.Register<PalmPredictSystem>(Lifetime.Singleton);
            builder.RegisterEntryPoint<PalmStateHandler>();

            //  장독 와장창과 같은 까닭으로 틱 끝에 문다.
            builder.RegisterBuildCallback(container =>
                container.Resolve<GameFramework.Runner.IRunner>()
                    .RegisterSystem<LOP.Event.LOPRunner.Update.End>(container.Resolve<PalmPredictSystem>()));

            builder.RegisterEntryPoint<PalmStage>().AsSelf();
            builder.RegisterEntryPoint<PalmAudio>().AsSelf();
            builder.RegisterEntryPoint<BrickWallStageLighting>().AsSelf();
            builder.RegisterEntryPoint<PalmHudCoordinator>();
            builder.RegisterEntryPoint<PalmRecordReporter>().AsSelf();
            builder.Register<PalmHudViewModel>(Lifetime.Transient);
            builder.Register<PalmHudView>(Lifetime.Transient);
        }

        private void ConfigureRing(IContainerBuilder builder)
        {
            builder.Register<TriGrabClientState>(Lifetime.Singleton);
            builder.Register<TriGrabCardTrack>(Lifetime.Singleton);
            builder.Register<TriGrabMyHook>(Lifetime.Singleton);
            builder.Register<TriGrabAim>(Lifetime.Singleton);
            builder.RegisterEntryPoint<TriGrabStateHandler>();

            builder.RegisterEntryPoint<TriGrabCameraFit>().AsSelf();
            builder.RegisterEntryPoint<TriGrabCardsView>().AsSelf();
            builder.RegisterEntryPoint<TriGrabMoleView>().AsSelf();
            builder.RegisterEntryPoint<TriGrabHookView>().AsSelf();
            builder.RegisterEntryPoint<TriGrabRobotView>().AsSelf();
            builder.RegisterEntryPoint<TriGrabOverlayView>().AsSelf();

            builder.RegisterEntryPoint<TriGrabHudCoordinator>();
            builder.Register<TriGrabPadViewModel>(Lifetime.Transient);
            builder.Register<TriGrabPadView>(Lifetime.Transient);
            builder.Register<TriGrabHudViewModel>(Lifetime.Transient);
            builder.Register<TriGrabHudView>(Lifetime.Transient);
        }

        protected override void RegisterViewFactories(
            IObjectResolver container, IWindowManager windowManager, List<IDisposable> sink)
        {
            if (IsPalmMap)
            {
                sink.Add(windowManager.RegisterViewFactory<PalmHudView>(() => container.Resolve<PalmHudView>()));
            }
            else if (!IsBrickWallMap)
            {
                sink.Add(windowManager.RegisterViewFactory<TriGrabPadView>(() => container.Resolve<TriGrabPadView>()));
                sink.Add(windowManager.RegisterViewFactory<TriGrabHudView>(() => container.Resolve<TriGrabHudView>()));
            }
            else
            {
                sink.Add(windowManager.RegisterViewFactory<BrickWallHudView>(() => container.Resolve<BrickWallHudView>()));
            }
            sink.Add(windowManager.RegisterViewFactory<RaceStartView>(() => container.Resolve<RaceStartView>()));
            sink.Add(windowManager.RegisterViewFactory<LeaveMatchConfirmView>(() => container.Resolve<LeaveMatchConfirmView>()));
        }
    }
}
