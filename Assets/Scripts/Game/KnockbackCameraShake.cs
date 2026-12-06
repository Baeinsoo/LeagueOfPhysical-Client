using System;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 넉백 카메라 흔들림·당김의 유일한 주인(시안 shake·punch). 프레임마다 한 번 <see cref="CameraController.ShakeOffset"/>에 쓴다.
    /// 흔들림: 받은 값 중 큰 것으로 올리고 초당 1.5씩 준다 — 겹쳐 맞아도 더 세지지 않는다(시안 max).
    /// 당김: 내가 장외시킨 순간 카메라가 잠깐 앞으로 다가갔다 돌아온다. 몸·판정은 건드리지 않는다.
    /// </summary>
    public sealed class KnockbackCameraShake : ILateTickable
    {
        /// <summary>흔들림 1일 때 한 축의 최대 오프셋(m). 플래피 흔들림(0.33)과 같은 급.</summary>
        public const float MaxOffset = 0.35f;
        public const float ShakeDecayPerSecond = 1.5f;
        public const float PunchDecayPerSecond = 2.2f;
        public const float PunchDepth = 0.12f;

        private readonly CameraController cameraController;
        internal Action<Vector3> applyOffset;
        internal Func<float> random = () => UnityEngine.Random.Range(-1f, 1f);
        internal Func<float> distance;
        internal bool ShakeOff { get; set; }

        public float Shake { get; private set; }
        public float PunchValue { get; private set; }

        public KnockbackCameraShake(CameraController cameraController)
        {
            this.cameraController = cameraController;
            ShakeOff = FlappyDisplayPrefs.ShakeOff;
            applyOffset = v => { if (cameraController != null) cameraController.ShakeOffset = v; };
            distance = () => cameraController != null ? cameraController.Distance : 0f;
        }

        public void AddShake(float amount) => Shake = Mathf.Clamp01(Mathf.Max(Shake, amount));

        public void Punch() => PunchValue = 1f;

        public void LateTick() => Advance(Time.deltaTime);

        internal Vector3 Advance(float dt)
        {
            Shake = Mathf.Max(0f, Shake - ShakeDecayPerSecond * dt);
            PunchValue = Mathf.Max(0f, PunchValue - PunchDecayPerSecond * dt);
            var offset = Vector3.zero;
            if (!ShakeOff && Shake > 0f)
            {
                //  위아래·좌우만 — 앞뒤로 흔들면 거리감이 바뀐다. 대각선이라도 한도를 넘지 않게 길이로 자른다.
                var side = Vector2.ClampMagnitude(new Vector2(random(), random()), 1f) * (Shake * MaxOffset);
                offset = new Vector3(side.x, side.y, 0f);
            }
            //  흔들림을 끈 사람은 카메라가 제멋대로 움직이는 것 자체를 원치 않는다 — 당김도 끈다.
            if (!ShakeOff) offset.z += PunchOffset(PunchValue, distance());
            applyOffset(offset);
            return offset;
        }

        /// <summary>카메라 앞쪽(+z, 카메라 → 내 몸)으로 다가가는 거리. 시안: 거리 × sin(p·π) × 0.12.</summary>
        public static float PunchOffset(float punch, float cameraDistance)
            => punch <= 0f ? 0f : cameraDistance * Mathf.Sin(Mathf.Min(1f, punch) * Mathf.PI) * PunchDepth;
    }
}
