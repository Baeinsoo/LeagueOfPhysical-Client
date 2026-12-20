using LOP.UI;

namespace LOP
{
    /// <summary>모든 모드의 HUD가 같이 여는 창들. 새 모드가 하나를 빠뜨리지 않게 한 곳에서 연다.
    /// 연결 경고(<see cref="NetworkIndicatorView"/>)는 여기가 아니라 <see cref="GameLifetimeScope"/>가 판 스코프와 함께 연다.</summary>
    public static class CommonHudWindows
    {
        public static void Open(IWindowManager windowManager)
        {
            windowManager.Open<DebugHudView>();
        }
    }
}
