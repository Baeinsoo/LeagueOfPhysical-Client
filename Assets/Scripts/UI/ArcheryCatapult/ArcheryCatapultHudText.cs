namespace LOP.UI
{
    /// <summary>"OO +3" 팝업의 꼴. 대박은 크게 오래, 종은 "땡~"을 하나 더.</summary>
    public enum ArcheryCatapultPopupStyle { Normal, Jackpot, Ding, Shout }

    /// <summary>투석기 HUD 글. 숫자는 ASCII 빼기(-)를 쓴다 — 테마 글꼴(Jua)에 수학 빼기 글자가 없을 수 있다.</summary>
    public static class ArcheryCatapultHudText
    {
        public static string RoundLabel(int round, int count) => $"라운드 {round + 1}/{count}";
        public static string SeatText(int slot) => $"내 자리 {slot + 1}번";
        public static string PopupText(string name, int points) => points < 0 ? $"{name} 앗! {points}" : $"{name} +{points}";
        public static string GainText(int gain) => gain > 0 ? "+" + gain : gain.ToString();

        /// <summary>"2등 · 1등까지 3점" / "1등 · 2등보다 2점 위". 혼자면 빈 글.</summary>
        public static string RankText(LOP.ArcheryStanding s, int players)
        {
            if (players < 2) { return string.Empty; }
            string mine = (s.Tied ? "공동 " : string.Empty) + s.Rank + "등";
            if (s.OtherRank == 0) { return mine; }
            return s.Rank == 1 ? $"{mine} · {s.OtherRank}등보다 {s.Gap}점 위" : $"{mine} · {s.OtherRank}등까지 {s.Gap}점";
        }

        public const string GoldenText = "황금 타임! 점수 2배";

        public static string BonusText(int bonus) => $"나이스! +{bonus}";

        /// <summary>다섯 번 넘게 이어 맞히면 나오는 해설 한 줄. 그 전에는 빈 글.</summary>
        public static string StreakCall(int streak)
        {
            if (streak < 5) { return string.Empty; }
            switch (streak)
            {
                case 5: return "5연속! 손이 풀렸습니다!";
                case 6: return "6연속! 눈 감고도 맞히겠는데요?";
                case 7: return "7연속! 과녁이 불쌍해집니다!";
                default: return $"{streak}연속! 아무도 못 말립니다!";
            }
        }

        public static string RobbedText(string name) => $"{name}{SubjectParticle(name)} 가로챘다!";

        //  받침이 있으면 "이", 없으면 "가". 한글로 안 끝나면 "님이".
        private static string SubjectParticle(string name)
        {
            char last = string.IsNullOrEmpty(name) ? ' ' : name[name.Length - 1];
            if (last < '가' || last > '힣') { return "님이"; }
            return (last - '가') % 28 == 0 ? "가" : "이";
        }

        public const string DingText = "땡~";
        /// <summary>무리 신호(발사 0.7초 전, 화면 가운데). 어디서 나올지는 안 알려 준다(3차 spec §1).</summary>
        public const string CueText = "준비!";

        public static int DurationMs(ArcheryCatapultPopupStyle style)
            => style == ArcheryCatapultPopupStyle.Jackpot ? 1600 : style == ArcheryCatapultPopupStyle.Ding ? 1300
             : style == ArcheryCatapultPopupStyle.Shout ? 1500 : 1100;

        public static string ClassOf(ArcheryCatapultPopupStyle style)
            => style == ArcheryCatapultPopupStyle.Jackpot ? "catapult-popup--big"
             : style == ArcheryCatapultPopupStyle.Ding ? "catapult-popup--ding"
             : style == ArcheryCatapultPopupStyle.Shout ? "catapult-popup--shout" : string.Empty;
    }
}
