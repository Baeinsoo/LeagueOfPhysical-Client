using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LOP.MapTools;
using UnityEditor;
using UnityEngine;
using GP = LOP.MapTools.GrandPrixCourse;

namespace LOP.EditorTools
{
    /// <summary>
    /// 광산 그랑프리 갇힘 검사. 통과 검사는 "안 닿고 가는 길"만 보므로, <b>부딪힌 뒤 영영 못 빠져나오는 자리</b>는 못 본다(12-26 실제 판에서
    /// 파이프 테의 턱에 앉아 갇혔다). 앞이 막힌 자리마다 진짜 이동 커널로 여러 버릇(가만히 · 계속 · 몇 번만)을 굴려, 하나로도 못 나가면 갇힘이다.
    /// <para>움직이는 장애물은 뺀다 — 기절한 새는 그것들을 통과한다. 땅처럼 막는 발판(<see cref="LOP.FlappyCycleMover.Solid"/>)만 구운 자세로 남긴다.</para>
    /// </summary>
    public static class FlappyGrandPrixStuckCheck
    {
        private const string LogPath = "Logs/grand-prix-stuck-check.txt";
        private const float Dt = 0.02f, StepX = 0.2f, StepY = 0.1f, EscapeDistance = 2.5f, Cluster = 1.5f;
        private const int MaxTicks = 200, FlapEvery = 12;
        private static readonly int[] FlapCounts = { 0, 100, 1, 2, 3, 5, 8 };

        [MenuItem("LOP/Debug/Flappy 광산 그랑프리 갇힘 검사")]
        public static void RunFromMenu() => Debug.Log(Run(out _));

        /// <param name="stuck">갇히는 자리 묶음의 수. 검사를 못 했으면 -1.</param>
        public static string Run(out int stuck, float from = 0f, float to = GP.Length)
        {
            stuck = -1;
            if (FlappyClassicCourseBuilder.TryReadConfig(out LOP.MasterData.FlappyConfig cfg) == false) { return "[그랑프리 갇힘 검사] FlappyConfig를 못 읽었다."; }
            LOP.FlappyHead head = cfg.HeadRadius > 0f ? new LOP.FlappyHead(cfg.HeadRadius, cfg.HeadUp, cfg.HeadBack) : LOP.FlappyHead.None;
            int mask = LayerMask.GetMask("Default", FlappyHologram.LayerName);
            var inner = new GameFramework.Physics.UnityCollisionQuery();
            var query = new LOP.FlappyTwoCircleQuery();
            var off = new List<Collider>();
            foreach (var m in Object.FindObjectsByType<LOP.FlappyCycleMover>(FindObjectsSortMode.None)) { if (m.Solid == false) { off.AddRange(m.GetComponentsInChildren<Collider>()); } }
            foreach (var m in Object.FindObjectsByType<LOP.FlappyPathMover>(FindObjectsSortMode.None)) { off.AddRange(m.GetComponentsInChildren<Collider>()); }
            foreach (var m in Object.FindObjectsByType<LOP.FlappyRockfall>(FindObjectsSortMode.None)) { off.AddRange(m.GetComponentsInChildren<Collider>()); }
            off = off.Where(c => c.enabled).ToList();

            var watch = System.Diagnostics.Stopwatch.StartNew();
            var found = new List<Vector2>();
            int free = 0, blocked = 0;
            try
            {
                foreach (Collider c in off) { c.enabled = false; }
                Physics.SyncTransforms();
                for (float x = from; x < to; x += StepX)
                {
                    for (float y = (float)GP.Floor(x); y < (float)GP.Ceil(x); y += StepY)
                    {
                        var foot = new Vector3(x, y, 0f);
                        if (Overlaps(foot)) { continue; }
                        free++;
                        if (Step(foot, 0f).x - x > cfg.ForwardSpeed * Dt * 0.5f) { continue; }
                        blocked++;
                        if (FlapCounts.Any(n => Escapes(foot, n)) == false) { found.Add(new Vector2(x, y + cfg.BodyRadius)); }
                    }
                }
            }
            finally
            {
                foreach (Collider c in off) { c.enabled = true; }
                Physics.SyncTransforms();
            }

            var groups = new List<(Vector2 at, int count)>();
            foreach (Vector2 p in found)
            {
                int g = groups.FindIndex(q => Vector2.Distance(q.at, p) < Cluster);
                if (g < 0) { groups.Add((p, 1)); } else { groups[g] = (groups[g].at, groups[g].count + 1); }
            }
            stuck = groups.Count;
            var sb = new StringBuilder();
            sb.AppendLine($"[그랑프리 갇힘 검사] x {from:F0}~{to:F0} · 자리 {free} · 앞이 막힌 자리 {blocked} · 갇힘 {found.Count}자리 {groups.Count}묶음 · {watch.ElapsedMilliseconds / 1000f:F0}초");
            foreach (var g in groups) { sb.AppendLine($"  ✘ x {g.at.x:F1} · 몸 높이 {g.at.y:F1} · {g.count}자리"); }
            Directory.CreateDirectory("Logs");
            File.WriteAllText(LogPath, sb.ToString());
            return sb.ToString();

            bool Overlaps(Vector3 foot)
            {
                Vector3 center = foot + Vector3.up * cfg.BodyRadius;
                return Physics.CheckSphere(center, cfg.BodyRadius, mask, QueryTriggerInteraction.Ignore)
                    || (head.Exists && Physics.CheckSphere(head.CenterFrom(center), head.Radius, mask, QueryTriggerInteraction.Ignore));
            }

            Vector3 Step(Vector3 foot, float vy)
            {
                query.Reset(inner, head);
                return KinematicMover.Move(new KinematicMoveInput(foot, new Vector3(cfg.ForwardSpeed, vy, 0f), cfg.BodyRadius, cfg.BodyHeight, Dt, mask,
                    stepOffset: 0f, groundProbe: 0f, lyingLength: 0f), query).position;
            }

            bool Escapes(Vector3 foot, int flaps)
            {
                float x0 = foot.x, vy = 0f;
                for (int t = 0; t < MaxTicks; t++)
                {
                    vy = t % FlapEvery == 0 && t / FlapEvery < flaps ? cfg.FlapImpulse : Mathf.Max(-cfg.MaxFallSpeed, vy - cfg.Gravity * Dt);
                    foot = Step(foot, vy);
                    if (foot.x - x0 >= EscapeDistance) { return true; }
                }
                return false;
            }
        }
    }
}
