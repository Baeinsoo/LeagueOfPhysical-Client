using UnityEngine;

namespace LOP
{
    /// <summary>절벽 양궁에서 라운드를 시작할 때 어디를 겨눠 둘지.</summary>
    public static class ArcheryStartAim
    {
        /// <summary>
        /// 라운드를 시작할 때 겨눠 둘 각(도, y는 위가 양수). 과녁이 처음부터 화면에 크게 보이되 살짝 빗겨 있어
        /// 스스로 끌어 맞춰야 한다. <paramref name="offset"/>은 과녁 반지름을 1로 본 빗김이다.
        /// </summary>
        public static Vector2 For(Vector3 eye, Vector3 center, float radius, Vector2 offset)
        {
            Vector3 d = center - eye;
            float flat = new Vector2(d.x, d.z).magnitude;
            float degreesPerRadius = Mathf.Atan2(radius, d.magnitude) * Mathf.Rad2Deg;
            return new Vector2(YawToward(eye, center) + offset.x * degreesPerRadius,
                               Mathf.Atan2(d.y, flat) * Mathf.Rad2Deg + offset.y * degreesPerRadius);
        }

        /// <summary><paramref name="from"/>에서 <paramref name="to"/>를 보는 유니티 요(도).</summary>
        public static float YawToward(Vector3 from, Vector3 to)
        {
            return Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;
        }

        /// <summary>안 쏘고 넘어간 라운드에서, 새 과녁 쪽으로 도는 데 걸리는 시간(초).</summary>
        public const float TurnSeconds = 0.35f;

        /// <summary><paramref name="total"/>도를 도는 중 <paramref name="before"/>초에서 <paramref name="after"/>초 사이에 돌 각.</summary>
        public static Vector2 TurnStep(Vector2 total, float before, float after)
            => total * (Mathf.SmoothStep(0f, 1f, after / TurnSeconds) - Mathf.SmoothStep(0f, 1f, before / TurnSeconds));
    }
}
