using LOP;
using NUnit.Framework;

namespace LOP.Tests
{
    public class SkydiveGliderRulesTests
    {
        [Test]
        public void 걷는_중엔_세_값이_다_꺼진다()
        {
            var p = SkydiveGliderRules.For(SkydiveMotionState.Walking, true, 0.8f);
            Assert.IsFalse(p.Skydiving);
            Assert.IsFalse(p.Gliding);
            Assert.AreEqual(0f, p.DiveAxis);
        }

        [Test]
        public void 그냥_떨어지는_중에도_꺼진다()
        {
            var p = SkydiveGliderRules.For(SkydiveMotionState.Falling, true, 0.5f);
            Assert.IsFalse(p.Skydiving);
            Assert.IsFalse(p.Gliding);
        }

        [Test]
        public void 패러세일이면_Gliding만_켜지고_축은_그대로()
        {
            var p = SkydiveGliderRules.For(SkydiveMotionState.Skydiving, true, 0.3f);
            Assert.IsTrue(p.Skydiving);
            Assert.IsTrue(p.Gliding);
            Assert.AreEqual(0.3f, p.DiveAxis, 0.0001f);
        }

        [Test]
        public void 탈진으로_잠기면_접힌다()
        {
            Assert.IsFalse(SkydiveGliderRules.ShowGlider(SkydiveMotionState.Skydiving, false));
            Assert.IsTrue(SkydiveGliderRules.ShowGlider(SkydiveMotionState.Skydiving, true));
            Assert.IsFalse(SkydiveGliderRules.ShowGlider(SkydiveMotionState.Walking, true));
        }

        [Test]
        public void 축은_0에서_1로_자른다()
        {
            Assert.AreEqual(1f, SkydiveGliderRules.For(SkydiveMotionState.Skydiving, false, 1.4f).DiveAxis);
            Assert.AreEqual(0f, SkydiveGliderRules.For(SkydiveMotionState.Skydiving, false, -0.2f).DiveAxis);
        }

        [Test]
        public void 펼침은_0점2초에_1이고_도중에_살짝_넘친다()
        {
            Assert.AreEqual(0f, SkydiveGliderRules.OpenScale(0f), 0.001f);
            Assert.AreEqual(1f, SkydiveGliderRules.OpenScale(0.2f), 0.001f);
            Assert.AreEqual(1f, SkydiveGliderRules.OpenScale(1f), 0.001f);
            float peak = 0f;
            for (int ms = 0; ms <= 200; ms++)
            {
                peak = System.Math.Max(peak, SkydiveGliderRules.OpenScale(ms / 1000f));
            }
            Assert.Greater(peak, 1.05f);
            Assert.Less(peak, 1.12f);
        }

        [Test]
        public void 접힘은_0점12초에_0()
        {
            Assert.AreEqual(1f, SkydiveGliderRules.CloseScale(0f, 1f), 0.001f);
            Assert.AreEqual(0f, SkydiveGliderRules.CloseScale(0.12f, 1f), 0.001f);
            Assert.AreEqual(0.4f, SkydiveGliderRules.CloseScale(0.06f, 0.8f), 0.001f);
            Assert.AreEqual(0f, SkydiveGliderRules.CloseScale(1f, 1f), 0.001f);
        }

        [Test]
        public void 옆_기울기는_12도에서_멈춘다()
        {
            Assert.AreEqual(6f, SkydiveGliderRules.BankDegrees(3f), 0.001f);
            Assert.AreEqual(12f, SkydiveGliderRules.BankDegrees(100f), 0.001f);
            Assert.AreEqual(-12f, SkydiveGliderRules.BankDegrees(-100f), 0.001f);
        }
    }
}
