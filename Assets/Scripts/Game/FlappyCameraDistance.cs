using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// Flappy 레이스 카메라 거리는 23m로 고정한다 — 구간별로 줌을 바꾸면 눈대중(날아오는 틈·새 크기)이
    /// 흔들려서 뺐다(사용자 결정 2026-10-07). 처음엔 통로(14.56m)가 화면 세로와 딱 같은 20m였는데,
    /// 광산 옷을 입히니 바닥 레일·천장 바위가 화면 밖으로 밀려나 23m로 물렸다(사용자 결정 2026-10-08) —
    /// 화면 세로 16.7m, 통로 위아래로 1m쯤 바닥·천장이 보인다.
    ///
    /// <para>큰 기계가 있는 구간만은 맵이 정한 만큼 더 물러난다(<see cref="FlappyCorridorLine.ExtraDistanceAt"/> — 광산 그랑프리의
    /// 초대형 굴착기·승강기, 확정 시안 2026-12-25). 값이 없는 맵은 그대로 고정이다.</para>
    ///
    /// <para>내 새가 대시(패드 부스트·수동 대시) 중일 때만 카트 부스트처럼 3m 뒤로 빠졌다가,
    /// 대시가 끝나면 다시 부드럽게 돌아온다. <see cref="FlappyFallLookDown"/>과 같은 패턴 —
    /// 켜고 끄기 대신 목표 거리를 SmoothDamp로 따라가야 들어가고 나올 때 덜컹이지 않는다.</para>
    /// </summary>
    public class FlappyCameraDistance : ITickable, System.IDisposable
    {
        internal const float BaseDistance = 23f;   // m — 통로 + 위아래 1m 여유(바닥 레일·천장)가 보이는 거리
        internal const float BoostPullBack = 3f;    // m — 대시 중 추가로 빠지는 거리
        private const float SmoothTime = 0.4f;      // s — 카트 부스트처럼 0.3~0.5초 사이로 들어가고 나온다

        private readonly IPlayerContext playerContext;
        private readonly GameFramework.World.EntityRegistry entityRegistry;

        private float current = BaseDistance;
        private float velocity;

        //  맵이 "여기선 더 물러나라"고 준 거리 — 표시가 없는 맵은 늘 0이다.
        private readonly FlappyCorridorCamera corridor;

        //  테스트 seam — 실제로는 CameraController.DistanceOverride, 테스트는 가짜를 끼운다.
        internal System.Action<float?> applyDistance;

        public FlappyCameraDistance(IPlayerContext playerContext, GameFramework.World.EntityRegistry entityRegistry,
                                    CameraController cameraController, FlappyCorridorCamera corridor = null)
        {
            this.playerContext = playerContext;
            this.entityRegistry = entityRegistry;
            this.corridor = corridor;
            applyDistance = d => { if (cameraController != null) { cameraController.DistanceOverride = d; } };
        }

        public void Tick()
        {
            Tick(Time.deltaTime);
        }

        internal void Tick(float deltaTime)
        {
            bool dashing = false;
            if (string.IsNullOrEmpty(playerContext.entityId) == false)
            {
                float remaining = entityRegistry.Get(playerContext.entityId)?.Get<FlappyDash>()?.DashRemaining ?? 0f;
                dashing = remaining > 0f;
            }
            float target = TargetDistance(dashing) + (corridor?.ExtraDistance ?? 0f);
            current = Mathf.SmoothDamp(current, target, ref velocity, SmoothTime, Mathf.Infinity, deltaTime);
            applyDistance(current);
        }

        //  계산만 떼어 테스트한다 — EntityRegistry·Tick 없이 바로 확인할 수 있다.
        internal static float TargetDistance(bool dashing) => BaseDistance + (dashing ? BoostPullBack : 0f);

        public void Dispose()
        {
            current = BaseDistance;
            velocity = 0f;
            applyDistance(null);
        }
    }
}
