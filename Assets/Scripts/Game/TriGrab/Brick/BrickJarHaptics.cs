using System;
using VContainer.Unity;

namespace LOP
{
    /// <summary>내가 여러 층을 터뜨리거나 큰 장독을 깨는 순간 손에 주는 진동. 한 층씩 깰 때는 울리지 않는다 — 터질 때만 특별하게.</summary>
    public sealed class BrickJarHaptics : IStartable, IDisposable
    {
        private readonly BrickJarView view;
        private readonly IHaptics haptics;

        public BrickJarHaptics(BrickJarView view, IHaptics haptics)
        {
            this.view = view;
            this.haptics = haptics;
        }

        public void Start() => view.Happened += OnHappened;

        public void Dispose() => view.Happened -= OnHappened;

        private void OnHappened(BrickJarEvent e)
        {
            var pulse = PulseOf(e);
            if (pulse != HapticPulse.None) haptics.Play(pulse);
        }

        public static HapticPulse PulseOf(in BrickJarEvent e)
        {
            if (!e.Mine) return HapticPulse.None;
            if (e.Kind == BrickJarHappening.BigBreak) return HapticPulse.Heavy;
            if (e.Kind != BrickJarHappening.Break || e.Tier <= 0) return HapticPulse.None;
            return e.Tier == 1 ? HapticPulse.Medium : HapticPulse.Heavy;
        }
    }
}
