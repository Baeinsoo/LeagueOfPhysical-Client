using System.Linq;
using LOP;
using LOP.EditorTools.Automation;
using NUnit.Framework;

namespace LOP.Tests
{
    /// <summary>set_latency — 측정 판마다 에디터 지연 흉내 값을 바꾼다(spec 2026-12-14 §5).</summary>
    public class SetLatencyStepTests
    {
        private StepTestKit _kit;

        [SetUp]
        public void SetUp() => _kit = new StepTestKit();

        [TearDown]
        public void TearDown() => _kit.Dispose();

        [Test]
        public void 값을_한_줄로_적고_바꾸기_전_값을_기억한다()
        {
            _kit.Driver.Prefs[LatencyOverride.EditorPrefsKey] = "50;0.02;1;2;2";

            var result = new SetLatencyStep().Tick(_kit.Ctx("set_latency",
                "{\"ms\":100,\"jitter\":0.3,\"jitter_speed\":2,\"loss\":15,\"scramble\":10}"));

            Assert.AreEqual(StepStatus.Done, result.Status);
            Assert.IsTrue(LatencyOverride.TryParse((string)_kit.Driver.Prefs[LatencyOverride.EditorPrefsKey], out var v));
            Assert.AreEqual(100f, v.LatencyMs);
            Assert.AreEqual(0.3f, v.Jitter, 1e-6f);
            Assert.AreEqual(2f, v.JitterSpeed);
            Assert.AreEqual(15f, v.Loss);
            Assert.AreEqual(10f, v.Scramble);
            var restore = _kit.State.Restores.Single();
            Assert.AreEqual(RestoreKinds.StringPref, restore.Kind);
            Assert.AreEqual("50;0.02;1;2;2", restore.Value);
        }

        [Test]
        public void off면_지운다_그리고_되돌리기는_처음_없던_설정을_지운다()
        {
            _kit.Driver.Prefs[LatencyOverride.EditorPrefsKey] = "50;0.02;1;2;2";
            new SetLatencyStep().Tick(_kit.Ctx("set_latency", "{\"off\":true}"));
            Assert.IsFalse(_kit.Driver.Prefs.ContainsKey(LatencyOverride.EditorPrefsKey));

            var fresh = new StepTestKit();
            try
            {
                new SetLatencyStep().Tick(fresh.Ctx("set_latency", "{\"ms\":80}"));
                Assert.IsTrue(fresh.Driver.Prefs.ContainsKey(LatencyOverride.EditorPrefsKey));
                RestoreApplier.Apply(fresh.Driver, fresh.State.Restores.Single());
                Assert.IsFalse(fresh.Driver.Prefs.ContainsKey(LatencyOverride.EditorPrefsKey));
            }
            finally
            {
                fresh.Dispose();
            }
        }

        [Test]
        public void 빠진_값은_씬_기본값과_같은_기본값을_쓴다()
        {
            new SetLatencyStep().Tick(_kit.Ctx("set_latency", "{\"jitter\":0.3}"));

            Assert.IsTrue(LatencyOverride.TryParse((string)_kit.Driver.Prefs[LatencyOverride.EditorPrefsKey], out var v));
            Assert.AreEqual(100f, v.LatencyMs);
            Assert.AreEqual(1f, v.JitterSpeed);
            Assert.AreEqual(2f, v.Loss);
            Assert.AreEqual(2f, v.Scramble);
        }

        [Test]
        public void 깨진_값은_읽지_않는다()
        {
            Assert.IsFalse(LatencyOverride.TryParse("abc", out _));
            Assert.IsFalse(LatencyOverride.TryParse(null, out _));
            Assert.IsFalse(LatencyOverride.TryParse("1;2;3", out _));
        }
    }
}
