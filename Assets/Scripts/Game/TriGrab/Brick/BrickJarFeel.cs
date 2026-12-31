using UnityEngine;

namespace LOP
{
    /// <summary>한 방의 무게를 카메라에 전하는 값들. 치는 쪽이 올리고, 매 프레임 줄어들며, 카메라가 읽는다.</summary>
    public sealed class BrickJarFeel
    {
        /// <summary>아래로 덜컥.</summary>
        public float Kick { get; private set; }
        /// <summary>떨림.</summary>
        public float Shake { get; private set; }
        /// <summary>순간 확대.</summary>
        public float Punch { get; private set; }
        /// <summary>망치가 다 찼을 때 한 걸음 물러서 넓게 보는 정도(0~1).</summary>
        public float Hype { get; private set; }

        /// <summary>큰 장독을 칠수록 화면이 다가가는 정도(0~1).</summary>
        public float Close { get; private set; }

        private float pause;

        public void AddKick(float v) => Kick = Mathf.Max(Kick, v);
        public void AddShake(float v) => Shake = Mathf.Max(Shake, v);
        public void AddPunch(float v) => Punch = Mathf.Max(Punch, v);

        /// <summary>그림만 아주 잠깐 멈춘다(판정·시계는 그대로).</summary>
        public void Pause(float seconds) => pause = Mathf.Max(pause, seconds);

        /// <summary>한 프레임 줄인다. 그림이 이번 프레임에 나아갈 시간을 돌려준다.</summary>
        public float Step(float dt, bool full, float close = 0f)
        {
            Kick = Mathf.Max(0f, Kick - dt * 3.6f);
            Shake = Mathf.Max(0f, Shake - dt * 3.2f);
            Punch = Mathf.Max(0f, Punch - dt * 2.6f);
            Hype += ((full ? 1f : 0f) - Hype) * Mathf.Min(1f, dt * 6f);
            Close += (close - Close) * Mathf.Min(1f, dt * 8f);
            if (pause <= 0f) return dt;
            pause -= dt;
            return dt * 0.08f;
        }

        public void Clear()
        {
            Kick = Shake = Punch = Hype = Close = pause = 0f;
        }
    }
}
