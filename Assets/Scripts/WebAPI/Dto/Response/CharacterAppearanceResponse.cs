namespace LOP
{
    /// <summary>캐릭터 외형 조회·변경 결과(로비 GET/PUT /user/:id/character-appearance).</summary>
    public class CharacterAppearanceResponse : HttpResponse
    {
        public CharacterAppearanceDto characterAppearance;

        /// <summary>캐릭터를 직접 고른 적이 있나. 이 칸이 없는 옛 백엔드면 null(모름).</summary>
        public bool? bodyStyleChosen;
    }
}
