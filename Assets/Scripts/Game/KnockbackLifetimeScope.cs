using System;
using System.Collections.Generic;
using LOP.UI;
using MessagePipe;
using Mirror;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace LOP
{
    /// <summary>Knockback 덩어리(클라) — 칸 바닥 위를 걷는 몸들. 내 몸만 예측하고 남은 보간한다.</summary>
    public class KnockbackLifetimeScope : GameLifetimeScope
    {
        [SerializeField] private CameraController cameraController;

        // 이 모드는 체력 바가 의미가 없다 — 떨어지면 탈락이다.
        protected override bool ShowHealthBars => false;

        // 공용 이름표(레벨·띠·칭호) 대신 KnockbackDamageLabel이 이름·위험도·배지를 함께 그린다.
        protected override bool ShowNameplates => false;

        protected override void ConfigureGame(IContainerBuilder builder)
        {
            builder.RegisterComponent(cameraController);

            builder.Register<KnockbackConfigProvider>(Lifetime.Singleton);
            builder.Register<KnockbackConfig>(c => c.Resolve<KnockbackConfigProvider>().Get(), Lifetime.Singleton);
            builder.Register<KnockbackMatchMode>(c => c.Resolve<KnockbackConfigProvider>().GetMatchMode(), Lifetime.Singleton);
            builder.Register<KnockbackTheme>(c => c.Resolve<KnockbackConfigProvider>().Theme(), Lifetime.Singleton);

            RegisterWorld(builder);

            builder.Register<ICharacterCreator, KnockbackPlayerCreator>(Lifetime.Singleton);

            // 내 몸만 예측한다 — 남은 보간으로 충분하다.
            // 내 몸 보정은 0.2초 녹인다: 맞음을 예측해도 서버와 어긋나면(남의 몸이 먼저 막음 등) 되감아 옮겨지는데,
            // 업계 서버 권위 게임처럼 150~250ms에 녹여 순간이동으로 안 보이게 한다(§3.3.2). 크게 어긋나면 바로 옮긴다.
            builder.Register<IEntitySyncPolicy>(c =>
                new OwnerPredictedSyncPolicy(() => c.Resolve<IGameDataStore>().userEntityId, localCorrectionSmoothTime: 0.2f),
                Lifetime.Singleton);

            // 위치 말고도 날림 여부·피해 %를 서버 결과에 맞춘다.
            builder.Register<IServerCorrectionHandler>(
                c => new KnockbackServerCorrectionHandler(c.Resolve<KnockbackWorld>()), Lifetime.Singleton);
            builder.Register<IExtrapolationAcceleration, ZeroExtrapolationAcceleration>(Lifetime.Singleton);

            // 서버가 알려 주는 판 상태와 남의 발사·맞음. 상태는 칸·원·라벨·조작판이 함께 읽는다.
            builder.Register<KnockbackClientState>(Lifetime.Singleton);
            builder.RegisterEntryPoint<KnockbackStateHandler>();
            builder.RegisterEntryPoint<KnockbackRemoteShotHandler>();
            builder.RegisterEntryPoint<KnockbackFxSource>().AsSelf();
            builder.RegisterEntryPoint<KnockbackBurstFx>().AsSelf();
            builder.RegisterEntryPoint<KnockbackCameraShake>().AsSelf();
            builder.RegisterEntryPoint<KnockbackPopWords>().AsSelf();
            builder.Register<KnockbackScreenGlow>(Lifetime.Singleton);
            builder.RegisterEntryPoint<KnockbackJuice>().AsSelf();
            builder.RegisterEntryPoint<KnockbackHazardFx>();
            builder.RegisterEntryPoint<KnockbackBumpFx>();
            builder.RegisterEntryPoint<KnockbackMatchEnd>().AsSelf();
            builder.RegisterEntryPoint<KnockbackKoJuice>();
            builder.RegisterEntryPoint<KnockbackIntroCamera>();
            builder.Register<MatchLineupState>(Lifetime.Singleton);
            builder.Register<IMatchLineupStage, KnockbackLineupStage>(Lifetime.Singleton);
            builder.RegisterEntryPoint<MatchLineupDirector>();
            builder.Register<MatchLineupViewModel>(Lifetime.Transient);
            builder.Register<MatchLineupView>(Lifetime.Transient);
            builder.RegisterEntryPoint<KnockbackRecordReporter>();
            builder.Register<KnockbackAudio>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();

            builder.RegisterEntryPoint<KnockbackBackdropView>();
            builder.RegisterEntryPoint<KnockbackFloorView>();
            builder.RegisterEntryPoint<KnockbackPillarView>();
            builder.RegisterEntryPoint<KnockbackGloveModel>().AsSelf();
            builder.RegisterEntryPoint<KnockbackShotView>();
            builder.RegisterEntryPoint<KnockbackCrateView>();
            builder.RegisterEntryPoint<KnockbackBlastView>();
            builder.RegisterEntryPoint<KnockbackCapsuleView>();
            builder.RegisterEntryPoint<KnockbackItemModelLibrary>().AsSelf();
            builder.RegisterEntryPoint<KnockbackItemView>();
            builder.RegisterEntryPoint<KnockbackShieldBubbleView>();
            builder.RegisterEntryPoint<KnockbackSuperView>();
            builder.RegisterEntryPoint<KnockbackZoneView>();
            builder.RegisterEntryPoint<KnockbackDamageLabel>();
            builder.RegisterEntryPoint<KnockbackTeamRingView>();
            builder.RegisterEntryPoint<KnockbackSelfRingView>();
            builder.RegisterEntryPoint<KnockbackFlightFxView>();
            builder.RegisterEntryPoint<KnockbackRunFxView>();
            builder.RegisterEntryPoint<KnockbackThrowFxView>();
            builder.RegisterEntryPoint<KnockbackFallFxView>();
            builder.RegisterEntryPoint<KnockbackLimitOutView>();
            builder.Register<LOP.UI.KnockbackAimState>(Lifetime.Singleton);
            builder.Register<IHaptics>(_ => Haptics.ForThisDevice(), Lifetime.Singleton);
            builder.RegisterEntryPoint<KnockbackAimIndicatorView>();
            builder.Register<KnockbackSpectate>(Lifetime.Singleton).As<ISpectateTargets>().AsSelf();
            builder.RegisterEntryPoint<KnockbackKoBroadcaster>().AsSelf();
            builder.RegisterEntryPoint<KnockbackFinishCamera>().AsSelf();
            builder.RegisterEntryPoint<KnockbackHudCoordinator>();
            builder.Register<KnockbackPadViewModel>(Lifetime.Transient);
            builder.Register<KnockbackPadView>(Lifetime.Transient);
            builder.Register<KnockbackOffscreenMarkers>(Lifetime.Singleton);
            builder.Register<KnockbackHudViewModel>(Lifetime.Transient);
            builder.Register<KnockbackHudView>(Lifetime.Transient);
            builder.Register<IRaceStartLook, KnockbackRaceStartLook>(Lifetime.Singleton);
            builder.Register<RaceStartViewModel>(Lifetime.Transient);
            builder.Register<RaceStartView>(Lifetime.Transient);
            builder.Register<RaceEliminatedView>(Lifetime.Transient);
            builder.Register<RaceSpectateViewModel>(Lifetime.Transient);
            builder.Register<RaceSpectateView>(Lifetime.Transient);
            builder.Register<LeaveMatchConfirmViewModel>(Lifetime.Transient);
            builder.Register<LeaveMatchConfirmView>(Lifetime.Transient);
            builder.Register(c => new MatchLeaveRequester(c.Resolve<ISubscriber<LeaveMatchToC>>(),
                message => NetworkClient.Send(new CustomMirrorMessage { payload = message })), Lifetime.Singleton);
        }

        /// <summary>
        /// 월드와 월드가 쓰는 시스템을 등록한다. 설정(KnockbackConfig·KnockbackMatchMode)과 공용 서비스는 부르는 쪽이 등록한다.
        /// 시험이 실제 배선을 지나도록 따로 뺐다.
        /// </summary>
        public static void RegisterWorld(IContainerBuilder builder)
        {
            // 바닥은 월드와 이동 시스템이 같은 한 개를 나눠 쓴다.
            builder.Register<KnockbackFloor>(c => c.Resolve<KnockbackConfig>().CreateFloor(), Lifetime.Singleton);
            builder.Register<KnockbackMoveSystem>(c => c.Resolve<KnockbackConfig>().CreateMoveSystem(
                c.Resolve<KnockbackFloor>(),
                c.Resolve<GameFramework.Physics.ICollisionQuery>(),
                LayerMask.GetMask("Default", "Character")), Lifetime.Singleton);

            builder.Register(c => new KnockbackFireSystem(c.Resolve<KnockbackConfig>()), Lifetime.Singleton);
            builder.Register(c => new BodyCollisionSystem(
                BodySizes.CharacterRadius, BodySizes.CharacterHeight,
                c.Resolve<KnockbackConfig>().BodyRestitution, new UnityEngine.Vector3(1, 0, 1)), Lifetime.Singleton);

            builder.Register(c => new KnockbackPillars(c.Resolve<KnockbackConfig>().Pillars, c.Resolve<KnockbackFloor>(), c.Resolve<IMatchSeed>()), Lifetime.Singleton);
            //  IDisposable이라 스코프가 끝날 때 컨테이너가 기둥 몸(GameObject)을 지운다.
            builder.Register(c => new KnockbackPillarColliders(c.Resolve<KnockbackPillars>()), Lifetime.Singleton);

            builder.Register<KnockbackWorld>(c => new KnockbackWorld(
                c.Resolve<GameFramework.World.EntityRegistry>(),
                c.Resolve<GameFramework.World.WorldEventBuffer>(),
                c.Resolve<KnockbackMoveSystem>(),
                c.Resolve<GameFramework.World.IMotionBridge>(),
                c.Resolve<KnockbackFloor>(),
                c.Resolve<KnockbackFireSystem>(),
                c.Resolve<BodyCollisionSystem>(),
                c.Resolve<KnockbackConfig>(),
                c.Resolve<KnockbackPillars>(),
                c.Resolve<KnockbackPillarColliders>(),
                //  클라만 켠다 — 서버 스코프는 이 인자를 주지 않는다.
                OwnHitPrediction(c)), Lifetime.Singleton)
                .As<GameFramework.World.IWorld>().AsSelf();
        }

        //  내 몸이 남의 탄에 맞는 것을 서버와 같은 식으로 미리 넣는다(§3.3.2). 같은 팀 탄은 지나가고,
        //  팀전에서 팀을 아직 모르면 예측하지 않는다. 내 팀은 다른 화면처럼 옛 몸 id까지 보고 기억한다.
        private static KnockbackOwnHitPrediction OwnHitPrediction(IObjectResolver c)
        {
            var state = c.Resolve<KnockbackClientState>();
            var store = c.Resolve<IGameDataStore>();
            return new KnockbackOwnHitPrediction(
                id => id != null && id == store.userEntityId ? state.MyTeamOf(store.userEntityId, store.formerEntityId) : state.TeamOf(id),
                c.Resolve<KnockbackMatchMode>().IsTeam);
        }

        protected override void RegisterViewFactories(
            IObjectResolver container, IWindowManager windowManager, List<IDisposable> sink)
        {
            sink.Add(windowManager.RegisterViewFactory<KnockbackPadView>(() => container.Resolve<KnockbackPadView>()));
            sink.Add(windowManager.RegisterViewFactory<KnockbackHudView>(() => container.Resolve<KnockbackHudView>()));
            sink.Add(windowManager.RegisterViewFactory<RaceStartView>(() => container.Resolve<RaceStartView>()));
            sink.Add(windowManager.RegisterViewFactory<MatchLineupView>(() => container.Resolve<MatchLineupView>()));
            sink.Add(windowManager.RegisterViewFactory<RaceEliminatedView>(() => container.Resolve<RaceEliminatedView>()));
            sink.Add(windowManager.RegisterViewFactory<RaceSpectateView>(() => container.Resolve<RaceSpectateView>()));
            sink.Add(windowManager.RegisterViewFactory<LeaveMatchConfirmView>(() => container.Resolve<LeaveMatchConfirmView>()));
        }
    }
}
