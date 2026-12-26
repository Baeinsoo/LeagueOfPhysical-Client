using UnityEngine;

namespace LOP
{
    /// <summary>값은 얼굴 그림판 칸 순서다 — 위 줄 왼쪽부터. Blink는 감은 눈, Joy는 눈까지 감고 웃기, Grin은 눈을 뜨고 활짝 웃기.</summary>
    public enum ChibiExpression { Normal, Surprise, Cheer, Despair, Focus, Dizzy, Blink, Joy, Grin }

    /// <summary>표정 아틀라스(3열×3행)에서 표정 칸의 텍스처 스케일·오프셋. 위 줄부터 왼쪽→오른쪽.</summary>
    public static class ChibiFaceAtlas
    {
        public const int Columns = 3;
        public const int Rows = 3;

        public static Vector4 CellST(ChibiExpression expression)
        {
            int i = (int)expression;
            int col = i % Columns;
            int row = i / Columns;
            return new Vector4(1f / Columns, 1f / Rows, col / (float)Columns, (Rows - 1 - row) / (float)Rows);
        }
    }
}
