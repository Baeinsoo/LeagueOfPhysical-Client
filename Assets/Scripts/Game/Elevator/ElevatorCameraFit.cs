using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 복도와 두 칸을 비스듬히(62도) 내려다보는 고정 카메라. 화면 위 = 월드 +z.
    /// 화면비마다 복도 가장자리·칸 뒷벽 윗모서리가 다 들어오는 가장 가까운 거리로 맞추고, 위 12%는 HUD 자리라 비운다.
    /// </summary>
    public sealed class ElevatorCameraFit : ITickable
    {
        public static readonly Quaternion View = Quaternion.Euler(62f, 0f, 0f);

        public const float MinX = -12.5f, MaxX = 12.5f, MinZ = -4.5f, MaxZ = 8.0f, MaxHeight = 2.4f;
        public const float TopReserve = 0.12f;
        public const float SideMargin = 0.02f;
        private const float MinDistance = 6f;
        private const float MaxDistance = 150f;

        private static readonly Vector3 Center = new Vector3(0f, MaxHeight * 0.5f, (MinZ + MaxZ) * 0.5f);

        private readonly CameraController cameraController;
        private float fittedAspect = -1f;
        private Vector3 basePosition;

        public ElevatorCameraFit(CameraController cameraController)
        {
            this.cameraController = cameraController;
        }

        /// <summary>효과가 얹는 흔들림(월드 m). 화면비 맞춤 자리 위에 더해진다.</summary>
        public Vector3 Shake { get; set; }

        public void Tick()
        {
            var camera = cameraController != null ? cameraController.MainCamera : null;
            if (camera == null) return;
            if (!Mathf.Approximately(camera.aspect, fittedAspect))
            {
                fittedAspect = camera.aspect;
                basePosition = FitPosition(camera);
            }
            camera.transform.rotation = View;
            camera.transform.position = basePosition + Shake;
        }

        /// <summary>이 화면비에서 담아야 할 점이 다 들어오는 가장 가까운 자리. 카메라 회전을 <see cref="View"/>로 맞춰 둔다.</summary>
        public static Vector3 FitPosition(Camera camera)
        {
            camera.transform.rotation = View;
            var forward = camera.transform.forward;
            float lo = MinDistance, hi = MaxDistance;
            for (int i = 0; i < 30; i++)
            {
                float mid = (lo + hi) * 0.5f;
                camera.transform.position = Center - forward * mid;
                if (Fits(camera)) hi = mid; else lo = mid;
            }
            return Center - forward * hi;
        }

        /// <summary>복도 가장자리 네 모서리와 높이 2.4 m까지의 위 모서리가 모두 화면 안(위 12% 빼고)에 있나.</summary>
        public static bool Fits(Camera camera)
        {
            foreach (float y in new[] { 0f, MaxHeight })
            {
                foreach (float x in new[] { MinX, MaxX })
                {
                    foreach (float z in new[] { MinZ, MaxZ })
                    {
                        if (!Inside(camera.WorldToViewportPoint(new Vector3(x, y, z)))) return false;
                    }
                }
            }
            return true;
        }

        private static bool Inside(Vector3 v)
            => v.z > 0f && v.x >= SideMargin && v.x <= 1f - SideMargin && v.y >= SideMargin && v.y <= 1f - TopReserve;
    }
}
