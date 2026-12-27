using R3;
using System;

namespace LOP.UI
{
    /// <summary>
    /// 매치 진입 로딩 화면의 표시 여부를 계산하는 VM.
    /// 백엔드 유저 위치(GameRoom 여부)와 게임 라이브 사실을 조합해 IsLoading을 파생한다.
    /// 어떤 View도 직접 바인딩하지 않고, MatchLoadingCoordinator가 구독해 창을 여닫는다.
    /// </summary>
    public sealed class MatchLoadingViewModel : IDisposable
    {
        private readonly ReactiveProperty<bool> _isLoading = new(false);
        //  처음부터 걸려 있다 — 재접속이면 입구 씬에서 이미 방에 있는데, 방 입장은 늘 로비의 출전 연출이 풀어 준다.
        //  (로비가 내려가면 연출 지휘가 풀고, 다음 로비가 생기면 다시 건다.)
        private bool _holdForRunOut = true;
        private readonly IDisposable _subscription;

        private bool _inGameRoom;   // 위치 관찰 결과
        private bool _holdForLineup;   // 선수 소개의 첫 장면이 준비될 때까지 덮어 둔다
        private bool _gameLive;     // 게임 씬이 보고한 사실 — 시작했거나 이미 끝나 더 기다릴 것이 없다

        /// <summary>로딩 창을 여닫는 근거. 코디네이터가 구독한다.</summary>
        public ReadOnlyReactiveProperty<bool> IsLoading => _isLoading;

        public MatchLoadingViewModel(IUserLocationService userLocationService)
        {
            _subscription = userLocationService.UserLocation.Subscribe(OnUserLocation);
        }

        private void OnUserLocation(UserLocation userLocation)
        {
            _inGameRoom = userLocation.location == Location.GameRoom;
            // 룸을 벗어나면(연결 실패로 로비 복귀 등) 다음 매치를 위해 gameLive를 리셋한다.
            if (!_inGameRoom) { _gameLive = false; _holdForLineup = false; }
            Recompute();
        }

        /// <summary>게임 씬이 러너 상태가 바뀔 때마다 보고한다. 시작하거나 끝나면 로딩판을 내린다.</summary>
        public void OnGameStateChanged(GameFramework.Runner.RunnerState state)
        {
            //  재접속 직후 판이 끝나면 Playing 없이 바로 GameOver가 온다. 위치는 경기 중에 다시 묻지 않아
            //  GameRoom 그대로라, 끝을 "더 기다릴 것 없음"으로 치지 않으면 로딩판이 결과 화면을 덮은 채 남는다.
            if (state != GameFramework.Runner.RunnerState.Playing && state != GameFramework.Runner.RunnerState.GameOver) return;
            _gameLive = true;
            if (state == GameFramework.Runner.RunnerState.GameOver) _holdForLineup = false;
            Recompute();
        }

        /// <summary>같은 판에 다시 들어간다 — 게임이 다시 뜰 때까지 로딩판을 띄운다.</summary>
        public void NotifyGameNotLive()
        {
            _gameLive = false;
            Recompute();
        }

        /// <summary>출전 연출이 덮을 동안 로딩판을 미룬다. 로비가 생길 때 걸고, 연출이 하얀 빛에 닿으면 푼다.</summary>
        public void HoldForRunOut() { _holdForRunOut = true; Recompute(); }

        public void ReleaseRunOut() { _holdForRunOut = false; Recompute(); }

        /// <summary>경기가 떠도 선수 소개가 나올 때까지 로딩판을 둔다 — 그 사이에 경기 화면이 번쩍 보이지 않게.</summary>
        public void HoldForLineup() { _holdForLineup = true; Recompute(); }

        public void ReleaseLineup() { _holdForLineup = false; Recompute(); }

        private void Recompute() => _isLoading.Value = _inGameRoom && !_holdForRunOut && (!_gameLive || _holdForLineup);

        public void Dispose()
        {
            _subscription.Dispose();
            _isLoading.Dispose();
        }
    }
}
