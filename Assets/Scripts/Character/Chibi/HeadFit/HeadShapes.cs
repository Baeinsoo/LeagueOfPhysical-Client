using System;

namespace LOP
{
    /// <summary>고를 수 있는 얼굴형의 숫자. 번호와 보이는 이름은 마스터데이터 TbAppearancePart에 있고, 그 asset_name이 여기 이름이다.</summary>
    public static class HeadShapes
    {
        //  순서: 머리 크기·폭·높이·깊이 / 이마 / 볼 폭 / 턱 폭·길이·앞뒤 / 눈 크기·사이·높이 / 입 크기·높이
        private static readonly (string name, HeadShape shape)[] All =
        {
            ("Default", default),
            ("Mochi", Of(15, 80, -60, 20, 10, 95, 15, -70, -20, 90, 30, -45, -20, 20)),
            ("Egg", Of(0, -50, 55, 10, 15, -30, -45, 5, -10, 0, -60, -10, 0, 10)),
            ("Pixie", Of(-25, -55, -10, -10, 20, 5, -50, -40, -20, 40, 30, -20, -30, 20)),
            ("Teddy", Of(30, 40, 30, 35, 25, 70, 60, -30, -10, -10, 100, -70, 10, 20)),
        };

        public static string[] Names => Array.ConvertAll(All, s => s.name);

        /// <summary>모르는 이름·null이면 기본 얼굴형.</summary>
        public static HeadShape Of(string name) => Array.Find(All, s => s.name == name).shape;

        private static HeadShape Of(params int[] values)
        {
            var shape = default(HeadShape);
            for (int i = 0; i < values.Length; i++) shape = shape.With((HeadShapeItem)i, values[i]);
            return shape;
        }
    }
}
