using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    public class ChibiFaceAtlasTests
    {
        private const float Third = 1f / 3f;

        //  텍스처 좌표는 아래가 0 — 위 줄의 오프셋 y가 2/3다. 칸 순서는 위 줄 왼쪽부터.
        [TestCase(ChibiExpression.Normal, 0, 2)]
        [TestCase(ChibiExpression.Cheer, 2, 2)]
        [TestCase(ChibiExpression.Despair, 0, 1)]
        [TestCase(ChibiExpression.Dizzy, 2, 1)]
        [TestCase(ChibiExpression.Blink, 0, 0)]
        [TestCase(ChibiExpression.Joy, 1, 0)]
        [TestCase(ChibiExpression.Grin, 2, 0)]
        public void 표정마다_세_줄_세_칸에서_자리가_있다(ChibiExpression e, int column, int rowFromBottom)
        {
            Vector4 st = ChibiFaceAtlas.CellST(e);
            Assert.AreEqual(Third, st.x, 1e-6f);
            Assert.AreEqual(Third, st.y, 1e-6f);
            Assert.AreEqual(column * Third, st.z, 1e-6f);
            Assert.AreEqual(rowFromBottom * Third, st.w, 1e-6f);
        }
    }
}
