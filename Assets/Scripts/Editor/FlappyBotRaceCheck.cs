using System.Collections.Generic;
using System.Linq;
using System.Text;
using GameFramework.World;
using UnityEditor;
using UnityEngine;

namespace LOP.EditorTools
{
    /// <summary>
    /// 플래피 봇끼리 열린 맵에서 한 판을 빠르게 돌려 본다(진짜 <see cref="FlappyWorld"/> · 진짜 콜라이더). 봇마다 결승 시각과 기절·대시 횟수를 센다.
    /// 물리 몸이 없어 "겹치면 밀어내기"만 빠진다.
    /// </summary>
    public static class FlappyBotRaceCheck
    {
        private const float Dt = 0.02f;

        private sealed class NoBridge : IMotionBridge
        {
            public void SyncTransforms() { }
            public System.Numerics.Vector3 Depenetrate(Entity entity) => System.Numerics.Vector3.Zero;
            public void Separate(Entity entity) { }
            public void PushMotion(Entity entity) { }
        }

        public sealed class Result { public int Number, Stuns, Dashes; public float FinishSeconds = -1f, X; public List<int> StunAt = new List<int>(); public List<Crash> Crashes = new List<Crash>(); }

        /// <summary>한 번 부딪힌 기록: 언제(초) · 어디 · 무엇에.</summary>
        public struct Crash { public float Seconds, X, Y; public string Into; }

