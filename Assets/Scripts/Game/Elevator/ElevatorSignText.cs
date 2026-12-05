using System.Globalization;

namespace LOP
{
    public enum ElevatorSignTone { Normal, Warn, Over }

    /// <summary>엘리베이터 표시판 글. 상태와 틱만 넣으면 글이 나오는 식이라 화면 없이 시험한다.</summary>
    public static class ElevatorSignText
    {
        public static (string text, ElevatorSignTone tone) For(
            LOP.Elevator.ElevatorCar car, int capacity, LOP.Elevator.ElevatorCarPhase phase, long ticksToClose)
        {
            bool over = car.Load > capacity;
            if (phase == LOP.Elevator.ElevatorCarPhase.Arriving) return ("곧 도착", ElevatorSignTone.Normal);

            if (phase == LOP.Elevator.ElevatorCarPhase.Closed)
            {
                if (car.LastResult == LOP.Elevator.ElevatorCloseResult.Overload) return ("삐— 정원 초과", ElevatorSignTone.Over);
                if (car.LastResult == LOP.Elevator.ElevatorCloseResult.Departed)
                    return ($"▲ {car.Floor}층으로", ElevatorSignTone.Normal);
            }

            if (phase == LOP.Elevator.ElevatorCarPhase.Open && ticksToClose >= 0 && ticksToClose <= LOP.Elevator.ElevatorConfig.WarnTicks)
            {
                return ($"현재 {car.Load} / 정원 {capacity}kg  {Seconds(ticksToClose)}",
                        over ? ElevatorSignTone.Over : ElevatorSignTone.Warn);
            }

            int remaining = capacity - car.Load;
            return ($"{car.Floor}층 · 남은 {(remaining < 0 ? 0 : remaining)}kg", over ? ElevatorSignTone.Over : ElevatorSignTone.Normal);
        }

        public static string DoorCountdown(long ticksToClose) => "문 닫힘 " + Seconds(ticksToClose);

        // 정수로만 센다 — 부동소수 반올림이 "0.8"을 "0.7"로 만들지 않게. 1틱 = 0.02초 = 0.2 십분의일초.
        private static string Seconds(long ticks)
        {
            if (ticks < 0) ticks = 0;
            long tenths = (ticks * 2 + 5) / 10;
            return (tenths / 10).ToString(CultureInfo.InvariantCulture) + "." + (tenths % 10).ToString(CultureInfo.InvariantCulture);
        }
    }
}
