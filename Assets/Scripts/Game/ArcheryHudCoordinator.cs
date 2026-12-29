using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using GameFramework;
using LOP.Event.Entity;
using LOP.UI;
using MessagePipe;
using UnityEngine;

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

        private readonly AppStateMachine appStateMachine;
        private readonly MatchLeaveRequester leaveRequester;

        //  서버가 로비 위치를 비울 시간. 넘기면 그냥 나간다(FlappyHudCoordinator와 같다).
        private static readonly TimeSpan LeaveReplyTimeout = TimeSpan.FromSeconds(3);
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();

        private bool _leaving;
        private bool _opened;

        public ArcheryHudCoordinator(IGameDataStore gameDataStore, IWindowManager windowManager,
            ISubscriber<EntityCreated> entityCreatedSubscriber, ArcheryCourse course,
            AppStateMachine appStateMachine, MatchLeaveRequester leaveRequester)
        {
            this.appStateMachine = appStateMachine;
            this.leaveRequester = leaveRequester;
            this.gameDataStore = gameDataStore;
            this.windowManager = windowManager;
            this.entityCreatedSubscriber = entityCreatedSubscriber;
            this.course = course;
        }

        protected override void Subscribe() => Track(entityCreatedSubscriber.Subscribe(OnEntityCreated));

        public override void Dispose()
        {
            _lifetime.Cancel();
            base.Dispose();
        }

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
                windowManager.Open<ArcheryShootOffHudView>().SetLeaveCallback(() => AskAndLeaveAsync().Forget());
            }
            else if (course.IsCatapult)
            {
                windowManager.Open<ArcheryCatapultHudView>();
            }
            CommonHudWindows.Open(windowManager);
            _opened = true;
        }

        private async UniTaskVoid AskAndLeaveAsync()
        {
            if (_leaving)
            {
                return;
            }
            _leaving = true;

            bool leave = await windowManager.OpenModalAsync<LeaveMatchConfirmView, bool>();
            if (leave == false)
            {
                _leaving = false;
                return;
            }

            //  서버가 로비 위치를 비운 뒤에 로비로 간다 — 먼저 가면 로비가 같은 방으로 다시 들여보낸다.
            bool released = await leaveRequester.RequestAsync(LeaveReplyTimeout, _lifetime.Token);
            if (_lifetime.IsCancellationRequested)
            {
                return;
            }
            if (released == false)
            {
                Debug.LogWarning("[LeaveMatch] 서버가 로비 위치를 비우지 못했다(거절·시간 초과) — 그래도 나간다.");
            }
            appStateMachine.Fire(AppEvent.MatchLeft);
        }
    }
}
