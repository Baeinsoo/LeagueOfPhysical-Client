namespace LOP
{
    /// <summary>몸에서 켤 부위들 — 저마다 메시 이름의 뒷부분("Boy", "Girl")이다. 서로 다른 캐릭터의 것을 섞어도 된다.</summary>
    public readonly struct ChibiParts
    {
        /// <summary>살·윗옷·바지·신발.</summary>
        public readonly string Body;
        /// <summary>머리와 눈코입.</summary>
        public readonly string Face;
        public readonly string Hair;
        /// <summary>null이면 쓰지 않는다.</summary>
        public readonly string Goggles;
        public readonly HeadShape Shape;

        public ChibiParts(string body, string face, string hair, string goggles, HeadShape shape = default)
        {
            Body = body; Face = face; Hair = hair; Goggles = goggles; Shape = shape;
        }

        public override string ToString() => $"body {Body}, face {Face}, hair {Hair}, goggles {Goggles ?? "-"}";
    }
}
