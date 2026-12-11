namespace LOP
{
    /// <summary>
    /// 서버가 확정해 알려 준 저장 발판. 예측 값(<see cref="SkydiveSave"/>)과 따로 둔다 —
    /// 되감기가 예측 값만 되돌리므로, 서버 값이 되감겨 옛 값으로 돌아가는 일이 없다.
    /// </summary>
    public class SkydiveServerSave : GameFramework.World.Component
    {
        public int PadId = SkydiveSave.None;
        public bool Received;

        /// <summary>마지막으로 적용한 스냅의 틱. 순서가 뒤바뀌어 온 옛 스냅이 새 값을 되돌리지 못하게 한다.</summary>
        public long LastTick = long.MinValue;
    }
}
