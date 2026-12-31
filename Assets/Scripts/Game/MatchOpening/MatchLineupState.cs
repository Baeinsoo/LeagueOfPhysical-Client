using System.Collections.Generic;

namespace LOP
{
    /// <summary>경기장 안 선수 소개의 지금 상태. 소개 동안 비켜야 하는 화면(머리 위 글자, 발밑 고리)과 이름표가 읽는다.</summary>
    public sealed class MatchLineupState
    {
        public bool Active { get; set; }

        /// <summary>지금 이름을 띄우는 쌍(0부터).</summary>
        public int Pair { get; set; }

        /// <summary>하얀 덮개의 진하기(0~1). 소개가 끝난 뒤에도 잠깐 남아 경기 화면으로 넘어가는 순간을 가린다.</summary>
        public float Flash { get; set; }

        public IReadOnlyList<LineupPlayer> Players { get; set; } = System.Array.Empty<LineupPlayer>();
    }
}
