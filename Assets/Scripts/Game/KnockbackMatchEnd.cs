using System;
using VContainer;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 판 끝 신호를 한 번만 낸다. 마지막 장외(<see cref="KnockbackKoBroadcaster.Finished"/>)로 끝나든, 시간 상한으로 끝나든.
    /// 장외 알림은 서버의 끝 유예 동안 또 올 수 있고, 시간으로 끝나면 장외 알림이 아예 없다.
    /// 시간 끝은 서버와 같은 규칙(출발 틱 뒤 상한 틱을 넘김)으로 클라 틱에서 잰다 — 클라가 앞서 달리므로
    /// 서버의 끝 통보(결과 기록 확정)보다 먼저 온다.
    /// </summary>
    public sealed class KnockbackMatchEnd : IStartable, ITickable, IDisposable
    {
        private readonly KnockbackKoBroadcaster broadcaster;
        private readonly MatchStartState start;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly KnockbackConfig config;

        public event Action Ended;
        public bool HasEnded { get; private set; }

        public KnockbackMatchEnd() { }

        [Inject]
        public KnockbackMatchEnd(KnockbackKoBroadcaster broadcaster, MatchStartState start, GameFramework.Runner.IRunner runner,
                                 KnockbackConfig config)
        {
            this.broadcaster = broadcaster;
            this.start = start;
            this.runner = runner;
            this.config = config;
        }

        /// <summary>서버 LOPRunner와 같은 규칙: 출발했고 (틱 − 출발 틱) &gt; 상한. 상한 0이면 시간으로 안 끝난다.</summary>
        public static bool TimedOut(long tick, long startTick, long durationTicks)
            => durationTicks > 0 && startTick != long.MaxValue && tick >= startTick && tick - startTick > durationTicks;

        public void Signal()
        {
            if (HasEnded) return;
            HasEnded = true;
            Ended?.Invoke();
        }

        public void Start()
        {
            if (broadcaster != null) broadcaster.Finished += OnFinished;
        }

        private void OnFinished(UnityEngine.Vector3? _) => Signal();

        public void Tick()
        {
            var ticker = runner?.tickUpdater;
            if (HasEnded || ticker == null || config == null) return;
            if (TimedOut(ticker.tick, start.StartTick.CurrentValue, config.MatchDurationTicks((float)ticker.interval))) Signal();
        }

        public void Dispose()
        {
            if (broadcaster != null) broadcaster.Finished -= OnFinished;
        }
    }
}
