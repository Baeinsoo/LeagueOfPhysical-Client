using NUnit.Framework;
using UnityEngine;

namespace LOP.Tests
{
    /// <summary>코드로 그린 만화 그림 — 뭉게구름·충격 별. 가장자리는 비고, 가운데는 차고, 테두리는 진하다.</summary>
    public class SkydiveComicSpritesTests
    {
        private static void AssertDrawn(Texture2D tex)
        {
            Assert.IsNotNull(tex);
            Assert.Less(tex.GetPixel(1, 1).a, 0.01f, "모서리는 비어 있다");
            var center = tex.GetPixel(tex.width / 2, tex.height / 2);
            Assert.Greater(center.a, 0.99f, "가운데는 찼다");
            Assert.Greater(center.grayscale, 0.6f, "가운데는 밝다 — 색은 렌더러가 곱한다");

            //  가운데에서 오른쪽으로 가다 처음 비는 곳 직전에 진한 테두리가 있다.
            int y = tex.height / 2;
            float darkest = 1f;
            for (int x = tex.width / 2; x < tex.width; x++)
            {
                var c = tex.GetPixel(x, y);
                if (c.a < 0.5f) break;
                darkest = Mathf.Min(darkest, c.grayscale);
            }
            Assert.Less(darkest, 0.35f, "먹선 테두리");
        }

        [Test]
        public void 뭉게구름() => AssertDrawn(SkydiveComicSprites.PuffTexture);

        [Test]
        public void 충격_별() => AssertDrawn(SkydiveComicSprites.BurstTexture);

        [Test]
        public void 그림은_한_번만_만든다()
        {
            Assert.AreSame(SkydiveComicSprites.PuffTexture, SkydiveComicSprites.PuffTexture);
            Assert.AreSame(SkydiveComicSprites.BurstTexture, SkydiveComicSprites.BurstTexture);
        }
    }
}
