using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>머리 위 작은 동그라미 배지. 앞쪽일수록 먼저 보인다.</summary>
    public enum KnockbackHeadBadge { Bomb, Super, Spread, Shield, Rapid }

    /// <summary>
    /// 넉백 판 머리 위 표시 규칙(브롤스타즈처럼 간단히): 이름 한 줄 + 위험도 숫자 + 배지 많아야 2개.
    /// 내 머리 위에도 이름을 띄우고 초록색으로 가른다(브롤스타즈·브롤할라처럼). 노랑·주황·빨강은 위험도 몫이라 이름에 쓰지 않는다.
    /// </summary>
    public static class KnockbackHeadDisplay
    {
        public const int MaxBadges = 2;
        public const int MaxNameLength = 8;
        public static readonly Color AllyColor = KnockbackTheme.Hex(0x4AA8FF);
        public static readonly Color SelfColor = KnockbackTheme.Hex(0x6BE36B);

        // 머리 위 글꼴(Black Han Sans)에 "…" 글자가 없어 네모로 나온다 — 마침표 둘로 대신한다.
        public const string Ellipsis = "..";

        public static string NameFor(string name)
        {
            string safe = (name ?? "").Replace("<", "").Replace(">", "");
            if (safe.Length == 0) return "플레이어";   // 공용 이름표와 같은 대체 이름
            var info = new System.Globalization.StringInfo(safe);
            return info.LengthInTextElements <= MaxNameLength ? safe : info.SubstringByTextElements(0, MaxNameLength) + Ellipsis;
        }

        /// <summary>나는 초록. 그 밖에 개인전은 모두 흰색, 팀전은 우리 팀 하늘색·상대 흰색.</summary>
        public static Color NameColor(int teamCount, int myTeam, int bodyTeam, bool isMe)
            => isMe ? SelfColor
             : teamCount >= 2 && myTeam != 0 && bodyTeam == myTeam ? AllyColor : Color.white;

        /// <summary>폭탄 → 필살기 준비 → 든 스킬(산탄·방패·속사) 순서, 많아야 2개.</summary>
        public static List<KnockbackHeadBadge> Badges(KnockbackSkill skill, bool superReady)
        {
            var badges = new List<KnockbackHeadBadge>(MaxBadges + 1);
            FillBadges(skill, superReady, badges);
            return badges;
        }

        /// <summary>Badges와 같은 순서로 into를 비우고 채운다 — 매 프레임 불러도 할당하지 않는다.</summary>
        public static void FillBadges(KnockbackSkill skill, bool superReady, List<KnockbackHeadBadge> into, bool rapidOn = false)
        {
            into.Clear();
            if (skill == KnockbackSkill.Bomb) into.Add(KnockbackHeadBadge.Bomb);
            if (superReady) into.Add(KnockbackHeadBadge.Super);
            if (skill == KnockbackSkill.Spread) into.Add(KnockbackHeadBadge.Spread);
            else if (skill == KnockbackSkill.Shield) into.Add(KnockbackHeadBadge.Shield);
            if (skill == KnockbackSkill.Rapid || rapidOn) into.Add(KnockbackHeadBadge.Rapid);
            if (into.Count > MaxBadges) into.RemoveRange(MaxBadges, into.Count - MaxBadges);
        }

        public static List<KnockbackHeadBadge> BadgesOf(GameFramework.World.Entity entity, long tick = long.MaxValue)
        {
            var badges = new List<KnockbackHeadBadge>(MaxBadges + 1);
            FillBadgesOf(entity, badges, tick);
            return badges;
        }

        public static void FillBadgesOf(GameFramework.World.Entity entity, List<KnockbackHeadBadge> into, long tick = long.MaxValue)
        {
            var loadout = entity?.Get<KnockbackLoadout>();
            var gun = entity?.Get<KnockbackGun>();
            FillBadges(gun?.Skill ?? KnockbackSkill.None,
                       loadout != null && loadout.SuperGauge >= KnockbackLoadout.MaxSuperGauge, into,
                       rapidOn: gun != null && tick < gun.RapidEndTick);
        }
    }
}
