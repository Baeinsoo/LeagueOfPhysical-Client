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
    /// 엘리베이터 정원 초과(클라) 뼈대 — 월드·보정·몸 생성기·동기화 정책만 등록한다. 상태 수신·경기장·조작판 VM, 3D 그림(복도·칸·짐·연출·카메라), 조작판·HUD·나가기까지.
    /// </summary>
    public class ElevatorLifetimeScope : GameLifetimeScope
    {
        [SerializeField] private CameraController cameraController;

        protected override bool ShowHealthBars => false;

        protected override void ConfigureGame(IContainerBuilder builder)
        {
            builder.RegisterComponent(cameraController);

            builder.Register<LOP.Elevator.ElevatorDoors>(Lifetime.Singleton);
            builder.Register<ElevatorWorld>(Lifetime.Singleton)
                .As<GameFramework.World.IWorld>().As<LOPWorld>().AsSelf();
            builder.Register<IServerCorrectionHandler, LOPServerCorrectionHandler>(Lifetime.Singleton);
            builder.Register<CharacterCreator>(Lifetime.Singleton);
            builder.Register<ICharacterCreator>(c => new ElevatorCharacterCreator(
                c.Resolve<CharacterCreator>(), c.Resolve<GameFramework.World.EntityRegistry>()), Lifetime.Singleton);

            builder.Register<ElevatorClientState>(Lifetime.Singleton);
            builder.RegisterEntryPoint<ElevatorStateHandler>();
            builder.RegisterEntryPoint<ElevatorArenaBuilder>().AsSelf();
            builder.RegisterEntryPoint<ElevatorMovementFilter>().AsSelf();
            builder.Register<ElevatorPadViewModel>(Lifetime.Transient);

            builder.RegisterEntryPoint<ElevatorHudCoordinator>().AsSelf();
            builder.Register<ElevatorPadView>(Lifetime.Transient);
            builder.Register<ElevatorHudViewModel>(Lifetime.Transient);
            builder.Register<ElevatorHudView>(Lifetime.Transient);
            builder.Register<IRaceStartLook, PlainRaceStartLook>(Lifetime.Singleton);
            builder.Register<RaceStartViewModel>(Lifetime.Transient);
            builder.Register<RaceStartView>(Lifetime.Transient);
            builder.Register<LeaveMatchConfirmViewModel>(Lifetime.Transient);
            builder.Register<LeaveMatchConfirmView>(Lifetime.Transient);
            builder.Register(c => new MatchLeaveRequester(c.Resolve<ISubscriber<LeaveMatchToC>>(),
                message => NetworkClient.Send(new CustomMirrorMessage { payload = message })), Lifetime.Singleton);

            builder.Register<ElevatorBodyLookup>(Lifetime.Singleton);
            builder.RegisterEntryPoint<ElevatorCameraFit>().AsSelf();
            builder.RegisterEntryPoint<ElevatorHallView>().AsSelf();
            builder.RegisterEntryPoint<ElevatorBoxView>().AsSelf();
            builder.RegisterEntryPoint<ElevatorFxView>().AsSelf();

            builder.Register<IEntitySyncPolicy>(c =>
                new OwnerPredictedSyncPolicy(() => c.Resolve<IGameDataStore>().userEntityId), Lifetime.Singleton);
            builder.Register<IExtrapolationAcceleration, ZeroExtrapolationAcceleration>(Lifetime.Singleton);
        }

        protected override void RegisterViewFactories(
            IObjectResolver container, IWindowManager windowManager, List<IDisposable> sink)
        {
            sink.Add(windowManager.RegisterViewFactory<ElevatorPadView>(() => container.Resolve<ElevatorPadView>()));
            sink.Add(windowManager.RegisterViewFactory<ElevatorHudView>(() => container.Resolve<ElevatorHudView>()));
            sink.Add(windowManager.RegisterViewFactory<RaceStartView>(() => container.Resolve<RaceStartView>()));
            sink.Add(windowManager.RegisterViewFactory<LeaveMatchConfirmView>(() => container.Resolve<LeaveMatchConfirmView>()));
        }
    }
}
