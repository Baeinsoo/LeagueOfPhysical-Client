namespace LOP.UI
{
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

        public int Index => state.Index;
        public string Number => (state.Index + 1).ToString();
        public string Name => Current.Name;
        public bool IsMe => Current.IsMe;
        public int Side => Current.Side;
        public float Flash => state.Flash;

        private LineupPlayer Current => state.Index < state.Players.Count ? state.Players[state.Index] : default;
    }
}
