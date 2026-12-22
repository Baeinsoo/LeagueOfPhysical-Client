namespace LOP
{
    /// <summary>외형을 통째로 바꾼다 — 한 부위만 바꿀 때도 다른 부위의 지금 값을 함께 보낸다.</summary>
    public class SetCharacterAppearanceRequest
    {
        public int skinColorId;
        public int hairColorId;
        public int bodyStyleId;
    }
}
