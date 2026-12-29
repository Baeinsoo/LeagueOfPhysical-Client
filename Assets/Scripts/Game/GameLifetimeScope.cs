using GameFramework;
using LOP.UI;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using VContainer;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 게임 씬의 게임 스코프. EnqueueParent(Room)로 로드되면 Room 자식으로 빌드된다.
    /// 게임마다 무엇이 달라지는지는 파생 스코프가 <see cref="ConfigureGame"/>에서 정한다.
    /// </summary>
    public abstract class GameLifetimeScope : LifetimeScope
    {
        [SerializeField, FormerlySerializedAs("gameEngine")] protected LOPRunner runner;

        // 전역 WindowManager에 이 스코프가 기여한 View 팩토리 핸들(OnDestroy에서 해제).
        private readonly List<IDisposable> viewRegistrations = new List<IDisposable>();

        /// <summary>머리 위 체력 바를 띄우나. 목숨으로 가는 모드는 끈다.</summary>
        protected virtual bool ShowHealthBars => true;

        /// <summary>머리 위 이름표(이름·칭호·배너·레벨)를 띄우나. 몸이 있는 모든 모드에서 켠다 — HP바와 별개.</summary>
        protected virtual bool ShowNameplates => true;

        /// <summary>내 머리 위에도 이름표를 띄우나. 1인칭 모드는 끈다.</summary>
        protected virtual bool ShowOwnNameplate => true;

        /// <summary>판 도중 끊김·재접속을 위쪽 토스트로 알리나. 자기 방식(자막 등)이 있는 모드는 끈다.</summary>
        protected virtual bool AnnouncePresenceWithToast => true;

        protected override void Configure(IContainerBuilder builder)
        {
            new GameplayInstaller().Install(builder);
            // 모든 게임 스코프가 여기를 지나므로 등록이 빠지는 스코프가 없다(메모리 new-ctor-dependency-misses-a-scope).
            builder.RegisterInstance(new CharacterDecorationSettings(ShowHealthBars, ShowNameplates, ShowOwnNameplate));
            builder.RegisterInstance(new PresenceDisplaySettings(AnnouncePresenceWithToast));

            // runner은 게임 서비스에 의존하므로 부모(Room)가 아닌 이 컨테이너에서 주입돼야 한다.
            // AsSelf는 LOP 전용 진입점(EndMatch 등)을 쓰는 소비자를 위한 것 — IRunner에는 없는 API다.
            builder.RegisterComponent(runner).As<GameFramework.Runner.IRunner>().AsSelf();

            builder.Register<MatchLineupState>(Lifetime.Singleton);
            builder.RegisterEntryPoint<MatchLineupDirector>();
            builder.Register<MatchLineupViewModel>(Lifetime.Transient);
            builder.Register<MatchLineupView>(Lifetime.Transient);
            RegisterLineupStage(builder);

            ConfigureGame(builder);

            builder.RegisterBuildCallback(container =>
            {
                container.InjectSceneObjects(gameObject.scene);
                SceneManager.sceneLoaded += OnSceneLoaded;

                // 전역 WindowManager에 게임 스코프 View 팩토리 기여: Open<T>가 게임 스코프 resolver로 생성 → IPlayerContext 주입.
                var windowManager = container.Resolve<IWindowManager>();
                viewRegistrations.Add(windowManager.RegisterViewFactory<DebugHudView>(() => container.Resolve<DebugHudView>()));
                viewRegistrations.Add(windowManager.RegisterViewFactory<NetworkIndicatorView>(() => container.Resolve<NetworkIndicatorView>()));
                viewRegistrations.Add(windowManager.RegisterViewFactory<PresenceToastView>(() => container.Resolve<PresenceToastView>()));
                viewRegistrations.Add(windowManager.RegisterViewFactory<MatchLineupView>(() => container.Resolve<MatchLineupView>()));
                RegisterViewFactories(container, windowManager, viewRegistrations);

                //  연결 경고는 모든 게임에 똑같이 — 모드 HUD 코디네이터에 맡기면 새 모드나 몸 없는 관전 경로에서 빠진다(PR #174 리뷰 #6).
                //  스코프가 사라질 때 위 팩토리 해제가 창도 닫는다.
                windowManager.Open<NetworkIndicatorView>();
            });
        }

        /// <summary>선수 소개 자리. 맵에 따라 정해 둔 자리를 쓰고, 경기장 크기나 팀을 따지는 게임만 바꾼다.</summary>
        protected virtual void RegisterLineupStage(IContainerBuilder builder)
        {
            builder.Register<IMatchLineupStage>(c =>
            {
                var rounds = c.Resolve<IRoomDataStore>().match?.rounds;
                int mapId = rounds == null || rounds.Length == 0 ? 0 : rounds[MatchSceneResolver.CurrentRoundIndex(rounds.Length)].mapId;
                return new MapLineupStage(c.Resolve<CameraController>().MainCamera, LineupSpots.For(mapId));
            }, Lifetime.Singleton);
        }

        /// <summary>이 게임에서만 쓰는 등록 — 월드, 플레이어 몸 생성기, 게임 UI 등.</summary>
        protected abstract void ConfigureGame(IContainerBuilder builder);

        /// <summary>이 게임에서만 여는 화면의 View 팩토리를 sink에 담는다(담긴 것은 스코프가 알아서 해제한다).</summary>
        protected virtual void RegisterViewFactories(
            IObjectResolver container, IWindowManager windowManager, List<IDisposable> sink)
        {
        }

        protected override void OnDestroy()
        {
            // 팩토리 해제 + 열린 View Close (base가 컨테이너를 dispose하기 전에).
            foreach (var registration in viewRegistrations)
            {
                registration?.Dispose();
            }
            viewRegistrations.Clear();

            SceneManager.sceneLoaded -= OnSceneLoaded;
            base.OnDestroy();
        }

        // Factory가 additive 로드하는 맵 씬도 이 컨테이너로 주입한다.
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // 자기 씬은 빌드 콜백에서 이미 주입했다. (자기 씬 Awake 중 구독해 자기 sceneLoaded도 수신됨)
            if (scene == gameObject.scene)
            {
                Debug.Log($"[GameLifetimeScope] Skip re-injecting own scene '{scene.name}'; already injected in build callback.");
                return;
            }

            Container.InjectSceneObjects(scene);
        }
    }
}
