using UnityEngine;

namespace LOP
{
    /// <summary>고르기 화면에서 선수가 설 자리. 3D 무대와 누르는 칸(UI)이 같은 식을 쓴다. 가로 값은 화면 폭을 1로 본 비율이다.</summary>
    public static class CharacterSelectLayout
    {
        //  화면 높이를 1로 봤을 때 이웃한 두 선수의 간격(둘일 때)과, 선수가 제 크기로 서는 데 드는 폭.
        private const float WidestStepPerHeight = 0.56f;
        private const float FullSizeWidthPerHeight = 0.38f;
        private const float RowWidth = 0.86f;

        /// <summary>이웃한 두 선수의 간격 — 누르는 칸의 폭이기도 하다.</summary>
        public static float Step(int count, float aspect) => Mathf.Min(WidestStepPerHeight / aspect, RowWidth / Mathf.Max(1, count));

        /// <summary>왼쪽부터 index번째 선수의 가운데.</summary>
        public static float CenterX(int index, int count, float aspect) => 0.5f + (index - (count - 1) * 0.5f) * Step(count, aspect);

        /// <summary>선수 크기. 고른 선수가 가장 크고, 다른 선수를 골랐으면 작아진다. 칸이 좁으면 모두 함께 줄인다.</summary>
        public static float Scale(int count, float aspect, bool chosen, bool anyChosen)
        {
            float fit = Mathf.Min(1f, Step(count, aspect) * aspect / FullSizeWidthPerHeight);
            return fit * (chosen ? 0.95f : anyChosen ? 0.76f : 0.84f);
        }
    }
}
