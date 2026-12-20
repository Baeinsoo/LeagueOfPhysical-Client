namespace LOP
{
    /// <summary>
    /// 지금 남을 관전하는 중인가. 관전 화면(<c>RaceSpectateView</c>)이 열고 닫을 때 바꾼다 — 레이스·넉백·스카이다이브·카드러시·말 활쏘기가
    /// 이 화면으로 관전한다. 피하기는 관전 화면 없이 탈락하면 조작판(<c>DodgePadViewModel</c>)이 바꾼다.
    /// 핑처럼 "내 판" 정보를 관전 중엔 숨기는 곳이 읽는다.
    /// </summary>
    public sealed class SpectateState
    {
        public bool Spectating { get; private set; }

        public void Set(bool spectating) => Spectating = spectating;
    }
}
