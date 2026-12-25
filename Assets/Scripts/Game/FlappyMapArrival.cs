namespace LOP
{
    /// <summary>
    /// 맵 씬이 올라왔나. 맵은 스코프보다 늦게 따로 올라오고 처음 받는 폰에서는 한참 걸린다 —
    /// "몇 번 찾아 보고 그만두는" 연출이 그사이에 포기하지 않게 한다. 결승선은 모든 Flappy 맵에 있다.
    /// </summary>
    internal static class FlappyMapArrival
    {
        public static bool Arrived() => UnityEngine.Object.FindFirstObjectByType<FinishLine>() != null;
    }
}
