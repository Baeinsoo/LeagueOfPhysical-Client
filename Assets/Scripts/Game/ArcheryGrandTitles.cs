using System.Linq;

namespace LOP
{
    /// <summary>
    /// 정색 컷인의 외침과 거창한 이름. 이 글자들로 컷인 글꼴(정적)을 굽는다 — 글자를 바꾸면 <c>LOP/UI/Build CutIn Font</c>를 다시 돌린다
    /// (<see cref="AllGlyphs"/>를 시험이 글꼴과 대조한다).
    /// </summary>
    public static class ArcheryGrandTitles
    {
        public const string SurvivorShout = "생.존.";

        private static readonly string[] SurvivorNames =
        {
            "최후의 1인 / 뽀송뽀송", "바늘도 비켜 간 / 정수리", "풍선을 지킨 자 / 절벽의 전설", "모두 젖었다 / 나만 빼고",
        };

        /// <param name="pick"><c>pick(n)</c>은 [0, n) 정수.</param>
        public static string SurvivorName(System.Func<int, int> pick) => SurvivorNames[pick(SurvivorNames.Length)];

        public static string AllGlyphs() => new string((SurvivorShout + string.Concat(SurvivorNames)).Distinct().ToArray());
    }
}
