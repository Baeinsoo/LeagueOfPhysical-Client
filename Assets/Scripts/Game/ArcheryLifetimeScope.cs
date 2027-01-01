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
    /// <summary>Archery 덩어리(클라) — 제자리에 선 사수들, 남도 굴려서 남의 화살도 보인다.</summary>
    public class ArcheryLifetimeScope : GameLifetimeScope
    {
        private const float TickInterval = 0.02f;

        [SerializeField] private CameraController cameraController;
        //  투석기 축제 소품. 비어 있으면 표적이 회색 도형으로 그려진다(슬라이스 1 모양).
        [SerializeField] private ArcheryFestivalKit festivalKit;
        //  조준·카메라·과녁 연출 숫자. 비어 있으면 코드에 적힌 기본값이다.
        [SerializeField] private ArcheryFeelSettings feelSettings;

        //  1인칭이라 내 이름표가 과녁 앞을 가린다.
        protected override bool ShowOwnNameplate => false;

        //  절벽 양궁은 이름을 결과 화면에서만 HUD가 남은 칸과 함께 쓴다.
        protected override bool ShowNameplates => CurrentMapId != CliffSetsMapId && CurrentMapId != CliffOneShotMapId;

        private const int CliffOneShotMapId = 7;
        private const int CliffSetsMapId = 28;

        //  컨테이너를 만들기 전이라 부모(Room)에서 방 데이터를 직접 읽는다. 못 읽으면 0(이름표를 켠 채 간다).
        private int CurrentMapId
        {
            get
            {
                var rounds = Parent == null ? null : Parent.Container.Resolve<IRoomDataStore>()?.match?.rounds;
                return rounds == null || rounds.Length == 0
                    ? 0 : rounds[MatchSceneResolver.CurrentRoundIndex(rounds.Length)].mapId;
            }
        }

        protected override void ConfigureGame(IContainerBuilder builder)
        {
            builder.RegisterInstance(festivalKit != null ? festivalKit : ScriptableObject.CreateInstance<ArcheryFestivalKit>());
            builder.RegisterInstance(feelSettings != null ? feelSettings : ScriptableObject.CreateInstance<ArcheryFeelSettings>());
            builder.Register<ArcheryConfigProvider>(Lifetime.Singleton);
            builder.Register<ArcheryConfig>(c => c.Resolve<ArcheryConfigProvider>().Get(), Lifetime.Singleton);
            builder.Register<ArcheryConsumed>(Lifetime.Singleton);
            //  내 화살이 과녁 어디에 몇 점으로 꽂혔나 — 화면이 기록판과 "+10"을 그리는 데 읽는다.
            builder.Register<ArcheryImpactLog>(Lifetime.Singleton);
            //  화살이 과녁·땅·관중석에 꽂혔다는 알림 — 관중·닭·해설이 듣는다.
            builder.Register<ArcheryArrowLandings>(Lifetime.Singleton);
            //  손 진동. 폰(안드로이드)만 실제로 울리고 에디터·데스크톱은 아무것도 안 하는 것이 끼워진다.
            //  쏠 때는 조작 패드가, 내 적중은 ArcheryHitHandler가 부른다.
            builder.Register<IHaptics>(_ => Haptics.ForThisDevice(), Lifetime.Singleton);
            builder.Register<ArcheryHaptics>(Lifetime.Singleton);

            //  과녁이 언제 어디 서는지를 정하는 한 곳. 명단은 매치 시작 시점의 것을 그대로 쓴다 —
            //  중간에 나간 사람이 있어도 과녁 주인이 밀리지 않게(스펙 6.2절).
            builder.Register<ArcheryCourse>(c => new ArcheryCourse(
                c.Resolve<ArcheryConfig>(),
                c.Resolve<IMatchSeed>(),
                c.Resolve<IRoomDataStore>().match.playerList,
                TickInterval), Lifetime.Singleton);

            builder.RegisterComponent(cameraController);

            builder.Register<ArcheryAimSystem>(Lifetime.Singleton);
            builder.Register<ArcheryWorld>(c => new ArcheryWorld(
                c.Resolve<GameFramework.World.EntityRegistry>(),
                c.Resolve<GameFramework.World.WorldEventBuffer>(),
                c.Resolve<ArcheryAimSystem>(),
                c.Resolve<ArcheryCourse>(),
                TickInterval,
                //  사수가 자기 사대 안에서 걷는다. 실제로 도는지는 데이터가 정한다
                //  (코스의 걷는 속도가 0이면 한 줄도 안 돈다 — 원형 맵이 그렇다).
                c.Resolve<MovementSystem>(),
                c.Resolve<KinematicMoveSystem>(),
                c.Resolve<GameFramework.World.IMotionBridge>()), Lifetime.Singleton)
                .As<GameFramework.World.IWorld>().AsSelf();

            builder.Register<ICharacterCreator, ArcheryPlayerCreator>(Lifetime.Singleton);

            // 남도 굴린다 — 서버가 되뿌린 남의 입력이 남의 활을 같은 규칙으로 당기게 한다.
            builder.Register<IEntitySyncPolicy, CharactersPredictedSyncPolicy>(Lifetime.Singleton);

            // 스냅에서 위치 말고 맞춰야 할 게 없다(판치기와 같은 사정) — 그래도 EntityBinder가 굴리는
            // Reconciler의 생성자 의존이라 등록은 필요하다.
            builder.Register<IServerCorrectionHandler, NoServerCorrection>(Lifetime.Singleton);

            // 이 게임엔 외삽 대상이 없다(정책이 Extrapolated를 절대 안 준다) — 그래도 EntityBinder의
            // 생성자 의존이라 등록은 필요하다. 값은 쓰이지 않는다.
            builder.Register<IExtrapolationAcceleration, ZeroExtrapolationAcceleration>(Lifetime.Singleton);

            //  화살이 과녁에 꽂히는 순간은 틱마다 찾는다 — 서버의 ArcheryHitSystem과 같은 모양이다.
            //  프레임마다 찾으면 프레임 레이트에 따라 구간이 벌어져 기기마다 다르게 보인다.
            builder.Register(c => new ArcheryArrowStickSystem(
                c.Resolve<ArcheryWorld>(),
                c.Resolve<ArcheryCourse>(),
                c.Resolve<ArcheryConsumed>(),
                TickInterval), Lifetime.Singleton);

            builder.RegisterEntryPoint<ArcheryAimView>().AsSelf();
            //  지난 라운드 결과·10점 시각 — 결과 패널과 캐릭터 리액션이 같이 읽는다.
            builder.RegisterEntryPoint<ArcheryShootOffResultTracker>().AsSelf();
            //  한 발 승부에서만 일한다(사거리·원형 맵에선 공용 사대가 없어 아무것도 안 한다).
            builder.RegisterEntryPoint<ArcheryShootOffReactionView>().AsSelf();
            //  절벽 양궁 — 발판이 몇 칸 남았는지(board), 모두의 지금 자세(cast), 그 그림·소리, 남의 화살 공개.
            builder.Register(c =>
            {
                var tracker = c.Resolve<ArcheryShootOffResultTracker>();
                var clock = c.Resolve<GameFramework.Runner.IRunner>();
                return new ArcheryPlankBoard(c.Resolve<ArcheryCourse>(), c.Resolve<GameFramework.World.EntityRegistry>(), tracker,
                                             c.Resolve<PlayerPresenceStore>(),
                                             () => clock.tickUpdater != null && clock.tickUpdater.interval > 0d
                                                   && tracker.IsShowing(clock.tickUpdater.elapsedTime / clock.tickUpdater.interval - 1d) == false);
            }, Lifetime.Singleton);
            builder.Register<ArcheryPlankCast>(Lifetime.Singleton);
            builder.RegisterEntryPoint<ArcheryPlankView>().AsSelf();
            builder.RegisterEntryPoint<ArcheryPlankSound>();
            builder.RegisterEntryPoint<ArcheryRevealView>().AsSelf();
            //  사대 한 줄 코스 카메라 — 투석기는 당기는 동안만 1인칭, 절벽 양궁은 쏠 때까지 늘 1인칭.
            builder.RegisterEntryPoint<ArcheryShootOffCameraRig>().AsSelf();
            builder.RegisterEntryPoint<ArcheryBowView>().AsSelf();   // 내 화면에만 보이는 활과 손
            builder.RegisterEntryPoint<ArcheryAudio>().As<IArcherySound>();
            builder.RegisterEntryPoint<ArcherySoundDirector>().AsSelf();
            //  한 발 승부·투석기 관중석(다른 모드에선 아무것도 안 만든다).
            builder.RegisterEntryPoint<ArcheryCrowdView>().AsSelf();
            //  새 룩(슬라이스 2): 한 발 승부 치비 표정·애니, 활쏘기 원경·하늘.
            builder.RegisterEntryPoint<ArcheryComicFxView>().AsSelf();   // 머리 옆 만화 그림(치비 놀람 표정의 출처)
            builder.RegisterEntryPoint<ArcheryCutInFreeze>().AsSelf();   // 정색 컷인 동안 화면 흑백 정지
            builder.RegisterEntryPoint<ArcheryChibiView>().AsSelf();
            builder.RegisterEntryPoint<ArcheryScenery>().AsSelf();
            builder.RegisterEntryPoint<ArcheryAtmosphere>().AsSelf();
            //  한 발 승부 과녁 위 바람 깃발.
            builder.RegisterEntryPoint<ArcheryTargetFlagView>().AsSelf();
            //  정해진 라운드에 과녁 뒤를 지나가는 닭.
            builder.RegisterEntryPoint<ArcheryChickenView>().AsSelf();
            builder.RegisterEntryPoint<ArcheryArrowView>().AsSelf();
            builder.RegisterEntryPoint<ArcheryTargetView>().AsSelf();
            builder.RegisterEntryPoint<ArcheryCatapultHitFxView>().AsSelf();   // 투석기 표적이 맞으면 표적마다 다르게 터진다
            builder.Register<ArcheryTargetWobble>(Lifetime.Singleton);
            builder.Register<ArcheryTargetClock>(Lifetime.Singleton);
            builder.RegisterEntryPoint<ArcheryShootOffHitView>().AsSelf();   // 절벽 양궁: 과녁이 휘청이고 점수가 크게 뜬다
            builder.Register<ArcheryShouts>(Lifetime.Singleton);
            builder.RegisterEntryPoint<ArcheryAppleManView>().AsSelf();   // 머리에 사과를 인 스턴트 선수
            builder.RegisterEntryPoint<ArcheryCatapultSpawnPopView>().AsSelf();   // 표적이 나오는 자리의 "뿅"(투석기 없이 — 3차)
            builder.RegisterEntryPoint<ArcheryRemoteShotHandler>();
            builder.RegisterEntryPoint<ArcheryHitHandler>();
            builder.RegisterEntryPoint<ArcheryStateHandler>();

            builder.RegisterEntryPoint<ArcheryHudCoordinator>();
            builder.Register<ArcheryPadViewModel>(Lifetime.Transient).As<IArcheryPadViewModel>();
            builder.Register<ArcheryPadView>(Lifetime.Transient);
            builder.Register<ArcheryShootOffHudViewModel>(Lifetime.Transient);
            builder.Register<ArcheryShootOffHudView>(Lifetime.Transient);
            builder.Register<ArcheryCatapultHudViewModel>(Lifetime.Transient);
            builder.Register<ArcheryCatapultHudView>(Lifetime.Transient);
            builder.Register<LeaveMatchConfirmViewModel>(Lifetime.Transient);
            builder.Register<LeaveMatchConfirmView>(Lifetime.Transient);
            builder.Register(c => new MatchLeaveRequester(c.Resolve<ISubscriber<LeaveMatchToC>>(),
                message => NetworkClient.Send(new CustomMirrorMessage { payload = message })), Lifetime.Singleton);

            //  화살이 생긴 *뒤*에 봐야 하므로 world.Tick 다음인 End에 문다(서버와 같은 자리).
            builder.RegisterBuildCallback(container =>
            {
                runner.RegisterSystem<LOP.Event.LOPRunner.Update.End>(
                    container.Resolve<ArcheryArrowStickSystem>());
            });
        }

        protected override void RegisterViewFactories(
            IObjectResolver container, IWindowManager windowManager, List<IDisposable> sink)
        {
            sink.Add(windowManager.RegisterViewFactory<ArcheryPadView>(
                () => container.Resolve<ArcheryPadView>()));
            sink.Add(windowManager.RegisterViewFactory<ArcheryShootOffHudView>(
                () => container.Resolve<ArcheryShootOffHudView>()));
            sink.Add(windowManager.RegisterViewFactory<ArcheryCatapultHudView>(
                () => container.Resolve<ArcheryCatapultHudView>()));
            sink.Add(windowManager.RegisterViewFactory<LeaveMatchConfirmView>(
                () => container.Resolve<LeaveMatchConfirmView>()));
        }
    }
}
