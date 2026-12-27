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

        /// <summary>첫 고르기 화면에서 골랐을 때만 true. 그 밖에는 빼고 보낸다 — 저장된 표시가 그대로 남는다.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public bool? bodyStyleChosen;
    }
}
