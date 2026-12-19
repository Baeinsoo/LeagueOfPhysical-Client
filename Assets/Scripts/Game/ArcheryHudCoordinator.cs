using GameFramework;
using LOP.Event.Entity;
using LOP.UI;
using MessagePipe;

namespace LOP
{
    /// <summary>
    /// 내 몸이 생기면 Archery 인게임 화면(조작 패드 + 디버그 HUD)을 연다.
    /// 엔티티 생성과 화면 띄우기를 분리한다 — 화면 교체는 "큰 흐름"이라 코디네이터 책임
    /// (아키텍처 가이드라인 "흐름의 경계"). <see cref="SkydiveHudCoordinator"/>와 같은 짝이다.
    /// </summary>
    public class ArcheryHudCoordinator : MessageHandlerBase
    {
        private readonly IGameDataStore gameDataStore;
        private readonly IWindowManager windowManager;
        private readonly ISubscriber<EntityCreated> entityCreatedSubscriber;
        private readonly ArcheryCourse course;

        private bool _opened;

        public ArcheryHudCoordinator(IGameDataStore gameDataStore, IWindowManager windowManager,
            ISubscriber<EntityCreated> entityCreatedSubscriber, ArcheryCourse course)
        {
            this.gameDataStore = gameDataStore;
            this.windowManager = windowManager;
            this.entityCreatedSubscriber = entityCreatedSubscriber;
            this.course = course;
        }

        protected override void Subscribe() => Track(entityCreatedSubscriber.Subscribe(OnEntityCreated));

        private void OnEntityCreated(EntityCreated entityCreated)
        {
            if (_opened || entityCreated.entityId != gameDataStore.userEntityId)
            {
                return;
            }

            // 조작면을 먼저 열어 Window 밴드 최하단에 깐다(전체화면이라 위 위젯 입력을 막지 않도록).
            windowManager.Open<ArcheryPadView>();
            if (course.IsShootOff)
            {
                windowManager.Open<ArcheryShootOffHudView>();
            }
            else if (course.IsCatapult)
            {
                windowManager.Open<ArcheryCatapultHudView>();
            }
            CommonHudWindows.Open(windowManager);
            _opened = true;
        }
    }
}
