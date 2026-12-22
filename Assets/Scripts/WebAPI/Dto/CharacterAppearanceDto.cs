namespace LOP
{
    /// <summary>캐릭터 외형 — 피부·머리 색 번호(마스터데이터 TbAppearanceColor.id)와 캐릭터 번호(<see cref="ChibiBodyStyle"/>).</summary>
    public class CharacterAppearanceDto
    {
        public int skinColorId;
        public int hairColorId;
        public int bodyStyleId;
    }
}
