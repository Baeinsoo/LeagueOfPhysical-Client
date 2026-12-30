using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 화살에 맞은 과녁이 휘청였다가 멎는다. <b>그림만</b> 흔든다 — 점수는 흔들리지 않은 과녁으로 이미 정해졌다.
    /// 과녁 그림과 거기 꽂힌 화살이 같은 값을 읽어야 함께 움직인다.
    /// </summary>
    public sealed class ArcheryTargetWobble
    {
        private const float MaxStep = 1f / 120f;

        private int wave = -1;
        private float swing, velocity, hold;

        /// <summary>맞은 충격을 준다. 부호가 도는 방향이다. 과녁이 바뀌었으면 앞 과녁의 흔들림은 잊는다.</summary>
        public void Kick(int targetWave, float impulse)
        {
            if (targetWave != wave)
            {
                wave = targetWave;
                swing = velocity = hold = 0f;
            }
            velocity += impulse;
        }

        /// <summary>
        /// 이미 맞은 과녁을 더 세게 흔든다. 점수가 늦게 오면 과녁이 되돌아오는 중이라, 처음 방향으로 그냥 더하면
        /// 오히려 흔들림이 죽는다 — 지금 움직이는 쪽으로 민다.
        /// </summary>
        public void Boost(int targetWave, float impulse)
        {
            if (targetWave != wave)
            {
                Kick(targetWave, impulse);
                return;
            }
            float direction = velocity != 0f ? Mathf.Sign(velocity) : Mathf.Sign(impulse);
            velocity = direction * Mathf.Max(Mathf.Abs(velocity), Mathf.Abs(impulse));
        }

        /// <summary>이만큼 그대로 멈춰 있다가 이어서 휘청인다 — 맞는 순간의 묵직함.</summary>
        public void Hold(float seconds) => hold = Mathf.Max(hold, seconds);

        public void Release() => hold = 0f;

        public void Step(float deltaTime, float stiffness, float damping)
        {
            float held = Mathf.Min(hold, deltaTime);
            hold -= held;
            //  프레임이 길어도 튀지 않게 잘게 나눠 푼다. 오래 멈췄다 돌아온 프레임은 잘라 낸다.
            float left = Mathf.Min(deltaTime - held, 0.25f);
            while (left > 0f)
            {
                float dt = Mathf.Min(left, MaxStep);
                velocity += (-swing * stiffness - velocity * damping) * dt;
                swing += velocity * dt;
                left -= dt;
            }
        }

        /// <summary>그 과녁을 지금 얼마나 돌려 그리나. 맞지 않은 과녁은 그대로다.</summary>
        public Quaternion RotationOf(int targetWave, Vector3 facing, float yaw, float roll)
            => targetWave != wave ? Quaternion.identity
               : Quaternion.AngleAxis(swing * yaw * Mathf.Rad2Deg, Vector3.up)
                 * Quaternion.AngleAxis(swing * roll * Mathf.Rad2Deg, facing);
    }
}
