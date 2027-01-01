namespace LOP
{
    /// <summary>캐릭터 외형 — 피부·머리 색 번호(마스터데이터 TbAppearanceColor.id)와 캐릭터 번호(<see cref="ChibiBodyStyle"/>), 부위 번호(TbAppearancePart.id).</summary>
    public class CharacterAppearanceDto
    {
        public int skinColorId;
        public int hairColorId;
        public int bodyStyleId;

        /// <summary>부위 칸이 없는 옛 백엔드면 null.</summary>
        public int? headShapeId;
        public int? faceStyleId;
        public int? hairStyleId;
    }
}
