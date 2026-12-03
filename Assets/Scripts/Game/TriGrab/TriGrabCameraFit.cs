using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 트랙 판 전체를 바로 위에서 내려다보는 고정 카메라(화면 위 = 월드 +z). 내 자리를 따라 돌지 않는다 —
    /// 트랙은 가로로 길어 가로 화면을 채운다(12-03 트랙 설계, 그 전의 "내 자리 뒤 45°"는 되돌렸다).
    /// 화면비에 맞춰 트랙(바깥 벽 윗면까지)이 위 주문 띠 아래로 다 들어오는 가장 가까운 높이에 둔다.
    /// </summary>
    public class TriGrabCameraFit : ITickable
    {
        /// <summary>담아야 할 트랙 반지름(m, 가운데 선분에서) — 바깥 벽 안쪽 면.</summary>
        public const float ArenaRadius = LOP.TriGrab.TriGrabTrack.WallInner;
        public const float WallHeight = 1.2f;
        /// <summary>화면 위쪽 이만큼(뷰포트 몫)은 주문 띠 자리라 비운다.</summary>
        public const float TopReserve = 0.12f;
        public const float SideMargin = 0.02f;
        private const float MinDistance = 8f;
        private const float MaxDistance = 150f;

        /// <summary>바로 위에서, 화면 위가 +z.</summary>
        public static readonly Quaternion TopDown = Quaternion.Euler(90f, 0f, 0f);

        private readonly CameraController cameraController;
        private float fittedAspect = -1f;
        private bool arenaFitted;

        public TriGrabCameraFit(CameraController cameraController)
        {
            this.cameraController = cameraController;
        }

        public void Tick()
        {
            //  서버와 같은 트랙 벽을 짓는다 — 내 몸 예측 이동이 이 벽에 부딪힌다.
            if (!arenaFitted) arenaFitted = LOP.TriGrab.TriGrabArenaFit.Apply();
            var camera = cameraController != null ? cameraController.MainCamera : null;
            if (camera == null || Mathf.Approximately(camera.aspect, fittedAspect)) return;
            fittedAspect = camera.aspect;
            camera.transform.rotation = TopDown;
            camera.transform.position = FitPosition(camera);
        }

        /// <summary>
        /// 지금 각도·화면비에서 트랙이 다 들어오는 가장 가까운 자리. 비스듬히 보면 가까운 쪽이 커져 판이 화면 가운데에서
        /// 밀리므로, 바라보는 점을 바닥 앞뒤로 옮겨 보며 가장 가까이 붙는 점을 고른다(바로 위에서 보면 가운데 하나).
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

        /// <summary>트랙 바깥 테두리의 바닥·벽 윗면 점들이 모두 화면 안(위 띠 자리 빼고)에 있나.</summary>
        public static bool Fits(Camera camera)
        {
            const int samples = 64;
            for (int i = 0; i < samples; i++)
            {
                var p = LOP.TriGrab.TriGrabTrack.Point(i * LOP.TriGrab.TriGrabTrack.Perimeter / samples, ArenaRadius);
                var ground = new Vector3(p.X, 0f, p.Y);
                if (!Inside(camera.WorldToViewportPoint(ground))) return false;
                if (!Inside(camera.WorldToViewportPoint(ground + Vector3.up * WallHeight))) return false;
            }
            return true;
        }

        private static bool Inside(Vector3 v)
            => v.z > 0f && v.x >= SideMargin && v.x <= 1f - SideMargin && v.y >= SideMargin && v.y <= 1f - TopReserve;
    }
}
