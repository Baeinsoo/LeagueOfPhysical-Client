using Cysharp.Threading.Tasks;
using GameFramework;
using LOP.Event.Entity;
using LOP.UI;
using MessagePipe;
using System;
using System.Threading;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 내 몸이 생기면 장독 와장창 HUD(카운트다운 포함)·디버그 HUD를 연다. HUD의 [나가기]는 확인을 받고 서버가 로비 위치를
    /// 비운 뒤 로비로 간다(원판 <see cref="TriGrabHudCoordinator"/>와 같은 흐름).
    /// </summary>
    public class BrickWallHudCoordinator : MessageHandlerBase
    {
        private static readonly TimeSpan LeaveReplyTimeout = TimeSpan.FromSeconds(3);

        private readonly IGameDataStore gameDataStore;
        private readonly IWindowManager windowManager;
        private readonly ISubscriber<EntityCreated> entityCreatedSubscriber;
        private readonly AppStateMachine appStateMachine;
        private readonly MatchLeaveRequester leaveRequester;
        private BrickWallHudView hud;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private bool opened;
        private bool leaving;

        public BrickWallHudCoordinator(IGameDataStore gameDataStore, IWindowManager windowManager,
            ISubscriber<EntityCreated> entityCreatedSubscriber, AppStateMachine appStateMachine,
            MatchLeaveRequester leaveRequester)
        {
            this.gameDataStore = gameDataStore;
            this.windowManager = windowManager;
            this.entityCreatedSubscriber = entityCreatedSubscriber;
            this.appStateMachine = appStateMachine;
            this.leaveRequester = leaveRequester;
        }

        protected override void Subscribe() => Track(entityCreatedSubscriber.Subscribe(OnEntityCreated));

        public override void Dispose()
        {
            lifetime.Cancel();
            base.Dispose();
        }

        private void OnEntityCreated(EntityCreated entityCreated)
        {
            if (opened || entityCreated.entityId != gameDataStore.userEntityId) return;
            var hud = windowManager.Open<BrickWallHudView>();
            this.hud = hud;
            hud?.SetLeaveCallback(() => AskAndLeaveAsync().Forget());
            CommonHudWindows.Open(windowManager);
            //  카운트다운(3·2·1·쾅!)과 대기 인원은 장독 와장창 HUD가 직접 그린다 — 공용 카운트다운 창을 또 열면 겹친다.
            opened = true;
        }

        private async UniTaskVoid AskAndLeaveAsync()
        {
            if (leaving) return;
            leaving = true;
            hud?.SetKeyboardBlocked(true);
            bool leave = await windowManager.OpenModalAsync<LeaveMatchConfirmView, bool>();
            if (leave == false)
            {
                leaving = false;
                hud?.SetKeyboardBlocked(false);
                return;
            }
            bool released = await leaveRequester.RequestAsync(LeaveReplyTimeout, lifetime.Token);
            if (lifetime.IsCancellationRequested) return;
            if (released == false)
            {
                Debug.LogWarning("[LeaveMatch] 서버가 로비 위치를 비우지 못했다(거절·시간 초과) — 그래도 나간다.");
            }
            appStateMachine.Fire(AppEvent.MatchLeft);
        }
    }
}
