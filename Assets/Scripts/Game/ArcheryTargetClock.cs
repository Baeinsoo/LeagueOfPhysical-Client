using System.Collections.Generic;

namespace LOP
{
    /// <summary>
    /// 과녁을 어느 틱의 자리에 그릴지. 절벽 양궁은 라운드가 닫히면 움직이던 과녁이 그 자리에 선다 —
    /// 남의 화살이 하나씩 꽂히는 동안 과녁까지 움직이면 누가 어디 맞혔는지 읽기 어렵다.
    /// 과녁·꽂힌 화살·카메라가 모두 이 값을 써야 서로 안 어긋난다. 판정은 이미 끝난 뒤라 그림만 멈춘다.
    /// </summary>
    public sealed class ArcheryTargetClock
    {
        private readonly ArcheryCourse course;
        //  라운드마다 따로 — 지난 과녁에 꽂힌 화살도 한동안 제 자리를 물어본다.
        private readonly Dictionary<int, double> held = new Dictionary<int, double>();

        public ArcheryTargetClock(ArcheryCourse course) => this.course = course;

        public double At(int wave, double renderTick)
        {
            if (course.IsShootOff == false || wave < 0 || wave >= course.ClosedTicks.Count
                || renderTick < course.ClosedTicks[wave])
            {
                return renderTick;
            }
            if (held.TryGetValue(wave, out double at) == false)
            {
                //  닫혔다는 소식은 조금 늦게 온다 — 닫힌 틱으로 되돌리지 않고 지금 보이는 자리에 세워야 안 튄다.
                held[wave] = at = renderTick;
            }
            return at;
        }
    }
}
