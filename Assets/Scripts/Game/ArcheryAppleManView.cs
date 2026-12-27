using System.Collections.Generic;
using GameFramework;
using MessagePipe;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 사과맨을 무대에 올리고 내린다. 자리는 과녁(사과·몸)의 움직임을 그대로 읽고, 사과가 먹혔는지는 서버 상태를, 몸이 맞았는지는
    /// 적중 사건을 듣는다. 판정이 끝난 뒤의 춤과 퇴장은 여기만의 연출이다.
    /// </summary>
    public sealed class ArcheryAppleManView : IStartable, ILateTickable, System.IDisposable
    {
        private const float DanceSeconds = 1.4f;
        private const float ProudSeconds = 0.9f;
        private const float DropSeconds = 0.25f;
        private const float FlinchSeconds = 0.45f;
        private const float OuchSeconds = 0.6f;
        /// <summary>화살이 사과 가장자리에서 이만큼(m) 안쪽으로 스쳐 가면 움찔한다.</summary>
        private const float NearMissM = 0.6f;

        private readonly ArcheryCourse course;
        private readonly ArcheryWorld world;
        private readonly ArcheryConfig config;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly ArcheryConsumed consumed;
        private readonly ArcheryShouts shouts;
        private readonly IArcherySound sound;
        private readonly ISubscriber<WorldEventBatchToC> batchSubscriber;

        private readonly List<ArcheryTarget> volley = new List<ArcheryTarget>();
        private readonly List<Act> acts = new List<Act>();
        private System.IDisposable subscription;
        private int staged = -1;

        //  무대에 오른 한 명.
        private sealed class Act
        {
            public ArcheryAppleManFigure Figure;
            public GameObject Stage;
            public ArcheryTarget Apple, Body;
            public double EndedTick = -1d;      // 걷기가 끝난 시각(사과가 먹혔거나 시간이 다 됐다)
            public bool Eaten, Flinched;
            public float FlinchAt = -10f, OuchAt = -10f;
        }

        public ArcheryAppleManView(ArcheryCourse course, ArcheryWorld world, ArcheryConfig config, GameFramework.Runner.IRunner runner,
                                   ArcheryConsumed consumed, ArcheryShouts shouts, IArcherySound sound,
                                   ISubscriber<WorldEventBatchToC> batchSubscriber)
        {
            this.course = course; this.world = world; this.config = config; this.runner = runner; this.consumed = consumed;
            this.shouts = shouts; this.sound = sound; this.batchSubscriber = batchSubscriber;
        }

        public void Start()
        {
            if (config.AppleMan != null) { subscription = batchSubscriber.Subscribe(OnBatch); }
        }

        private void OnBatch(WorldEventBatchToC msg)
        {
            foreach (var rec in msg.Events)
            {
                if (rec.EventCase != WorldEventToC.EventOneofCase.ArcheryHit) { continue; }
                var hit = rec.ArcheryHit;
                foreach (var act in acts)
                {
                    if (act.Eaten || act.Body.WaveIndex != hit.WaveIndex || act.Body.SlotIndex != hit.SlotIndex) { continue; }
                    act.OuchAt = Time.time;
                    shouts.Say(act.Figure.Root.transform.position + Vector3.up * 2f, "거긴 아니지!");
                }
            }
        }

        public void LateTick()
        {
            if (config.AppleMan == null || runner?.tickUpdater == null || runner.tickUpdater.interval <= 0d)
            {
                return;
            }
            float interval = (float)runner.tickUpdater.interval;
            double renderTick = (runner.tickUpdater.elapsedTime - interval) / interval;
            StageIfDue(renderTick, interval);
            for (int i = acts.Count - 1; i >= 0; i--)
            {
                if (Play(acts[i], renderTick, interval) == false)
                {
                    Remove(acts[i]);
                    acts.RemoveAt(i);
                }
            }
        }

        private void StageIfDue(double renderTick, float interval)
        {
            var s = config.Catapult;
            long start = world.GameplayStartTick;
            int v = ArcheryCatapultSchedule.VolleyIndexAt(s, (long)System.Math.Floor(renderTick), start);
            if (v == staged || ArcheryAppleMan.AppearsAt(s, v) == false)
            {
                return;
            }
            long launch = ArcheryCatapultSchedule.LaunchTick(s, v, start);
            //  다른 과녁과 같은 때(발사 0.25초 전)에 불쑥 올라온다. 이미 다 지나간 무리면 올리지 않는다.
            if (ArcheryCatapultSpawnPop.IsRevealing(renderTick, launch, interval) == false && renderTick < launch) { return; }
            course.Fill(volley, v, start);
            if (volley.Count == 0) { return; }   // 맵 씬이 아직 안 떴다
            staged = v;
            foreach (var apple in volley)
            {
                //  도중에 들어왔는데 사과가 이미 먹혔으면 올리지 않는다.
                if (apple.LinkedSlot < 0 || consumed.IsTargetGone(apple.WaveIndex, apple.SlotIndex) || ArcheryTargetMotion.IsAlive(apple, System.Math.Max(renderTick, launch), interval) == false) { continue; }
                var body = volley.Find(t => t.SlotIndex == apple.LinkedSlot);
                acts.Add(new Act
                {
                    Apple = apple, Body = body, Stage = null,
                    Figure = new ArcheryAppleManFigure(v / s.VolleysPerRound, body.Radius, apple.Radius, config.AppleMan.AppleRise),
                });
                BuildStage(acts[acts.Count - 1], interval);
            }
        }

        //  걷는 길 전체에 놓인 낮은 무대. 길이가 정해져 있어 어디까지 걸을지 눈으로 읽힌다.
        private static void BuildStage(Act act, float interval)
        {
            Vector3 from = act.Body.Origin;
            Vector3 to = from + act.Body.Drift * act.Body.LifetimeSeconds;
            Vector3 along = to - from;
            act.Stage = new GameObject("ArcheryAppleManStage");
            act.Stage.transform.rotation = Quaternion.LookRotation(act.Body.Facing);
            float length = along.magnitude + 1.9f;
            float height = Mathf.Max(0.3f, from.y - ArcheryAppleManFigure.FootDrop);
            var red = act.Figure.Make(new Color(0.82f, 0.2f, 0.25f));
            var cream = act.Figure.Make(new Color(1f, 0.94f, 0.8f));
            ArcheryAppleManFigure.Solid(PrimitiveType.Cube, act.Stage.transform, Vector3.up * (-height * 0.5f), new Vector3(length, height, 1.5f), red);
            ArcheryAppleManFigure.Solid(PrimitiveType.Cube, act.Stage.transform, Vector3.up * -0.05f, new Vector3(length + 0.1f, 0.12f, 1.6f), cream);
            int stripes = Mathf.Max(2, Mathf.RoundToInt(length / 1.1f));
            for (int i = 0; i < stripes; i++)
            {
                float x = ((i + 0.5f) / stripes - 0.5f) * length;
                ArcheryAppleManFigure.Solid(PrimitiveType.Cube, act.Stage.transform, new Vector3(x, -height * 0.5f, 0.76f),
                                            new Vector3(0.32f, height, 0.02f), cream);
            }
        }

        private bool Play(Act act, double renderTick, float interval)
        {
            long launch = act.Body.SpawnTick;
            double walkEnd = launch + act.Body.LifetimeSeconds / interval;
            //  내 화면은 서버보다 앞서 간다 — 걷기 끝에 맞은 소식은 손을 흔들기 시작한 뒤에 온다. 그때라도 춤으로 바꾼다.
            if (act.Eaten == false && consumed.IsTargetGone(act.Apple.WaveIndex, act.Apple.SlotIndex))
            {
                act.EndedTick = renderTick;
                act.Eaten = true;
                act.Figure.TakeApple();
                shouts.Say(act.Figure.Root.transform.position + Vector3.up * 2f, "무사 퇴근!");
            }
            else if (act.EndedTick < 0d && renderTick >= walkEnd)
            {
                act.EndedTick = walkEnd;
                sound.Play(ArcherySfx.TaDa, 0.5f);
            }

            float since = act.EndedTick < 0d ? 0f : (float)((renderTick - act.EndedTick) * interval);
            float stay = act.Eaten ? DanceSeconds : ProudSeconds;
            if (act.EndedTick >= 0d && since >= stay + DropSeconds)
            {
                return false;
            }

            double at = System.Math.Min(act.EndedTick < 0d ? renderTick : act.EndedTick, walkEnd);
            Vector3 feetless = ArcheryTargetMotion.PositionAt(act.Body, at, interval);
            float shown = act.EndedTick < 0d ? ArcheryCatapultSpawnPop.GrowAt(renderTick, launch, interval)
                                             : 1f - Mathf.Clamp01((since - stay) / DropSeconds);
            //  무대째 땅에서 솟았다가 땅으로 내려간다.
            Vector3 sink = Vector3.up * (-(1f - shown) * (feetless.y + 1.7f));
            act.Figure.Root.transform.SetPositionAndRotation(feetless + sink, Quaternion.LookRotation(act.Body.Facing));
            act.Stage.transform.position = act.Body.Origin + act.Body.Drift * (act.Body.LifetimeSeconds * 0.5f)
                                         + Vector3.down * ArcheryAppleManFigure.FootDrop + sink;

            if (act.EndedTick < 0d) { WatchNearMiss(act, renderTick, interval); }
            var doing = act.EndedTick < 0d ? ArcheryAppleManAct.Walk : act.Eaten ? ArcheryAppleManAct.Dance : ArcheryAppleManAct.Proud;
            float heading = Mathf.Sign(Vector3.Dot(act.Body.Drift, ArcheryTargetMotion.ShooterRightAxis(act.Body.Facing)));
            act.Figure.Pose(doing, (float)((renderTick - launch) * interval), heading,
                            Fade(act.FlinchAt, FlinchSeconds), Fade(act.OuchAt, OuchSeconds));
            return true;
        }

        private static float Fade(float startedAt, float seconds) => Mathf.Clamp01(1f - (Time.time - startedAt) / seconds);

        //  아슬하게 스친 화살에 움찔한다. 등장마다 한 번만 — 되풀이하면 금방 질린다.
        private void WatchNearMiss(Act act, double renderTick, float interval)
        {
            if (act.Flinched) { return; }
            var shots = world.Shots;
            for (int i = 0; i < shots.Count; i++)
            {
                if (IsNearMiss(shots[i], act.Apple, renderTick, interval) == false) { continue; }
                act.Flinched = true;
                act.FlinchAt = Time.time;
                sound.Play(ArcherySfx.Whoops, 0.6f);
                return;
            }
        }

        /// <summary>방금(0.1초 안에) 사과를 안 맞히고 바로 곁을 지나갔나.</summary>
        internal static bool IsNearMiss(in ArcheryShot shot, in ArcheryTarget apple, double renderTick, float interval)
        {
            Vector3 forward = -apple.Facing;
            float approach = Vector3.Dot(shot.Velocity, forward);
            if (approach <= 1f) { return false; }
            float seconds = Vector3.Dot(apple.Origin - shot.Origin, forward) / approach;
            float ago = (float)((renderTick - shot.FireTick) * interval) - seconds;
            if (seconds < 0f || ago < 0f || ago > 0.1f) { return false; }
            Vector3 miss = ArcheryTrajectory.PositionAt(shot, seconds)
                         - ArcheryTargetMotion.PositionAt(apple, shot.FireTick + seconds / interval, interval);
            float distance = miss.magnitude;
            return distance > apple.Radius && distance < apple.Radius + NearMissM && miss.y > -apple.Radius;
        }

        private static void Remove(Act act)
        {
            act.Figure.Destroy();
            ArcheryAppleManFigure.Remove(act.Stage);
        }

        public void Dispose()
        {
            subscription?.Dispose();
            foreach (var act in acts) { Remove(act); }
            acts.Clear();
        }
    }
}
