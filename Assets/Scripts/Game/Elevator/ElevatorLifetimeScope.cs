using LOP.UI;
using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 엘리베이터 정원 초과(클라) 뼈대 — 월드·보정·몸 생성기·동기화 정책만 등록한다. 상태 수신·경기장·조작판 VM, 3D 그림(복도·칸·짐·연출·카메라)까지(HUD는 뒤 태스크).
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
        }
    }
}
