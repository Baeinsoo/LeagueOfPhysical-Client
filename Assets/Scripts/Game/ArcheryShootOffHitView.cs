using System;
using System.Collections.Generic;
using GameFramework;
using MessagePipe;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    public enum ArcheryHitTone { Bull, Hit, Miss }

    /// <summary>내 화살 결과를 알리는 큰 글자.</summary>
    public readonly struct ArcheryBigHit
    {
        public readonly string Text;
        public readonly ArcheryHitTone Tone;
        public readonly float At;

        public ArcheryBigHit(string text, ArcheryHitTone tone, float at)
        {
            Text = text;
            Tone = tone;
            At = at;
        }
    }

    /// <summary>남의 화살이 꽂힌 자리에 뜨는 이름과 점수.</summary>
    public readonly struct ArcheryScorePop
    {
        public readonly string ShooterId;
        public readonly int Points;
        public readonly Vector3 World;

        public ArcheryScorePop(string shooterId, int points, Vector3 world)
        {
            ShooterId = shooterId;
            Points = points;
            World = world;
        }
    }

    /// <summary>
    /// 물풍선 양궁에서 화살이 과녁에 맞는 순간 — 과녁이 휘청이고, 내 점수가 크게 뜨고, 10점이면 색종이가 터진다.
    /// 휘청임은 화살이 화면에서 꽂힐 때, 점수와 색종이는 서버가 점수를 확정한 뒤에 나온다. 숫자는 모두 <see cref="ArcheryFeelSettings"/>에 있다.
    /// </summary>
    public sealed class ArcheryShootOffHitView : IStartable, ITickable, IDisposable
    {
        //  과녁 면을 이만큼 지나치면 빗나간 것으로 본다(m).
        private const float PassedMeters = 0.5f;

        private readonly ArcheryCourse course;
        private readonly ArcheryWorld world;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly ArcheryArrowStickSystem stickSystem;
        private readonly ArcheryArrowLandings landings;
        private readonly ArcheryCatapultHitFxView fx;
        private readonly ArcheryFeelSettings feel;
        private readonly ArcheryTargetWobble wobble;
        private readonly IGameDataStore gameDataStore;
        private readonly ISubscriber<WorldEventBatchToC> batchSubscriber;
        private readonly IArcherySound sound;

        private readonly ArcheryShotScores scores = new ArcheryShotScores();
        private readonly Queue<ArcheryScorePop> pops = new Queue<ArcheryScorePop>();
        private IDisposable subscription;
        private float burstAt = float.PositiveInfinity;
        private int burstPoints;
        private (string shooterId, long fireTick) burstShot;
        private float myLandedAt = float.NegativeInfinity;

        public ArcheryShootOffHitView(ArcheryCourse course, ArcheryWorld world, GameFramework.Runner.IRunner runner,
                                      ArcheryArrowStickSystem stickSystem, ArcheryArrowLandings landings,
                                      ArcheryCatapultHitFxView fx, ArcheryFeelSettings feel, ArcheryTargetWobble wobble,
                                      IGameDataStore gameDataStore, ISubscriber<WorldEventBatchToC> batchSubscriber,
                                      IArcherySound sound)
        {
            this.course = course;
            this.world = world;
            this.runner = runner;
            this.stickSystem = stickSystem;
            this.landings = landings;
            this.fx = fx;
            this.feel = feel;
            this.wobble = wobble;
            this.gameDataStore = gameDataStore;
            this.batchSubscriber = batchSubscriber;
            this.sound = sound;
        }

        /// <summary>내 화살의 마지막 결과. 아직 없으면 글이 null.</summary>
        public ArcheryBigHit Big { get; private set; }

        /// <summary>내 10점이 터지는 시각(멈칫이 끝난 뒤). 화면 떨림과 번쩍임이 여기서 시작한다.</summary>
        public float BullAt { get; private set; } = float.NegativeInfinity;

        public bool TryTakePop(out ArcheryScorePop pop) => pops.TryDequeue(out pop);

        /// <summary>내 결과에 띄울 글. <paramref name="offCenter"/>는 과녁 반지름을 1로 본 거리(모르면 1).</summary>
        public static string BigTextOf(int points, float offCenter, ArcheryFeelSettings feel)
        {
            if (points >= 10) { return offCenter < feel.deadCenter ? "한가운데!!" : "10점!"; }
            if (points == 9 && offCenter < feel.nearMiss) { return "아깝다! 9점"; }
            return points > 0 ? points + "점" : "빗나감";
        }

        /// <summary>나타날 때 크게 떴다가 조여들고, 끝에서 사라진다.</summary>
        public static bool BigTextAt(float elapsed, ArcheryFeelSettings feel, out float scale, out float alpha)
        {
            float k = elapsed / feel.bigTextSeconds;
            scale = Mathf.Lerp(feel.bigTextStartScale, 1f, Mathf.InverseLerp(0f, 0.14f, k));
            alpha = Mathf.InverseLerp(0f, 0.14f, k) * Mathf.InverseLerp(1f, 0.75f, k);
            return k >= 0f && k < 1f;
        }

        public void Start()
        {
            if (course.IsShootOff == false)
            {
                return;
            }
            subscription = batchSubscriber.Subscribe(OnBatch);
            landings.Landed += OnLanded;
        }

        public void Dispose()
        {
            subscription?.Dispose();
            landings.Landed -= OnLanded;
        }

        public void Tick()
        {
            if (course.IsShootOff == false || runner?.tickUpdater == null || runner.tickUpdater.interval <= 0d)
            {
                return;
            }
            float now = Time.time;
            wobble.Step(Time.deltaTime, feel.wobbleStiffness, feel.wobbleDamping);
            FindMisses();
            while (scores.TryTake(now, out string shooterId, out long fireTick, out int points))
            {
                Tell(shooterId, fireTick, points, now);
            }
            if (now >= burstAt)
            {
                burstAt = float.PositiveInfinity;
                Burst();
            }
        }

        private void OnBatch(WorldEventBatchToC msg)
        {
            foreach (var rec in msg.Events)
            {
                if (rec.EventCase == WorldEventToC.EventOneofCase.ArcheryHit)
                {
                    var hit = (ArcheryTargetHitEvent)WorldEventWire.FromWire(rec);
                    scores.Score(hit.shooterId, hit.fireTick, hit.points, Time.time);
                }
            }
        }

        private void OnLanded(ArcheryArrowLanding landing)
        {
            if (landing.Kind != ArcheryLandingKind.Target)
            {
                return;   // 빗나감은 FindMisses가 알린다
            }
            scores.Land(landing.ShooterId, landing.FireTick);
            if (TryFaceOffset(landing.ShooterId, landing.FireTick, out int wave, out var offset))
            {
                bool mine = landing.ShooterId == gameDataStore.userEntityId;
                wobble.Kick(wave, Side(offset) * (mine ? feel.wobbleKick : feel.wobbleOtherKick));
                if (mine)
                {
                    myLandedAt = Time.time;
                    wobble.Hold(feel.hitStopSeconds);
                }
            }
        }

        //  땅이나 관중석에 닿기를 기다리지 않고, 과녁을 지나치면 바로 빗나갔다고 알린다.
        private void FindMisses()
        {
            var lane = course.SharedLane;
            if (lane.HasValue == false)
            {
                return;
            }
            double interval = runner.tickUpdater.interval;
            double renderTick = (runner.tickUpdater.elapsedTime - interval) / interval;
            var shots = world.Shots;
            for (int i = 0; i < shots.Count; i++)
            {
                var shot = shots[i];
                var center = course.ShootOffCenterAt(course.IndexAt(shot.FireTick, world.GameplayStartTick));
                float seconds = (float)((renderTick - shot.FireTick) * interval);
                if (center.HasValue == false || seconds <= 0f
                    || stickSystem.HasPassedUntouched(shot.ShooterId, shot.FireTick, (long)Math.Ceiling(renderTick)) == false)
                {
                    continue;
                }
                Vector3 at = ArcheryTrajectory.PositionAt(shot, seconds);
                if (Vector3.Dot(at - center.Value, lane.Value.Forward) > PassedMeters)
                {
                    Miss(shot.ShooterId, shot.FireTick, at);
                }
            }
        }

        private void Miss(string shooterId, long fireTick, Vector3 at)
        {
            if (scores.TryMiss(shooterId, fireTick) == false)
            {
                return;
            }
            if (shooterId == gameDataStore.userEntityId)
            {
                Big = new ArcheryBigHit(BigTextOf(0, 1f, feel), ArcheryHitTone.Miss, Time.time);
            }
            else
            {
                pops.Enqueue(new ArcheryScorePop(shooterId, 0, at));
            }
        }

        private void Tell(string shooterId, long fireTick, int points, float now)
        {
            bool known = TryStuckPoint(shooterId, fireTick, out var at);
            if (shooterId != gameDataStore.userEntityId)
            {
                if (known) { pops.Enqueue(new ArcheryScorePop(shooterId, points, at)); }
                return;
            }

            float offCenter = 1f;
            bool bull = points >= 10;
            if (TryFaceOffset(shooterId, fireTick, out int wave, out var offset))
            {
                offCenter = offset.magnitude;
                if (bull)
                {
                    wobble.Boost(wave, Side(offset) * feel.wobbleBullKick);
                }
            }
            Big = new ArcheryBigHit(BigTextOf(points, offCenter, feel), bull ? ArcheryHitTone.Bull : ArcheryHitTone.Hit, now);
            //  점수가 늦게 왔으면 이미 멈칫할 만큼 지났으니 바로 터진다.
            float releaseAt = bull ? Mathf.Max(now, myLandedAt + feel.hitStopSeconds) : now;
            if (bull)
            {
                BullAt = releaseAt;
                sound.Play(ArcherySfx.Nice, 0.9f);
            }
            else
            {
                wobble.Release();
            }
            if (known && (bull || points >= feel.goodPoints))
            {
                burstAt = releaseAt;
                burstPoints = points;
                burstShot = (shooterId, fireTick);
            }
        }

        private void Burst()
        {
            if (TryStuckPoint(burstShot.shooterId, burstShot.fireTick, out var at) == false)
            {
                return;
            }
            var lane = course.SharedLane;
            if (lane.HasValue) { at -= lane.Value.Forward * 0.2f; }   // 과녁에 파묻히지 않게 앞으로
            if (burstPoints < 10)
            {
                fx.Burst(feel.goodConfetti.ToBurst(), at);
                return;
            }
            fx.Burst(feel.bullConfetti.ToBurst(), at);
            foreach (var ring in feel.bullRings)
            {
                fx.Ring(ring.ToRing(), at);
            }
        }

        //  지금 그 화살이 꽂혀 있는 자리. 과녁이 움직이므로 맞은 순간의 자리를 쓰면 늦은 만큼 어긋난다.
        private bool TryStuckPoint(string shooterId, long fireTick, out Vector3 at)
        {
            at = default;
            if (stickSystem.TryGetImpact(shooterId, fireTick, out var impact) == false
                || stickSystem.TryGetTarget(impact.Wave, impact.Slot, out var target) == false)
            {
                return false;
            }
            double interval = runner.tickUpdater.interval;
            double renderTick = (runner.tickUpdater.elapsedTime - interval) / interval;
            at = ArcheryTargetMotion.PositionAt(target, renderTick, (float)interval) + impact.OffsetFromTarget;
            return true;
        }

        private bool TryFaceOffset(string shooterId, long fireTick, out int wave, out Vector2 offset)
        {
            wave = -1;
            offset = default;
            if (stickSystem.TryGetImpact(shooterId, fireTick, out var impact) == false
                || stickSystem.TryGetTarget(impact.Wave, impact.Slot, out var target) == false)
            {
                return false;
            }
            wave = impact.Wave;
            offset = ArcheryImpactLog.ToFaceOffset(impact.OffsetFromTarget, target.Facing, target.Radius);
            return true;
        }

        //  맞은 쪽이 뒤로 밀린다.
        private static float Side(Vector2 offset) => offset.x > 0f ? -1f : 1f;
    }
}