        public static string Run(int seed, out List<Result> results, int bots = 3, float seconds = 150f,
                                 float? stunTime = null, float? invulnTime = null, FlappyBotSkill? everyone = null)
        {
            results = new List<Result>();
            if (FlappyClassicCourseBuilder.TryReadConfig(out LOP.MasterData.FlappyConfig cfg) == false) { return "[봇 경주] FlappyConfig를 못 읽었다."; }
            var config = new FlappyConfig(cfg.ForwardSpeed, cfg.FlapImpulse, cfg.Gravity, cfg.MaxFallSpeed, cfg.BodyRadius, cfg.BodyHeight, cfg.Restitution,
                stunTime: stunTime ?? cfg.StunTime, invulnTime: invulnTime ?? cfg.InvulnTime, dashMult: cfg.DashMult, dashDuration: cfg.DashDuration, dashChargeBase: cfg.DashChargeBase,
                dashChargeDive: cfg.DashChargeDive, finishBrake: cfg.FinishBrake, dashChargeMinFall: cfg.DashChargeMinFall, bodyLength: cfg.BodyLength,
                headRadius: cfg.HeadRadius, headUp: cfg.HeadUp, headBack: cfg.HeadBack);
            FlappyMapRules marker = Object.FindFirstObjectByType<FlappyMapRules>();
            FinishLine finish = Object.FindFirstObjectByType<FinishLine>(FindObjectsInactive.Include);
            List<Vector3> spawns = SpawnPlacement.Arrange(Object.FindObjectsByType<SpawnPoint>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            if (marker == null || finish == null || spawns.Count == 0) { return "[봇 경주] 열린 맵이 없다."; }

            var rules = new FlappyMapRulesField();
            rules.Set(marker.Chaser, marker.ManualDash, marker.MoteCharge, marker.MoteValue, marker.MoteReach, marker.DiveCharge, marker.DiveMinFallRatio, marker.DiveRate, marker.StunLoss,
                      null, marker.DiveStartRate, marker.DiveRampSeconds, marker.DiveFullRate);
            if (marker.EvenStart) { rules.SetEvenStart(spawns.Max(p => p.y), marker.FirstGateLow); }
            var pendulums = new FlappyPendulumField(); var lifts = new FlappyLiftField(); var rocks = new FlappyRockfallField();
            var cycles = new FlappyCycleMoverField(); var paths = new FlappyPathMoverField();
            foreach (var m in Object.FindObjectsByType<FlappyPendulum>(FindObjectsSortMode.None)) { pendulums.Add(m); }
            foreach (var m in Object.FindObjectsByType<FlappyLift>(FindObjectsSortMode.None)) { lifts.Add(m); }
            foreach (var m in Object.FindObjectsByType<FlappyRockfall>(FindObjectsSortMode.None)) { rocks.Add(m); }
            foreach (var m in Object.FindObjectsByType<FlappyCycleMover>(FindObjectsSortMode.None)) { cycles.Add(m); }
            foreach (var m in Object.FindObjectsByType<FlappyPathMover>(FindObjectsSortMode.None)) { paths.Add(m); }

            int mask = LayerMask.GetMask("Default", FlappyHologram.LayerName);
            var registry = new EntityRegistry();
            var dash = new FlappyDashSystem(config, rules);
            var stun = new FlappyStunSystem(config);
            var world = new FlappyWorld(registry, new WorldEventBuffer(), new FlappyMoveSystem(config), stun, dash,
                new FinishSystem(new FinishLineBounds(FinishAxis.X), FinishAxis.X, increasing: true), new FlappyWindmillField(), new FlappyBoostPadField(),
                new GameFramework.Physics.UnityCollisionQuery(), new NoBridge(), mask, pendulums, null, lifts, rocks, null, null, cycles, paths);
            const long start = 100;
            world.GameplayStartTick = start;
            var sight = new FlappyBotSight(world.PoseMovers, mask);
            var birds = new List<Entity>();
            var pilots = new List<FlappyBotPilot>();
            for (int i = 0; i < bots; i++)
            {
                var e = new Entity($"bot-{i + 1}");
                e.Add(new GameFramework.World.Transform { Position = new System.Numerics.Vector3(spawns[(i + 1) % spawns.Count].x, spawns[(i + 1) % spawns.Count].y, 0f) });
                e.Add(new Velocity());
                e.Add(FlappyBodyShape.For(config));
                FlappyHead head = FlappyBodyShape.HeadFor(config);
                if (head.Exists) { e.Add(new FlappyHeadShape(head)); }
                e.Add(new EntityKind(EntityType.Character));
                e.Add(new FlappyStun()); e.Add(new FlappyDash()); e.Add(new InputBuffer()); e.Add(new Simulated());
                registry.Add(e);
                birds.Add(e);
                pilots.Add(new FlappyBotPilot(config, rules, sight, paths, everyone ?? FlappyBotSkill.ForNumber(i + 1), seed * 31 + i, Dt));
                results.Add(new Result { Number = i + 1 });
            }
            FlappySceneMovers rest = FlappySceneMovers.Collect();   // 끝나면 장애물을 구운 자세로 되돌린다
            try
            {
            float goal = finish.transform.position.x;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            double worst = 0, thinking = 0;
            int slow = 0;
            int ticks = Mathf.RoundToInt(seconds / Dt);
            for (long t = 1; t < start + ticks && results.Any(r => r.FinishSeconds < 0f); t++)
            {
                double t0 = watch.Elapsed.TotalMilliseconds;
                sight.Advance(t, Dt);
                for (int i = 0; i < bots; i++)
                {
                    bool flap = false, press = false;
                    if (t >= start && results[i].FinishSeconds < 0f) { pilots[i].Think(t, FlappyBotBodyOf.Read(birds[i], config), out flap, out press); }
                    else if (start - t == 2 + 2 * i) { pilots[i].Prepare(start, FlappyBotBodyOf.Read(birds[i], config)); }
                    birds[i].Get<InputBuffer>().Current = new InputCommand { Jump = flap, Dash = press };
                    if (press) { results[i].Dashes++; }
                }
                double took = watch.Elapsed.TotalMilliseconds - t0;
                if (t >= start - 2 * bots) { worst = System.Math.Max(worst, took); thinking += took; if (took > 10d) { slow++; } }
                var before = birds.Select(b => b.Get<FlappyStun>().StunRemaining).ToArray();
                world.Tick(t, Dt);
                for (int i = 0; i < bots; i++)
                {
                    if (results[i].FinishSeconds >= 0f) { continue; }
                    results[i].X = birds[i].Get<GameFramework.World.Transform>().Position.X;
                    if (birds[i].Get<FlappyStun>().StunRemaining > before[i])
                    {
                        results[i].Stuns++;
                        results[i].StunAt.Add((int)results[i].X);
                        float y = birds[i].Get<GameFramework.World.Transform>().Position.Y;
                        results[i].Crashes.Add(new Crash { Seconds = (t - start) * Dt, X = results[i].X, Y = y, Into = Nearest(new Vector3(results[i].X, y + cfg.BodyHeight * 0.5f, 0f), mask) });
                    }
                    if (results[i].X >= goal) { results[i].FinishSeconds = (t - start) * Dt; }
                }
            }
            var sb = new StringBuilder($"[봇 경주] 씨앗 {seed} · 움직이는 콜라이더 {sight.MoverCount} · 생각 평균 {thinking / ticks:F2} ms, 최악 {worst:F1} ms, 10 ms 넘은 틱 {slow} · {watch.ElapsedMilliseconds / 1000f:F0}초 걸림\n");
            foreach (Result r in results)
            {
                sb.AppendLine($"  봇 {r.Number}: {(r.FinishSeconds >= 0f ? $"{r.FinishSeconds:F1}초 완주" : $"{r.X:F0} m에서 끝")} · 기절 {r.Stuns} · 대시 {r.Dashes} · 박은 곳 {string.Join(",", r.StunAt)}");
            }
            return sb.ToString();
            }
            finally { rest.Restore(); }
        }

        private static string Nearest(Vector3 body, int mask)
        {
            Collider best = null;
            float gap = float.MaxValue;
            foreach (Collider c in Physics.OverlapSphere(body, 1.5f, mask))
            {
                float d = c is MeshCollider m && m.convex == false ? 0.6f : Vector3.Distance(c.ClosestPoint(body), body);
                if (d < gap) { gap = d; best = c; }
            }
            return best == null ? "?" : $"{best.transform.parent?.name}/{best.name}";
        }
    }
}
