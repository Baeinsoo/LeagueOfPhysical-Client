using LOP.UI;
using Mirror;
using MessagePipe;
using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace LOP
{
    /// <summary>Skydive 덩어리(클라) — 떨어지는 월드, 남도 예측하되 스냅샷 권위로 자세를 맞춘다.</summary>
    public class SkydiveLifetimeScope : GameLifetimeScope
    {
        /// <summary>내 몸인가 — 내 id는 월드가 만들어진 뒤에 정해지므로 물을 때마다 읽는다.</summary>
        internal static Predicate<GameFramework.World.Entity> MineOnly(IGameDataStore store)
            => entity => entity.Id == store.userEntityId;

        [SerializeField] private CameraController cameraController;

        protected override bool ShowHealthBars => false;
        //  다른 레이스 모드(플래피·카드러시)처럼 이름표는 "상대 이름 보기" 설정을 켰을 때만.
        protected override bool ShowNameplates => FlappyDisplayPrefs.ShowOpponentNames;

        protected override void ConfigureGame(IContainerBuilder builder)
        {
            builder.RegisterComponent(cameraController);

            builder.Register<SkydiveConfigProvider>(Lifetime.Singleton);
            builder.Register<SkydiveConfig>(c => c.Resolve<SkydiveConfigProvider>().Get(), Lifetime.Singleton);

            builder.Register<SkydiveMoveSystem>(Lifetime.Singleton);
            //  몸개그 장애물(구름 쿠션·먹구름·갈매기·상승 기류) — 시제품이라 배치는 맵 씬이 아니라 공용 코드 표에서 맵 id로 고른다.
            //  클·서가 같은 맵 id로 같은 표를 써야 예측이 권위와 갈리지 않는다.
            builder.Register(c => StormHazardLayout.ForMap(CurrentMapId(c.Resolve<IRoomDataStore>())), Lifetime.Singleton);
            builder.Register<StormHazardSystem>(Lifetime.Singleton);
            builder.Register<StaminaSystem>(Lifetime.Singleton);
            // 맵 씬의 WindVolume 마커가 맵 로드 시 여기에 자기를 넣는다.
            builder.Register<WindField>(Lifetime.Singleton);
            builder.Register<WindDriftSystem>(Lifetime.Singleton);
            //  아래로 떨어지므로 y가 작아지는 방향이다. 마커가 없는 맵을 위해 지면 높이를 폴백으로 준다.
            builder.Register(c => new FinishLineBounds(
                FinishAxis.Y, c.Resolve<SkydiveConfig>().GroundY), Lifetime.Singleton);
            builder.Register(c => new FinishSystem(
                c.Resolve<FinishLineBounds>(), FinishAxis.Y, increasing: false), Lifetime.Singleton);

            // 맵 씬의 LaserVolume 마커가 맵 로드 시 여기에 자기를 넣는다. 클라는 레이저를 판정하지
            // 않지만, 마커의 [Inject]가 이걸 요구하므로 등록이 없으면 씬 주입이 그 자리에서 끊긴다.
            // 맵 씬의 CheckpointMarker가 맵 로드 시 여기에 자기를 넣는다. 클라는 부활을 판정하지 않지만
            // 표식의 [Inject]가 이걸 요구하므로 등록이 없으면 씬 주입이 그 자리에서 끊긴다.
            builder.Register<CheckpointField>(Lifetime.Singleton);
            // 맵 씬의 SavePad도 마찬가지 — 게다가 클라는 저장을 자기 예측 캐릭터에 돌려 표시한다(부활은 서버).
            builder.Register<SavePadField>(Lifetime.Singleton);
            // 도는 원판·날개·조리개 — 시뮬이 정수 틱으로 세우고, SkydiveObstacleView가 프레임마다 소수 틱으로 그린다.
            builder.Register<ObstacleField>(Lifetime.Singleton);
            // 별 조각(StarVolume) — 클라도 같은 식으로 결승을 예측하고, 가까우면 "잡기!"를 띄운다.
            builder.Register<CatchTargetField>(Lifetime.Singleton);
            //  맵 씬의 RetryVolume이 여기에 들어온다 — 판정은 서버만 하지만 표식은 클·서 같은 씬이라 둘 다 등록해야 주입이 된다.
            builder.Register<RetryField>(Lifetime.Singleton);
            builder.Register<LaserField>(Lifetime.Singleton);
            // 맵 씬의 DoorVolume 마커도 마찬가지다 — 클라는 문 판정을 하지 않지만, 마커의
            // [Inject]가 이걸 요구하므로 등록이 없으면 씬 주입이 그 자리에서 끊긴다.
            builder.Register<DoorField>(Lifetime.Singleton);
            //  전 축으로 밀린다 — 사람이 옆으로도 밀려나는 게임이다(Flappy는 세로만).
            //  값은 서버와 반드시 같아야 한다. 다르면 예측이 권위와 갈려 러버밴딩이 난다.
            builder.Register(c => new BodyCollisionSystem(
                c.Resolve<SkydiveConfig>().BodyRadius,
                c.Resolve<SkydiveConfig>().BodyHeight,
                c.Resolve<SkydiveConfig>().Restitution,
                Vector3.one), Lifetime.Singleton);
            builder.Register<SkydiveWorld>(c => new SkydiveWorld(
                c.Resolve<GameFramework.World.EntityRegistry>(),
                c.Resolve<GameFramework.World.WorldEventBuffer>(),
                c.Resolve<SkydiveMoveSystem>(),
                c.Resolve<StaminaSystem>(),
                c.Resolve<WindDriftSystem>(),
                c.Resolve<FinishSystem>(),
                c.Resolve<WindField>(),
                c.Resolve<DoorField>(),
                c.Resolve<BodyCollisionSystem>(),
                c.Resolve<SkydiveConfig>(),
                c.Resolve<GameFramework.Physics.ICollisionQuery>(),
                c.Resolve<GameFramework.World.IMotionBridge>(),
                // sweep이 볼 것은 맵 지오메트리뿐이다. 몸의 물리 콜라이더는 Character 레이어에
                // 있으므로(PhysicsBodyFactory), 이 마스크에 Character가 없는 한 사람끼리는 안 걸린다.
                // 사람끼리 부딪히는 것은 위에서 등록한 BodyCollisionSystem이 이동 뒤 별도 단계로 처리한다.
                LayerMask.GetMask("Default"),
                c.Resolve<SavePadField>(),
                c.Resolve<ObstacleField>(),
                c.Resolve<CatchTargetField>(),
                c.Resolve<StormHazardField>(),
                c.Resolve<StormHazardSystem>(),
                lasers: c.Resolve<LaserField>(),
                //  착지 반죽을 내 화면이 바로 건다 — 다시 떨어지기에 걸리는 몸은 서버처럼 뺀다.
                retries: c.Resolve<RetryField>(),
                //  단 내 몸만(착지·레이저·셔터 모두). 남의 죽음은 입력을 늦게 알아 틀릴 수 있어 서버 확정을 받아 보인다(스펙 §8.5·§8.7).
                decidesDown: MineOnly(c.Resolve<IGameDataStore>())), Lifetime.Singleton)
                .As<GameFramework.World.IWorld>().AsSelf();

            //  레이저를 그린다. 판정과 같은 식에 같은 틱을 넣으므로 그림과 판정이 어긋나지 않는다.
            builder.RegisterEntryPoint<SkydiveLaserView>().AsSelf();
            builder.RegisterEntryPoint<SkydiveSavePadView>().AsSelf();
            builder.RegisterEntryPoint<SkydiveObstacleView>().AsSelf();

            //  시뮬은 50Hz인데 화면은 더 빨라, 틱 자세만 쓰면 문이 계단처럼 떤다.
            builder.RegisterEntryPoint<SkydiveDoorView>().AsSelf();


            builder.Register<ICharacterCreator, SkydivePlayerCreator>(Lifetime.Singleton);

            // 남의 자세가 이제 EntitySnap(PostureAxis/Gliding/Stamina)으로 스냅샷 권위 채널을
            // 타고 온다 — 남을 예측하며 굴려도(InputBuffer가 없어 마지막 값을 유지하는 것 자체가
            // 곧 외삽) 그 "마지막 값"을 매 스냅마다 서버로 눌러 주므로 서버와 어긋나지 않는다.
            // 그래서 플레이어끼리 부딪히는 충돌(스펙 §4.1)을 위해 남도 예측 대상으로 되돌린다.
            builder.Register<IEntitySyncPolicy, CharactersPredictedSyncPolicy>(Lifetime.Singleton);
            builder.Register<IServerCorrectionHandler, SkydiveServerCorrectionHandler>(Lifetime.Singleton);

            // 이 게임엔 외삽 대상이 없다(정책이 Extrapolated를 절대 안 준다) — 그래도 EntityBinder의
            // 생성자 의존이라 등록은 필요하다. 값은 쓰이지 않는다.
            builder.Register<IExtrapolationAcceleration, ZeroExtrapolationAcceleration>(Lifetime.Singleton);

            //  관전 대상(카메라·관전 화면이 같은 답을 봐야 해서 싱글턴)과 공용 경기 화면 일체 — 카드 러시와 같은 구성. 탈락 화면은 없다.
            builder.Register<SkydiveSpectate>(Lifetime.Singleton).As<ISpectateTargets>().AsSelf();
            //  배경음은 끄고 효과음만 — IFlappyAudio로도 풀린다(진입점은 구현 인터페이스로 등록된다).
            builder.RegisterEntryPoint<SkydiveRaceAudio>().AsSelf();
            builder.Register<IRaceStartLook, PlainRaceStartLook>(Lifetime.Singleton);
            builder.Register<RaceStartViewModel>(Lifetime.Transient);
            builder.Register<RaceStartView>(Lifetime.Transient);
            builder.Register<RaceFinishViewModel>(Lifetime.Transient);
            builder.Register<RaceFinishView>(Lifetime.Transient);
            builder.Register<RaceSpectateViewModel>(Lifetime.Transient);
            builder.Register<RaceSpectateView>(Lifetime.Transient);
            builder.Register<LeaveMatchConfirmViewModel>(Lifetime.Transient);
            builder.Register<LeaveMatchConfirmView>(Lifetime.Transient);
            builder.Register(c => new MatchLeaveRequester(c.Resolve<ISubscriber<LeaveMatchToC>>(),
                message => NetworkClient.Send(new CustomMirrorMessage { payload = message })), Lifetime.Singleton);
            builder.Register<IRaceHudSource, SkydiveRaceHudSource>(Lifetime.Singleton);
            builder.Register<RaceHudViewModel>(Lifetime.Transient);
            builder.Register<RaceHudView>(Lifetime.Transient);
            builder.RegisterEntryPoint<SkydiveHudCoordinator>().AsSelf();
            builder.RegisterEntryPoint<SkydiveRespawnHandler>().AsSelf();
            builder.RegisterEntryPoint<SkydiveAtmosphere>().AsSelf();
            builder.RegisterEntryPoint<SkydiveChibiView>().AsSelf();
            builder.RegisterEntryPoint<SkydiveGliderModel>().AsSelf();
            builder.RegisterEntryPoint<SkydiveGliderView>().AsSelf();
            builder.RegisterEntryPoint<SkydiveDownedView>().AsSelf();
            builder.RegisterEntryPoint<SkydiveLightningView>().AsSelf();
            //  몸개그 장애물 그림·몸 연출·큰 지형물 잔해 옷(시제품).
            builder.RegisterEntryPoint<SkydiveStormView>().AsSelf();
            builder.RegisterEntryPoint<SkydiveStormWindView>().AsSelf();
            builder.RegisterEntryPoint<SkydiveSeeThrough>().AsSelf();
            builder.Register<LOP.UI.SkydivePadViewModel>(Lifetime.Transient);
            builder.Register<LOP.UI.SkydivePadView>(Lifetime.Transient);
        }

        protected override void RegisterViewFactories(
            IObjectResolver container, IWindowManager windowManager, List<IDisposable> sink)
        {
            sink.Add(windowManager.RegisterViewFactory<LOP.UI.SkydivePadView>(
                () => container.Resolve<LOP.UI.SkydivePadView>()));
            sink.Add(windowManager.RegisterViewFactory<RaceHudView>(() => container.Resolve<RaceHudView>()));
            sink.Add(windowManager.RegisterViewFactory<RaceStartView>(() => container.Resolve<RaceStartView>()));
            sink.Add(windowManager.RegisterViewFactory<RaceFinishView>(() => container.Resolve<RaceFinishView>()));
            sink.Add(windowManager.RegisterViewFactory<RaceSpectateView>(() => container.Resolve<RaceSpectateView>()));
            sink.Add(windowManager.RegisterViewFactory<LeaveMatchConfirmView>(() => container.Resolve<LeaveMatchConfirmView>()));
        }

        internal static int CurrentMapId(IRoomDataStore roomDataStore)
        {
            var rounds = roomDataStore.match?.rounds;
            if (rounds == null || rounds.Length == 0)
            {
                return 0;
            }
            return rounds[MatchSceneResolver.CurrentRoundIndex(rounds.Length)].mapId;
        }
    }
}
