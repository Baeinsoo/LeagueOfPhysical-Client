using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 얼굴형의 눈·입 항목을 셰이더 값으로 바꾼다 — 셰이더가 표정 그림을 읽는 자리를 옮긴다. 자리는 얼굴 그림 한 칸의 좌표(0~1)이고
    /// 눈·입의 가운데와 기본 경계는 LOPToonCharacter.shader의 PlaceFace와 같은 값이다.
    /// </summary>
    public static class ChibiFacePlacement
    {
        private const float EyeCenter = 0.4f, MouthCenter = 0.22f;
        //  표정 아홉 칸을 통틀어 눈 그림의 맨 아래와 입 그림의 맨 위.
        public const float EyeBottom = 0.275f, MouthTop = 0.27f;
        /// <summary>얼굴 옆쪽에서 눈을 따라가는 것(볼의 홍조까지)의 맨 아래.</summary>
        public const float BlushBottom = 0.235f;
        private const float MinGap = 0.003f;
        private const float EyeGrow = 0.15f, EyeApart = 0.025f, EyeRise = 0.03f, MouthGrow = 0.2f, MouthRise = 0.025f;

        private static readonly int EyeMove = Shader.PropertyToID("_EyeMove"), MouthMove = Shader.PropertyToID("_MouthMove");

        /// <summary>눈: (배율의 역수 − 1, 눈 하나가 바깥으로 간 거리, 위로 간 거리, 입과의 경계). 거리는 배율을 푼 값이다.</summary>
        public static (Vector4 eyes, Vector4 mouth) For(HeadShape shape)
        {
            float Part(HeadShapeItem item, float most) => shape[item] / (float)HeadShape.Limit * most;

            float mouthSize = 1f + Part(HeadShapeItem.MouthSize, MouthGrow), mouthUp = Part(HeadShapeItem.MouthHeight, MouthRise);
            float eyeSize = 1f + Part(HeadShapeItem.EyeSize, EyeGrow), eyeUp = Part(HeadShapeItem.EyeHeight, EyeRise);
            float top = MouthCenter + (MouthTop - MouthCenter) * mouthSize + mouthUp;
            float bottom = EyeCenter - (EyeCenter - EyeBottom) * eyeSize + eyeUp;
            //  눈이 입에 닿으면 눈을 올린다 — 활짝 웃는 입이 눈에 잘리지 않는다.
            float lift = Mathf.Max(0f, top + MinGap - bottom);
            eyeUp += lift;
            bottom += lift;

            return (new Vector4(1f / eyeSize - 1f, Part(HeadShapeItem.EyeGap, EyeApart) / eyeSize, eyeUp / eyeSize, (top + bottom) / 2f),
                    new Vector4(1f / mouthSize - 1f, 0f, mouthUp / mouthSize, 0f));
        }

        public static void Apply(GameObject visual, HeadShape shape)
        {
            var face = ChibiFace.ModelFaceRenderer(visual);
            if (face == null) return;
            var (eyes, mouth) = For(shape);
            var block = new MaterialPropertyBlock();
            face.GetPropertyBlock(block);
            block.SetVector(EyeMove, eyes);
            block.SetVector(MouthMove, mouth);
            face.SetPropertyBlock(block);
        }
    }
}
