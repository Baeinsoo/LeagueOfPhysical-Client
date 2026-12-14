using System.Collections.Generic;

namespace LOP.EditorTools.Automation
{
    /// <summary>Flappy 자동 비행(<see cref="FlappyAutoFlapSystem"/>)을 켜고 끈다. 에디터 전역 설정이라 실행 끝에 되돌린다.</summary>
    public sealed class AutoFlapStep : IStepHandler
    {
        public string Op => "auto_flap";
        public double DefaultTimeoutSeconds(ScenarioStep step) => 5;
        public void Validate(ScenarioStep step, List<string> errors) { }

        public StepResult Tick(StepContext ctx)
        {
            Set(ctx, FlappyAutoFlapSystem.EditorPrefsKey, ctx.Step.Bool("on", true));
            if (ctx.Step.Has("dash")) Set(ctx, FlappyAutoFlapSystem.DashEditorPrefsKey, ctx.Step.Bool("dash", true));
            return StepResult.Done();
        }

        private static void Set(StepContext ctx, string key, bool value)
        {
            bool had = ctx.Driver.HasPref(key);
            ctx.RememberRestore(RestoreKinds.BoolPref, key, had && ctx.Driver.GetBoolPref(key, false) ? "true" : "false", had);
            ctx.Driver.SetBoolPref(key, value);
        }
    }

    /// <summary>접속 환경(local·local-k8s·dev)을 바꾼다. 재생 전에만 — 앱은 부팅 때 한 번 읽는다. 실행 끝에 되돌린다.</summary>
    public sealed class SetEnvironmentStep : IStepHandler
    {
        public string Op => "set_environment";
        public double DefaultTimeoutSeconds(ScenarioStep step) => 5;

        public void Validate(ScenarioStep step, List<string> errors)
        {
            if (string.IsNullOrEmpty(step.Str("env"))) errors.Add($"{step}: env가 없다");
        }

        public StepResult Tick(StepContext ctx)
        {
            if (ctx.Driver.IsPlaying) return StepResult.Fail("재생 중엔 환경을 못 바꾼다 — play_enter 앞에 둔다");

            string key = EnvironmentSettings.EditorPrefsKey;
            bool had = ctx.Driver.HasPref(key);
            ctx.RememberRestore(RestoreKinds.Environment, key, had ? ctx.Driver.GetStringPref(key, null) : null, had);
            ctx.Driver.SetStringPref(key, ctx.Step.Str("env"));
            ctx.Driver.ReloadEnvironment();
            return StepResult.Done(ctx.Step.Str("env"));
        }
    }

    /// <summary>
    /// 에디터 지연 흉내 값을 바꾼다(<see cref="LatencyOverride"/>). 재생 전에 둔다 — 네트워크 매니저가 깨어날 때 한 번 읽는다.
    /// 빠진 값은 Room 씬의 기본값(100 ms·0.02·1·2 %·2 %). <c>"off":true</c>면 지워서 씬 값으로 돌아간다. 실행 끝에 되돌린다.
    /// </summary>
    public sealed class SetLatencyStep : IStepHandler
    {
        public string Op => "set_latency";
        public double DefaultTimeoutSeconds(ScenarioStep step) => 5;
        public void Validate(ScenarioStep step, List<string> errors) { }

        public StepResult Tick(StepContext ctx)
        {
            string key = LatencyOverride.EditorPrefsKey;
            bool had = ctx.Driver.HasPref(key);
            ctx.RememberRestore(RestoreKinds.StringPref, key, had ? ctx.Driver.GetStringPref(key, null) : null, had);

            if (ctx.Step.Bool("off", false))
            {
                ctx.Driver.DeletePref(key);
                return StepResult.Done("off");
            }

            string value = LatencyOverride.Format(new LatencyOverride.Values
            {
                LatencyMs = (float)(ctx.Step.Num("ms") ?? 100),
                Jitter = (float)(ctx.Step.Num("jitter") ?? 0.02),
                JitterSpeed = (float)(ctx.Step.Num("jitter_speed") ?? 1),
                Loss = (float)(ctx.Step.Num("loss") ?? 2),
                Scramble = (float)(ctx.Step.Num("scramble") ?? 2),
            });
            ctx.Driver.SetStringPref(key, value);
            return StepResult.Done(value);
        }
    }
}
