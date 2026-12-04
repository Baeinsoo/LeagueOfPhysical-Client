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

        /// <summary>
        /// 이 화면비에서 담아야 할 점이 다 들어오는 가장 가까운 자리. 카메라 회전을 <see cref="View"/>로 맞춰 둔다.
        /// 거리만 늘려 위 12%를 비우지 않고, 거리마다 카메라를 화면 위쪽으로 얼마나 옮기면 위 띠가 비는지 먼저 구한다.
        /// </summary>
        public static Vector3 FitPosition(Camera camera)
        {
            camera.transform.rotation = View;
            var forward = camera.transform.forward;
            var up = camera.transform.up;
            float tanHalf = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float lo = MinDistance, hi = MaxDistance;
            for (int i = 0; i < 30; i++)
            {
                float mid = (lo + hi) * 0.5f;
                if (TryShift(Center - forward * mid, tanHalf, camera.aspect, out _)) hi = mid; else lo = mid;
            }
            var at = Center - forward * (hi + 0.02f); // 경계에서 부동소수 오차로 한 점이 걸리지 않게 조금 여유
            TryShift(at, tanHalf, camera.aspect, out float shift);
            return at + up * shift;
        }

        // 카메라를 화면 위(+up)로 s만큼 옮기면 모든 점의 카메라 안 높이가 s만큼 내려간다. 점마다 허용되는 s 구간의 교집합.
        private static bool TryShift(Vector3 cameraAt, float tanHalf, float aspect, out float shift)
        {
            float lowS = float.NegativeInfinity, highS = float.PositiveInfinity;
            float ndcTop = 1f - 2f * TopReserve, ndcBottom = -1f + 2f * SideMargin, ndcSide = 1f - 2f * SideMargin;
            shift = 0f;
            foreach (float y in HeightPair)
            {
                foreach (float x in XPair)
                {
                    foreach (float z in ZPair)
                    {
                        // 카메라 정면은 +z, 위는 +y인 카메라 공간.
                        var local = Quaternion.Inverse(View) * (new Vector3(x, y, z) - cameraAt);
                        if (local.z <= 0.01f) return false;
                        float half = local.z * tanHalf;
                        if (Mathf.Abs(local.x) > ndcSide * half * aspect) return false;
                        // 화면 위 한계: (local.y - s) <= ndcTop*half, 아래 한계: (local.y - s) >= ndcBottom*half
                        lowS = Mathf.Max(lowS, local.y - ndcTop * half);
                        highS = Mathf.Min(highS, local.y - ndcBottom * half);
                    }
                }
            }
            if (lowS > highS) return false;
            shift = (lowS + highS) * 0.5f;
            return true;
        }

        private static readonly float[] HeightPair = { 0f, MaxHeight };
        private static readonly float[] XPair = { MinX, MaxX };
        private static readonly float[] ZPair = { MinZ, MaxZ };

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
