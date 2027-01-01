using System;

namespace LOP
{
    /// <summary>얼굴형 숫자의 항목. 이름은 머리 틀의 블렌드셰이프 이름이고, 번호는 저장되는 값이라 바꾸지 않는다(끝에 더하는 것은 된다).</summary>
    public enum HeadShapeItem
    {
        HeadSize = 0,
        HeadWidth = 1,
        HeadHeight = 2,
        HeadDepth = 3,
        Forehead = 4,
        CheekWidth = 5,
        JawWidth = 6,
        ChinLength = 7,
        ChinForward = 8,
        //  여기부터는 메시가 아니라 얼굴 그림의 자리를 옮긴다(ChibiFacePlacement).
        EyeSize = 9,
        EyeGap = 10,
        EyeHeight = 11,
        MouthSize = 12,
        MouthHeight = 13,
    }

    /// <summary>얼굴형. 항목마다 −100~100이고 모두 0이면 지금 모습 그대로다. 값이 같으면 같은 얼굴형이다.</summary>
    public readonly struct HeadShape : IEquatable<HeadShape>
    {
        public const int Limit = 100;
        public const int ItemCount = 14;
        /// <summary>머리 틀을 움직이는 항목의 수. 그 뒤는 눈·입 항목이다.</summary>
        public const int CageItemCount = 9;

        private readonly sbyte[] values;

        private HeadShape(sbyte[] values) => this.values = values;

        public int this[HeadShapeItem item] => values?[(int)item] ?? 0;

        /// <summary>그 항목만 바꾼 얼굴형. 범위 밖은 끝값으로 잘라 맞춘다.</summary>
        public HeadShape With(HeadShapeItem item, int value)
        {
            var next = values != null ? (sbyte[])values.Clone() : new sbyte[ItemCount];
            next[(int)item] = (sbyte)Math.Clamp(value, -Limit, Limit);
            return new HeadShape(next);
        }

        /// <summary>눈·입 항목을 뺀 얼굴형. 눈·입만 다르면 같은 메시를 쓴다.</summary>
        public HeadShape CageOnly
        {
            get
            {
                if (values == null) return this;
                var next = (sbyte[])values.Clone();
                Array.Clear(next, CageItemCount, ItemCount - CageItemCount);
                return new HeadShape(next);
            }
        }

        public bool IsDefault => values == null || Array.TrueForAll(values, v => v == 0);

        public bool Equals(HeadShape other)
        {
            for (int i = 0; i < ItemCount; i++)
            {
                if (this[(HeadShapeItem)i] != other[(HeadShapeItem)i]) return false;
            }
            return true;
        }

        public override bool Equals(object obj) => obj is HeadShape other && Equals(other);

        public override int GetHashCode()
        {
            int hash = 17;
            for (int i = 0; i < ItemCount; i++) hash = hash * 31 + this[(HeadShapeItem)i];
            return hash;
        }

        public static bool operator ==(HeadShape a, HeadShape b) => a.Equals(b);
        public static bool operator !=(HeadShape a, HeadShape b) => !a.Equals(b);
    }
}
