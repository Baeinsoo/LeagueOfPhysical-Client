using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 빌린 맵(FlapWangMap)이 올라올 때까지 프레임마다 경기장 콜라이더를 지어 본다. 서버와 같은 코드라 예측이 같은 벽에 부딪힌다.
    /// 성공하면 빌린 맵의 바닥 평면 그림은 끈다(복도는 클라가 따로 그린다).
    /// </summary>
    public sealed class ElevatorArenaBuilder : ITickable
    {
        private readonly LOP.Elevator.ElevatorDoors doors;
        private readonly IObjectResolver resolver;
        private string mapSceneName;

        public ElevatorArenaBuilder(LOP.Elevator.ElevatorDoors doors, IObjectResolver resolver)
        {
            this.doors = doors;
            this.resolver = resolver;
        }

        //  불러온 맵 씬 이름은 현재 맵 행(TbMap)의 씬 경로에서 뽑는다. 데이터가 없는 곳(시험 등)에선 기본 상수.
        private string MapSceneName()
        {
            if (mapSceneName != null) return mapSceneName;
            string scenePath = null;
            if (resolver != null
                && resolver.TryResolve(typeof(IRoomDataStore), out var store)
                && resolver.TryResolve(typeof(LOP.MasterData.LOPMasterData), out var masterData))
            {
                var rounds = ((IRoomDataStore)store).match?.rounds;
                if (rounds != null && rounds.Length > 0)
                {
                    scenePath = ((LOP.MasterData.LOPMasterData)masterData).Tables.TbMap.GetOrDefault(rounds[0].mapId)?.ScenePath;
                }
            }
            return mapSceneName = LOP.Elevator.ElevatorArena.SceneNameFromPath(scenePath);
        }

        public bool Built { get; private set; }

        public void Tick()
        {
            if (Built || !LOP.Elevator.ElevatorArena.Apply(doors, MapSceneName())) return;
            Built = true;

            var map = UnityEngine.SceneManagement.SceneManager.GetSceneByName(MapSceneName());
            foreach (var root in map.GetRootGameObjects())
            {
                if (root.name != LOP.Elevator.ElevatorArena.MapFloorRootName) continue;
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            }
        }
    }
}
