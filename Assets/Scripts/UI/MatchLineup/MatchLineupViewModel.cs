namespace LOP.UI
{
    /// <summary>이름표 하나에 쓸 값.</summary>
    public readonly struct LineupPlate
    {
        public readonly string Number;
        public readonly string Name;
        public readonly bool IsMe;
        public readonly int Side;

        public LineupPlate(string number, string name, bool isMe, int side)
        {
            Number = number;
            Name = name;
            IsMe = isMe;
            Side = side;
        }
    }

    /// <summary>선수 소개 이름표에 쓸 값. View가 매 프레임 읽는다.</summary>
    public sealed class MatchLineupViewModel
    {
        private readonly MatchLineupState state;

        public MatchLineupViewModel(MatchLineupState state)
        {
            this.state = state;
        }

        /// <summary>지금 소개 중인가 — 아니면 하얀 덮개만 남는다.</summary>
        public bool Visible => state.Active && state.Players.Count > 0;

        public int Pair => state.Pair;
        public float Flash => state.Flash;

        /// <summary>지금 쌍이 짝 없는 한 명인가.</summary>
        public bool Alone => LineupTimeline.IsAlone(state.Pair * 2, state.Players.Count);

        /// <summary>지금 쌍의 왼쪽(0)·오른쪽(1) 이름표. 그 자리에 선수가 없으면 null.</summary>
        public LineupPlate? Plate(int slot)
        {
            int index = state.Pair * 2 + slot;
            if (index >= state.Players.Count) return null;
            var player = state.Players[index];
            return new LineupPlate((index + 1).ToString(), player.Name, player.IsMe, player.Side);
        }
    }
}
