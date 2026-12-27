using System;
using System.Collections.Generic;

namespace LOP
{
    public readonly struct LineupPlayer
    {
        public readonly string EntityId;
        public readonly string Name;
        public readonly bool IsMe;

        /// <summary>0 = 팀 없음, 1 = 우리 팀, 2 = 상대 팀.</summary>
        public readonly int Side;

        public readonly PlayerLook Look;

        public LineupPlayer(string entityId, string name, bool isMe, int side, PlayerLook look)
        {
            EntityId = entityId;
            Name = name;
            IsMe = isMe;
            Side = side;
            Look = look;
        }
    }

    /// <summary>소개할 명단 — 우리 팀 먼저, 그 안에서는 만들어진 순서(id).</summary>
    public static class LineupRoster
    {
        private const string NoName = "선수";

        public static List<LineupPlayer> Build(IEnumerable<GameFramework.World.Entity> entities, string myEntityId, Func<string, int> sideOf)
        {
            var roster = new List<LineupPlayer>();
            foreach (var entity in entities)
            {
                var look = entity.Get<PlayerLook>();
                if (look == null) continue;
                string name = string.IsNullOrWhiteSpace(look.DisplayName) ? NoName : look.DisplayName;
                roster.Add(new LineupPlayer(entity.Id, name, entity.Id == myEntityId, sideOf(entity.Id), look));
            }
            roster.Sort(Compare);
            return roster;
        }

        private static int Compare(LineupPlayer a, LineupPlayer b)
        {
            int side = a.Side.CompareTo(b.Side);
            if (side != 0) return side;
            //  id는 숫자 글자라 길이를 먼저 봐야 9가 10보다 앞에 온다.
            int length = a.EntityId.Length.CompareTo(b.EntityId.Length);
            return length != 0 ? length : string.CompareOrdinal(a.EntityId, b.EntityId);
        }
    }
}
