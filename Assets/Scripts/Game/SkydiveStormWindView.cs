using System;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 태풍의 눈 바람을 나뭇잎·종이로 그린다(<see cref="SkydiveStormWindBits"/>). 맵 씬이 비동기로 올라와
    /// 바람 볼륨이 늦게 들어올 수 있어, 볼륨 목록을 1초에 한 번 다시 찾는다(프레임마다 씬 전체를 훑지 않는다).
    /// </summary>
    public class SkydiveStormWindView : ILateTickable, IDisposable
    {
        private readonly GameFramework.Runner.IRunner runner;
        private readonly SkydiveStormWindBits bits;
        private readonly VolumeScan scan = new VolumeScan(() => UnityEngine.Object.FindObjectsByType<WindVolumeVisualizer>(FindObjectsSortMode.None));

        public SkydiveStormWindView(GameFramework.Runner.IRunner runner, IRoomDataStore roomDataStore)
        {
            this.runner = runner;
            bits = new SkydiveStormWindBits(SkydiveLifetimeScope.CurrentMapId(roomDataStore));
        }

        public void LateTick()
        {
            if (!bits.Active || runner?.tickUpdater == null) return;
            double interval = runner.tickUpdater.interval;
            if (interval <= 0d) return;

            // 렌더 틱 = 다른 뷰와 같은 시각(한 틱 뒤). 초로 되돌려 흐름 식에 넣는다.
            double renderTick = (runner.tickUpdater.elapsedTime - interval) / interval;
            bits.Update(scan.Get(UnityEngine.Time.realtimeSinceStartupAsDouble), renderTick * interval);
        }

        public void Dispose() => bits.Dispose();

        /// <summary>찾은 볼륨 목록을 <see cref="Interval"/>초 동안 재사용한다 — 볼륨은 맵이 올라올 때 한 번 생기고 늦게 올 수도 있어 가끔만 다시 찾는다.</summary>
        internal sealed class VolumeScan
        {
            internal const double Interval = 1.0;

            private readonly Func<WindVolumeVisualizer[]> find;
            private WindVolumeVisualizer[] cached = Array.Empty<WindVolumeVisualizer>();
            private double nextScan = double.NegativeInfinity;

            internal VolumeScan(Func<WindVolumeVisualizer[]> find) => this.find = find;

            internal WindVolumeVisualizer[] Get(double now)
            {
                if (now >= nextScan)
                {
                    cached = find() ?? Array.Empty<WindVolumeVisualizer>();
                    nextScan = now + Interval;
                }
                return cached;
            }
        }
    }
}
