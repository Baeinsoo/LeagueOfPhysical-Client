using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 화살에 맞은 과녁이 휘청였다가 멎는다. <b>그림만</b> 흔든다 — 점수는 흔들리지 않은 과녁으로 이미 정해졌다.
    /// 과녁 그림과 거기 꽂힌 화살이 같은 값을 읽어야 함께 움직인다. 과녁이 여럿인 맵도 있어 번호(slot)마다 따로 흔들린다.
    /// </summary>
    public sealed class ArcheryTargetWobble
    {
        private const float MaxStep = 1f / 120f;

        private sealed class Motion
        {
            public int Wave = -1;
            public float Swing, Velocity, Hold;
        }

        private readonly Dictionary<int, Motion> motions = new Dictionary<int, Motion>();

        /// <summary>맞은 충격을 준다. 부호가 도는 방향이다. 과녁이 바뀌었으면 앞 과녁의 흔들림은 잊는다.</summary>
        public void Kick(int targetWave, int slot, float impulse) => MotionOf(targetWave, slot).Velocity += impulse;

        /// <summary>
        /// 이미 맞은 과녁을 더 세게 흔든다. 점수가 늦게 오면 과녁이 되돌아오는 중이라, 처음 방향으로 그냥 더하면
        /// 오히려 흔들림이 죽는다 — 지금 움직이는 쪽으로 민다.
        /// </summary>
        public void Boost(int targetWave, int slot, float impulse)
        {
            var m = MotionOf(targetWave, slot);
            float direction = m.Velocity != 0f ? Mathf.Sign(m.Velocity) : Mathf.Sign(impulse);
            m.Velocity = direction * Mathf.Max(Mathf.Abs(m.Velocity), Mathf.Abs(impulse));
        }

        /// <summary>이만큼 그대로 멈춰 있다가 이어서 휘청인다 — 맞는 순간의 묵직함.</summary>
        public void Hold(int targetWave, int slot, float seconds)
        {
            var m = MotionOf(targetWave, slot);
            m.Hold = Mathf.Max(m.Hold, seconds);
        }

        private Motion MotionOf(int wave, int slot)
        {
            if (motions.TryGetValue(slot, out var m) == false || m.Wave != wave)
            {
                motions[slot] = m = new Motion { Wave = wave };
            }
            return m;
        }

        public void Step(float deltaTime, float stiffness, float damping)
        {
            foreach (var m in motions.Values)
            {
                float held = Mathf.Min(m.Hold, deltaTime);
                m.Hold -= held;
                //  프레임이 길어도 튀지 않게 잘게 나눠 푼다. 오래 멈췄다 돌아온 프레임은 잘라 낸다.
                float left = Mathf.Min(deltaTime - held, 0.25f);
                while (left > 0f)
                {
                    float dt = Mathf.Min(left, MaxStep);
                    m.Velocity += (-m.Swing * stiffness - m.Velocity * damping) * dt;
                    m.Swing += m.Velocity * dt;
                    left -= dt;
                }
            }
        }

        /// <summary>그 과녁을 지금 얼마나 돌려 그리나. 맞지 않은 과녁은 그대로다.</summary>
        public Quaternion RotationOf(int targetWave, int slot, Vector3 facing, float yaw, float roll)
            => motions.TryGetValue(slot, out var m) == false || m.Wave != targetWave ? Quaternion.identity
               : Quaternion.AngleAxis(m.Swing * yaw * Mathf.Rad2Deg, Vector3.up)
                 * Quaternion.AngleAxis(m.Swing * roll * Mathf.Rad2Deg, facing);
    }
}
