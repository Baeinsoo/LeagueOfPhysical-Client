using NUnit.Framework;
using UnityEngine;
using Part = LOP.FlappySynth.Part;
using Filter = LOP.FlappySynth.Filter;

namespace LOP.Tests
{
    /// <summary>넉백 소리가 쓰는 높은 소리 거르개와 거르개 주파수 미끄럼(시안 noise(…, f0→f1, …)). 기존 소리는 그대로여야 한다.</summary>
    public class FlappySynthFilterTests
    {
        private static double AbsSum(float[] d)
        {
            double s = 0;
            foreach (var x in d) s += Mathf.Abs(x);
            return s;
        }

        private static int Crossings(float[] d, int from, int to)
        {
            int n = 0;
            for (int i = from + 1; i < to; i++) if ((d[i - 1] < 0f) != (d[i] < 0f)) n++;
            return n;
        }

        [Test]
        public void Noise_DefaultSlide_Unchanged()
        {
            //  이 작업 전 값(12-07 측정). 바뀌면 플래피·벽 허물기 소리가 바뀐 것이다.
            Assert.AreEqual(90.926935668534881d, AbsSum(FlappySynth.Render(new[] { Part.Noise(0.2f, 0.3f, 1200f, 1f) }, 7)), 1e-6);
            Assert.AreEqual(121.67410071946466d, AbsSum(FlappySynth.Render(FlappySfx.Rumble)), 1e-6);
        }

        [Test]
        public void HighPass_IsBrighterThanLowPass()
        {
            var high = FlappySynth.Render(new[] { Part.Noise(0.3f, 0.3f, 4000f, 0.8f, 0f, Filter.HighPass) }, 3);
            var low = FlappySynth.Render(new[] { Part.Noise(0.3f, 0.3f, 4000f, 0.8f, 0f, Filter.LowPass) }, 3);
            int n = Mathf.RoundToInt(0.3f * FlappySynth.Rate);
            Assert.Greater(Crossings(high, 0, n), Crossings(low, 0, n) * 2);
        }

        [Test]
        public void Noise_Slide_MovesEnergyDown()
        {
            //  띠 3000 → 1200(시안 맞음 소리): 뒤로 갈수록 가운데 주파수가 낮아져 영교차가 준다.
            var d = FlappySynth.Render(new[] { Part.Noise(0.4f, 0.3f, 3000f, 2f, 0f, Filter.BandPass, 0.4f) }, 5);
            int n = Mathf.RoundToInt(0.4f * FlappySynth.Rate);
            Assert.Less(Crossings(d, n / 2, n) * 1.15f, Crossings(d, 0, n / 2));
        }
    }
}
