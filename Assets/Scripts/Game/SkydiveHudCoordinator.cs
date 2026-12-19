using Cysharp.Threading.Tasks;
using GameFramework;
using System;
using System.Threading;
using LOP.Event.Entity;
using LOP.UI;
using MessagePipe;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 스카이다이브 인게임 화면을 여닫는다(<see cref="CardRushHudCoordinator"/>와 같은 흐름). 내 몸이 생기면 조작판·정보 HUD·
    /// 카운트다운을 열고, 서버가 내 착지를 확정하면(등수가 오면) 조작판을 닫고 "완주"와 관전 조작면을 띄운다.
    /// 매 틱 관전 대상을 새로 고르고, 남을 보게 되면 카메라를 그 몸으로 옮긴다. 탈락 흐름은 없다.
    /// </summary>
    public class SkydiveHudCoordinator : MessageHandlerBase, ITickable
    {
        private readonly IGameDataStore gameDataStore;
        private readonly IWindowManager windowManager;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly ISubscriber<EntityCreated> entityCreatedSubscriber;
        private readonly ISubscriber<MatchEndedToC> matchEndedSubscriber;
        private readonly ISpectateTargets spectate;
        private readonly AppStateMachine appStateMachine;
        private readonly MatchLeaveRequester leaveRequester;
        private readonly ActorRegistry actorRegistry;
        private readonly CameraController cameraController;

        //  서버가 로비 위치를 비울 시간. 넘기면 그냥 나간다(Flappy와 같은 값).
        private static readonly TimeSpan LeaveReplyTimeout = TimeSpan.FromSeconds(3);
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();

        private bool _opened;
        private bool _matchEnded;
        private bool _leaving;
        //  카메라가 지금 따라가는 몸. 처음엔 내 몸(씬 코디네이터가 이미 잡았다)이라 다시 SetTarget하지 않는다.
        private string _cameraTargetId;
        private SkydivePadView _pad;
        private RaceSpectateView _spectateView;

        public SkydiveHudCoordinator(IGameDataStore gameDataStore, IWindowManager windowManager,
            GameFramework.World.EntityRegistry entityRegistry,
            ISubscriber<EntityCreated> entityCreatedSubscriber,
            ISubscriber<MatchEndedToC> matchEndedSubscriber,
            ISpectateTargets spectate,
            AppStateMachine appStateMachine,
            MatchLeaveRequester leaveRequester,
            ActorRegistry actorRegistry,
            CameraController cameraController)
        {
            this.actorRegistry = actorRegistry;
            this.cameraController = cameraController;
            this.gameDataStore = gameDataStore;
            this.windowManager = windowManager;
            this.entityRegistry = entityRegistry;
            this.entityCreatedSubscriber = entityCreatedSubscriber;
            this.matchEndedSubscriber = matchEndedSubscriber;
            this.spectate = spectate;
            this.appStateMachine = appStateMachine;
            this.leaveRequester = leaveRequester;
        }

        protected override void Subscribe()
        {
            Track(entityCreatedSubscriber.Subscribe(OnEntityCreated));
            Track(matchEndedSubscriber.Subscribe(_ => _matchEnded = true));
        }

        /// <summary>
        /// 완주 화면으로 넘어갈 때인가. 판이 이미 끝났으면(결과 화면이 뜬다) 겹쳐 띄우지 않고,
        /// 조작판이 없으면(아직 안 열렸거나 이미 넘어갔다) 다시 하지 않는다.
        /// </summary>
        public static bool ShouldEnterFinish(bool matchEnded, bool padOpen, bool mineFinished)
            => matchEnded == false && padOpen && mineFinished;

        //  완주는 알림이 오지 않는다 — 매 틱 바뀌는 상태(FinishState)라 여기서 확인한다.
        public void Tick()
        {
            //  관전 대상 고르기는 한 곳에서만 돌린다 — 두 곳에서 부르면 결승 뒤 머무는 시간이 두 배 빨리 흐른다.
            spectate.Refresh();
            UpdateFinish();
            UpdateCamera();
        }

        //  SetTarget은 지금 카메라 위치로 거리·각도를 다시 잡으므로 대상이 바뀔 때만 부른다.
        private void UpdateCamera()
        {
            string current = spectate.Current;
            if (current == null || cameraController == null)
            {
                return;
            }
            if (_cameraTargetId == null && current == gameDataStore.userEntityId)
            {
                _cameraTargetId = current;
                return;
            }
            if (current == _cameraTargetId)
            {
                return;
            }

            var visual = actorRegistry.Get(current)?.visualGameObject;
            if (visual == null)
            {
                return;   // 아직 몸이 안 붙었다 — 다음 틱에 다시 본다
            }

            _cameraTargetId = current;
            cameraController.SetTarget(visual.transform);
        }

        //  서버 등수(FinishPlacement > 0)만 본다. 예측한 결승으로 닫으면 보정이 되돌릴 때 조작판이 없어 다시 움직일 길이 없고,
        //  예측 결승까지 같이 요구하면 예측이 정령을 놓친 판에서 영영 안 닫힌다(결승 틱은 스냅에 안 실려 바로잡히지 않는다).
        private void UpdateFinish()
        {
            //  GameInfo(내 몸 id)가 오기 전에도 틱은 돈다 — null 키로 찾으면 레지스트리가 예외를 던진다.
            if (string.IsNullOrEmpty(gameDataStore.userEntityId))
            {
                return;
            }
            var mine = entityRegistry.Get(gameDataStore.userEntityId);
            bool finished = (mine?.Get<FinishPlacement>()?.Value ?? 0) > 0;
            if (ShouldEnterFinish(_matchEnded, _pad != null, finished) == false)
            {
                return;
            }

            windowManager.Close(_pad);
            _pad = null;
            windowManager.Open<RaceFinishView>();
            OpenSpectate();
        }

        private void OnEntityCreated(EntityCreated entityCreated)
        {
            if (_opened || entityCreated.entityId != gameDataStore.userEntityId)
            {
                return;
            }
            //  조작면을 먼저 열어 Window 밴드 맨 아래에 깐다(전체화면이라 위 위젯 입력을 막지 않게).
            _pad = windowManager.Open<SkydivePadView>();
            windowManager.Open<RaceHudView>();
            CommonHudWindows.Open(windowManager);
            windowManager.Open<RaceStartView>();   // 출발 전 대기·카운트다운
            _opened = true;
        }

        private void OpenSpectate()
        {
            if (_spectateView != null)
            {
                return;
            }
            _spectateView = windowManager.Open<RaceSpectateView>();
            _spectateView.SetLeaveCallback(() => AskAndLeaveAsync().Forget());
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

        public override void Dispose()
        {
            _lifetime.Cancel();
            base.Dispose();
        }
    }
}
