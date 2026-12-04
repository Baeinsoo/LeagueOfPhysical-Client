using UnityEngine;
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

        public ElevatorArenaBuilder(LOP.Elevator.ElevatorDoors doors)
        {
            this.doors = doors;
        }

        public bool Built { get; private set; }

        public void Tick()
        {
            if (Built || !LOP.Elevator.ElevatorArena.Apply(doors)) return;
            Built = true;

            var map = UnityEngine.SceneManagement.SceneManager.GetSceneByName(LOP.Elevator.ElevatorArena.MapSceneName);
            foreach (var root in map.GetRootGameObjects())
            {
                if (root.name != LOP.Elevator.ElevatorArena.MapFloorRootName) continue;
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            }
        }
    }
}
