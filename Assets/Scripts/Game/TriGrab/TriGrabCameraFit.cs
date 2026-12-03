using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 내 자리 뒤 위에서 경기장 가운데를 비스듬히 내려다보는 고정 카메라. 내 자리가 늘 화면 아래에 온다.
    /// 둥근 경기장이 옆으로 납작한 타원으로 보여 가로 화면을 덜 낭비하고, 내 쪽 동전이 크게 보인다(12-03 사용자 결정 —
    /// 바로 위에서 보면 동그라미를 화면 높이에 맞춰야 해 양옆이 빈다). 스틱·조준은 화면 기준이라 카메라를 따라 돈다.
    /// 내 몸이 보이기 전에는 바로 위에서 본다. 화면비에 맞춰 경기장 원(바깥 벽 윗면까지)이 위 주문 띠 아래로 다 들어오는 가장 가까운 자리에 둔다.
    /// </summary>
    public class TriGrabCameraFit : ITickable
    {
        /// <summary>담아야 할 경기장 반지름(m) — 바깥 벽 안쪽 면.</summary>
        public const float ArenaRadius = LOP.TriGrab.TriGrabConfig.ArenaOuterRadius;
        public const float WallHeight = 1.2f;
        /// <summary>화면 위쪽 이만큼(뷰포트 몫)은 주문 띠 자리라 비운다.</summary>
        public const float TopReserve = 0.12f;
        public const float SideMargin = 0.02f;
        private const float MinDistance = 8f;
        private const float MaxDistance = 150f;

        /// <summary>내려다보는 각(도, 수평에서). 90이면 바로 위.</summary>
        public const float Pitch = 45f;

        /// <summary>바로 위에서, 화면 위가 +z.</summary>
        public static readonly Quaternion TopDown = Quaternion.Euler(90f, 0f, 0f);

        private readonly CameraController cameraController;
        private readonly IPlayerContext playerContext;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private float fittedAspect = -1f;
        private bool arenaFitted;
        private float? seatYaw;

        public TriGrabCameraFit(CameraController cameraController, IPlayerContext playerContext,
                                GameFramework.World.EntityRegistry entityRegistry)
        {
            this.cameraController = cameraController;
            this.playerContext = playerContext;
            this.entityRegistry = entityRegistry;
        }

        /// <summary>내 자리(경기장 가운데에서 본 yaw, 도) 뒤 위에서 가운데를 보는 회전.</summary>
        public static Quaternion BehindSeat(float seatYawDegrees) => Quaternion.Euler(Pitch, seatYawDegrees + 180f, 0f);

        public void Tick()
        {
            //  서버와 같은 자리로 바깥 벽을 옮긴다 — 내 몸 예측 이동이 이 벽에 부딪힌다.
            if (!arenaFitted) arenaFitted = LOP.TriGrab.TriGrabArenaFit.Apply();
            //  판 동안 한 번만 정한다 — 로봇이 길을 돌아도 화면은 돌지 않는다(대형이 이미 돈다).
            if (seatYaw == null && TryGetMySeatYaw(out float yaw))
            {
                seatYaw = yaw;
                fittedAspect = -1f;
            }
            var camera = cameraController != null ? cameraController.MainCamera : null;
            if (camera == null || Mathf.Approximately(camera.aspect, fittedAspect)) return;
            fittedAspect = camera.aspect;
            camera.transform.rotation = seatYaw.HasValue ? BehindSeat(seatYaw.Value) : TopDown;
            camera.transform.position = FitPosition(camera);
        }

        private bool TryGetMySeatYaw(out float yaw)
        {
            yaw = 0f;
            string id = playerContext?.entityId;
            var body = string.IsNullOrEmpty(id) || entityRegistry == null ? null : entityRegistry.Get(id);
            if (body == null) return false;
            var p = GameFramework.World.EntityMotionExtensions.GetPosition(body);
            if (p.x * p.x + p.z * p.z < 1f) return false;
            yaw = Mathf.Atan2(p.x, p.z) * Mathf.Rad2Deg;
            return true;
        }

        /// <summary>
        /// 지금 각도·화면비에서 경기장이 다 들어오는 가장 가까운 자리. 비스듬히 보면 가까운 쪽이 커져 원이 화면 가운데에서
        /// 밀리므로, 바라보는 점을 바닥 앞뒤로 옮겨 보며 가장 가까이 붙는 점을 고른다.
        /// </summary>
        public static Vector3 FitPosition(Camera camera)
        {
            var forward = camera.transform.forward;
            var ground = Vector3.ProjectOnPlane(forward, Vector3.up);
            bool tilted = ground.sqrMagnitude > 1e-4f;
            ground = tilted ? ground.normalized : Vector3.zero;
            Vector3 best = -forward * MaxDistance;
            float bestDistance = float.MaxValue;
            int steps = tilted ? 24 : 0;
            for (int k = 0; k <= steps; k++)
            {
                var target = ground * Mathf.Lerp(-ArenaRadius * 0.5f, ArenaRadius * 0.5f, steps == 0 ? 0.5f : (float)k / steps);
                float lo = MinDistance, hi = MaxDistance;
                for (int i = 0; i < 30; i++)
                {
                    float mid = (lo + hi) * 0.5f;
                    camera.transform.position = target - forward * mid;
                    if (Fits(camera)) hi = mid; else lo = mid;
                }
                if (hi < bestDistance)
                {
                    bestDistance = hi;
                    best = target - forward * hi;
                }
            }
            camera.transform.position = best;
            return best;
        }

        /// <summary>경기장 원의 바닥·벽 윗면 점들이 모두 화면 안(위 띠 자리 빼고)에 있나.</summary>
        public static bool Fits(Camera camera)
        {
            const int samples = 32;
            for (int i = 0; i < samples; i++)
            {
                float a = i * Mathf.PI * 2f / samples;
                var ground = new Vector3(Mathf.Cos(a) * ArenaRadius, 0f, Mathf.Sin(a) * ArenaRadius);
                if (!Inside(camera.WorldToViewportPoint(ground))) return false;
                if (!Inside(camera.WorldToViewportPoint(ground + Vector3.up * WallHeight))) return false;
            }
            return true;
        }

        private static bool Inside(Vector3 v)
            => v.z > 0f && v.x >= SideMargin && v.x <= 1f - SideMargin && v.y >= SideMargin && v.y <= 1f - TopReserve;
    }
}
