using System;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 태풍의 눈 바람을 나뭇잎·종이로 그린다(<see cref="SkydiveStormWindBits"/>). 맵 씬이 비동기로 올라와
    /// 바람 볼륨이 늦게 들어올 수 있어, 아직 안 지은 볼륨을 프레임마다 훑어 한 번씩 짓는다.
    /// </summary>
    public class SkydiveStormWindView : ILateTickable, IDisposable
    {
        private readonly GameFramework.Runner.IRunner runner;
        private readonly SkydiveStormWindBits bits;

        public SkydiveStormWindView(GameFramework.Runner.IRunner runner, IRoomDataStore roomDataStore)
        {
            this.runner = runner;
            bits = new SkydiveStormWindBits(SkydiveLifetimeScope.CurrentMapId(roomDataStore));
        }

        public void LateTick()
        {
            if (!bits.Active) return;
            double interval = runner.tickUpdater.interval;
            if (interval <= 0d) return;

            // 렌더 틱 = 다른 뷰와 같은 시각(한 틱 뒤). 초로 되돌려 흐름 식에 넣는다.
            double renderTick = (runner.tickUpdater.elapsedTime - interval) / interval;
            var visualizers = UnityEngine.Object.FindObjectsByType<WindVolumeVisualizer>(FindObjectsSortMode.None);
            bits.Update(visualizers, renderTick * interval);
        }

        public void Dispose() => bits.Dispose();
    }
}
