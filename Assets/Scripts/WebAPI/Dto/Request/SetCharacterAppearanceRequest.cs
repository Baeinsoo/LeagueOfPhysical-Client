using Newtonsoft.Json;

namespace LOP
{
    /// <summary>외형을 통째로 바꾼다 — 한 부위만 바꿀 때도 다른 부위의 지금 값을 함께 보낸다.</summary>
    public class SetCharacterAppearanceRequest
    {
        public int skinColorId;
        public int hairColorId;

        /// <summary>모르면(캐릭터 칸이 없는 옛 백엔드에서 받음) null — 빼고 보내야 저장된 캐릭터를 덮지 않고, 옛 백엔드도 거절하지 않는다.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? bodyStyleId;

        /// <summary>얼굴형·눈코입·머리 모양. 0은 몸의 원래 것. 모르는 옛 백엔드면 null — 빼고 보낸다.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? headShapeId;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? faceStyleId;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? hairStyleId;

        /// <summary>첫 고르기 화면에서 골랐을 때만 true. 그 밖에는 빼고 보낸다 — 저장된 표시가 그대로 남는다.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public bool? bodyStyleChosen;

        /// <param name="knowsParts">백엔드가 부위 칸을 아는가(<see cref="CharacterAppearanceStore.KnowsParts"/>).</param>
        public static SetCharacterAppearanceRequest From(CharacterAppearance a, bool knowsParts) => new SetCharacterAppearanceRequest
        {
            skinColorId = a.SkinColorId,
            hairColorId = a.HairColorId,
            bodyStyleId = a.BodyStyleId == 0 ? (int?)null : a.BodyStyleId,
            headShapeId = knowsParts ? a.HeadShapeId : (int?)null,
            faceStyleId = knowsParts ? a.FaceStyleId : (int?)null,
            hairStyleId = knowsParts ? a.HairStyleId : (int?)null,
        };
    }
}
