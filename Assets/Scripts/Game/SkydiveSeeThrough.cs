using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 이미 지나간(내 몸보다 위에 있는) 장애물을 점 무늬로 비워 앞을 가리지 않게 한다.
    /// 카메라가 위에서 내려다보므로 방금 지난 물건이 카메라와 나 사이에 끼기 때문이다.
    ///
    /// 실제로 비우는 일은 <c>LOP/Toon</c> 셰이더가 한다. 여기는 켜고 끄기와 내 높이만 매 프레임
    /// 셰이더 전역 값으로 건넨다. 그림만 바뀌고 판정은 그대로다.
    /// </summary>
    public class SkydiveSeeThrough : VContainer.Unity.ILateTickable, System.IDisposable
    {
        internal static readonly int OnId = Shader.PropertyToID("_LOPSeeThroughOn");
        internal static readonly int YId = Shader.PropertyToID("_LOPSeeThroughY");

        private readonly IPlayerContext playerContext;
        private readonly GameFramework.World.EntityRegistry entityRegistry;

        public SkydiveSeeThrough(IPlayerContext playerContext, GameFramework.World.EntityRegistry entityRegistry)
        {
            this.playerContext = playerContext;
            this.entityRegistry = entityRegistry;
        }

        public void LateTick()
        {
            var transform = string.IsNullOrEmpty(playerContext.entityId)
                ? null
                : entityRegistry.Get(playerContext.entityId)?.Get<GameFramework.World.Transform>();
            if (transform == null)
            {
                Shader.SetGlobalFloat(OnId, 0f);
                return;
            }

            Shader.SetGlobalFloat(OnId, 1f);
            Shader.SetGlobalFloat(YId, transform.Position.Y);
        }

        public void Dispose()
        {
            Shader.SetGlobalFloat(OnId, 0f);
        }
    }
}
