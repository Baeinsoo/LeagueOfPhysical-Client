using System;
using System.Collections.Generic;
using GameFramework;
using MessagePipe;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    public enum ArcheryHitTone { Bull, Hit, Miss, Perfect }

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
    /// 절벽 양궁에서 화살이 과녁에 맞는 순간 — 과녁이 휘청이고, 내 점수가 크게 뜨고, 10점이면 색종이가 터진다.
    /// 모두 내 화살이 화면에서 꽂히는 순간 시작한다. 점수를 정하는 것은 서버지만 소식이 0.2초 넘게 늦게 와서, 꽂힌 자리를 서버와
    /// 같은 규칙으로 채점해 먼저 보여 주고 서버 점수가 다르면 고친다. 숫자는 모두 <see cref="ArcheryFeelSettings"/>에 있다.
    /// </summary>
    public sealed class ArcheryShootOffHitView : IStartable, ITickable, IDisposable
    {
        //  과녁 면을 이만큼 지나치면 빗나간 것으로 본다(m).
        private const float PassedMeters = 0.5f;
        private const float OthersThunk = 0.2f;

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
        private readonly ArcheryTargetClock targetClock;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly ArcheryHaptics haptics;
        private readonly ArcheryPlankBoard board;

        private readonly ArcheryShotScores scores = new ArcheryShotScores();
        private readonly ArcherySetScores set = new ArcherySetScores();
        private IDisposable subscription;
        private int timeUpRound = -1;
        private long watchedFrom = -1;

        public ArcheryShootOffHitView(ArcheryCourse course, ArcheryWorld world, GameFramework.Runner.IRunner runner,
                                      ArcheryArrowStickSystem stickSystem, ArcheryArrowLandings landings,
                                      ArcheryCatapultHitFxView fx, ArcheryFeelSettings feel, ArcheryTargetWobble wobble,
                                      IGameDataStore gameDataStore, ISubscriber<WorldEventBatchToC> batchSubscriber,
                                      IArcherySound sound, ArcheryTargetClock targetClock,
                                      GameFramework.World.EntityRegistry entityRegistry, ArcheryHaptics haptics, ArcheryPlankBoard board)
        {
            this.board = board;
            this.haptics = haptics;
            this.targetClock = targetClock;
            this.entityRegistry = entityRegistry;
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

        /// <summary>이번 세트에 내가 쏜 화살들의 점수(세트 맵에서만 채운다).</summary>
        public ArcherySetScores Set => set;

        /// <summary>그 라운드에 내가 나가기 전에 쏜 화살 수. 몇 점이었는지는 모른다. 안 나갔으면 0.</summary>
        public int ShotsBeforeLeaving(int round) => round == leftRound ? leftShots : 0;
        private int leftRound = -1, leftShots;

        //  이 화면에서 아직 한 발도 안 쐈는데 화살통이 줄어 있으면, 나가기 전에 쏜 것이다.
        private void CountShotsBeforeLeaving()
        {
            var quiver = entityRegistry.Get(gameDataStore.userEntityId)?.Get<ArcheryQuiver>();
            if (quiver == null || quiver.RefilledWave < 0 || quiver.LastShotTick >= course.RoundStartTick(quiver.RefilledWave, world.GameplayStartTick))
            {
                return;
            }
            leftRound = quiver.RefilledWave;
            leftShots = course.ArrowsPerStand - quiver.Remaining;
        }

        /// <summary>내 10점(세트 맵은 세 발 모두 10점)이 터지는 시각. 번쩍임이 여기서 시작한다.</summary>
        public float BullAt { get; private set; } = float.NegativeInfinity;

        /// <summary>내 10점에 화면이 떨기 시작하는 시각 — 굳었던 과녁이 풀려날 때.</summary>
        public float ShakeAt { get; private set; } = float.NegativeInfinity;

        /// <summary>내 화살의 점수가 화면에 뜰 때. 빗나가면 안 부른다.</summary>
        public event Action<int> Told;

        /// <summary>꽂힌 자리의 점수. <paramref name="faceOffset"/>은 과녁 반지름을 1로 본 거리.</summary>
        public static int PointsAt(in ArcheryTarget target, Vector2 faceOffset)
            => ArcheryHitRules.Resolve(target, faceOffset.magnitude).Gained;

        //  돌아온 뒤 이만큼은 서버 스냅샷을 못 받았을 수 있어, 이미 쐈는지 모른다.
        private const long SettleTicks = 25;

        /// <summary>한 번도 안 당긴 채 쏠 시간이 막 지났나. <paramref name="watchedFrom"/>은 이 화면이 뜬 틱이다.</summary>
        public static bool JustRanOut(long tick, long lastShotTick, int arrowsLeft, long watchedFrom)
            => arrowsLeft > 0 && lastShotTick - watchedFrom >= SettleTicks && tick > lastShotTick + 2 && tick < lastShotTick + 50;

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
            FindTimeUp();
            while (scores.TryTake(now, out string shooterId, out long fireTick, out int points))
            {
                set.Hear(fireTick);
                if (scores.IsShown(shooterId, fireTick, points) == false)
                {
                    Correct(shooterId, fireTick, points, now);
                }
            }
            SettleSet(now);
        }

        //  서버에 없는 화살(늦어서 못 받았거나 서버 계산으로는 빗나갔다)의 점수를 무른다.
        private void SettleSet(float now)
        {
            if (course.IsSetLanes == false)
            {
                return;
            }
            CountShotsBeforeLeaving();
            string me = gameDataStore.userEntityId;
            var quiver = entityRegistry.Get(me)?.Get<ArcheryQuiver>();
            int fired = quiver != null && quiver.RefilledWave == set.Round ? course.ArrowsPerStand - quiver.Remaining : course.ArrowsPerStand;
            fired -= ShotsBeforeLeaving(set.Round);   // 그 화살들은 이 화면의 점수에 없다
            if (set.TrySettle(now, fired, out long fireTick, out bool lost) == false)
            {
                return;
            }
            scores.Forget(me, fireTick);
            world.CancelShots(me, fireTick - 1, fireTick);
            landings.Withdraw(me, fireTick);
            if (lost) { Big = new ArcheryBigHit("다시!", ArcheryHitTone.Miss, now); }
            else { ShowMiss(); }
        }

        private void OnBatch(WorldEventBatchToC msg)
        {
            foreach (var rec in msg.Events)
            {
                if (rec.EventCase == WorldEventToC.EventOneofCase.ArcheryHit)
                {
                    var hit = (ArcheryTargetHitEvent)WorldEventWire.FromWire(rec);
                    if (hit.shooterId != gameDataStore.userEntityId)
                    {
                        continue;   // 남의 화살은 ArcheryRevealView가 하나씩 보여 준다
                    }
                    scores.Score(hit.shooterId, hit.fireTick, hit.points, Time.time);
                }
                //  세트의 결과는 세 발 합계라 한 발의 점수와 견줄 수 없다. 합계는 이름표가 보여 준다.
                else if (rec.EventCase == WorldEventToC.EventOneofCase.ArcheryRoundResult && course.IsSetLanes == false)
                {
                    FixByResult((ArcheryRoundResultEvent)WorldEventWire.FromWire(rec));
                }
            }
        }

        private void FixByResult(ArcheryRoundResultEvent result)
        {
            foreach (var placement in result.placements)
            {
                if (placement.ShooterId != gameDataStore.userEntityId
                    || scores.TryFixByResult(result.roundIndex, placement.Hit ? placement.Points : 0) == false)
                {
                    continue;
                }
                if (placement.Hit)
                {
                    Big = new ArcheryBigHit(BigTextOf(placement.Points, 1f, feel), placement.Points >= 10 ? ArcheryHitTone.Bull : ArcheryHitTone.Hit, Time.time);
                }
                else
                {
                    ShowMiss();
                }
            }
        }

        private void OnLanded(ArcheryArrowLanding landing)
        {
            if (landing.Kind != ArcheryLandingKind.Target)
            {
                return;   // 빗나감은 FindMisses가 알린다
            }
            if (landing.ShooterId != gameDataStore.userEntityId)
            {
                if (TryFaceOffset(landing.ShooterId, landing.FireTick, out int theirWave, out var theirs, out var theirTarget))
                {
                    wobble.Kick(theirWave, theirTarget.SlotIndex, Side(theirs) * feel.wobbleOtherKick);
                    sound.Play(ArcherySfx.CliffThunk, OthersThunk);
                }
                return;
            }
            scores.Land(landing.ShooterId, landing.FireTick);
            if (TryFaceOffset(landing.ShooterId, landing.FireTick, out int wave, out var offset, out var target))
            {
                int points = scores.PointsToShow(wave, PointsAt(target, offset));
                bool bull = points >= 10;
                float stop = bull ? feel.hitStopSeconds : feel.hitStopOtherSeconds;
                wobble.Kick(wave, target.SlotIndex, Side(offset) * (bull ? feel.wobbleBullKick : feel.wobbleKick));
                wobble.Hold(wave, target.SlotIndex, stop);
                if (scores.TryShow(landing.ShooterId, landing.FireTick, wave, points))
                {
                    Record(landing.FireTick, points);
                    Tell(landing.ShooterId, landing.FireTick, points, offset.magnitude, Time.time, stop);
                }
            }
        }

        private void FindTimeUp()
        {
            double interval = runner.tickUpdater.interval;
            long tick = (long)Math.Floor((runner.tickUpdater.elapsedTime - interval) / interval);
            if (watchedFrom < 0) { watchedFrom = tick; }
            int round = course.IndexAt(tick, world.GameplayStartTick);
            if (round < 0 || round >= course.StepCount || round == timeUpRound)
            {
                return;
            }
            var quiver = entityRegistry.Get(gameDataStore.userEntityId)?.Get<ArcheryQuiver>();
            if (quiver == null || quiver.RefilledWave != round
                || JustRanOut(tick, course.LastShotTick(round, world.GameplayStartTick), quiver.Remaining, watchedFrom) == false)
            {
                return;
            }
            timeUpRound = round;
            Big = new ArcheryBigHit("시간 끝", ArcheryHitTone.Miss, Time.time);
            sound.Play(ArcherySfx.CliffTimeUp);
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
            int seat = ArcheryLanes.SeatOf(entityRegistry, gameDataStore.userEntityId);
            var shots = world.Shots;
            for (int i = 0; i < shots.Count; i++)
            {
                var shot = shots[i];
                if (shot.ShooterId != gameDataStore.userEntityId)
                {
                    continue;
                }
                int round = course.IndexAt(shot.FireTick, world.GameplayStartTick);
                var center = course.ShootOffCenterAt(round, seat);
                float seconds = (float)((renderTick - shot.FireTick) * interval);
                if (center.HasValue == false || seconds <= 0f
                    || stickSystem.HasPassedUntouched(shot.ShooterId, shot.FireTick, (long)Math.Ceiling(renderTick)) == false)
                {
                    continue;
                }
                Vector3 at = ArcheryTrajectory.PositionAt(shot, seconds);
                if (Vector3.Dot(at - center.Value, course.ShootOffForwardAt(round, seat)) > PassedMeters)
                {
                    Miss(shot.ShooterId, shot.FireTick);
                }
            }
        }

        private void Miss(string shooterId, long fireTick)
        {
            if (scores.TryMiss(shooterId, fireTick) == false)
            {
                return;
            }
            Record(fireTick, 0);
            ShowMiss();
        }

        private void Record(long fireTick, int points)
        {
            if (course.IsSetLanes) { set.Put(course.IndexAt(fireTick, world.GameplayStartTick), fireTick, points, Time.time); }
        }

        private void ShowMiss()
        {
            Big = new ArcheryBigHit(BigTextOf(0, 1f, feel), ArcheryHitTone.Miss, Time.time);
            sound.Play(ArcherySfx.CliffMiss);
        }

        //  서버 점수가 먼저 보여 준 것과 다르거나, 화면에서 꽂히는 것을 못 봤다.
        private void Correct(string shooterId, long fireTick, int points, float now)
        {
            bool wasShown = scores.IsShown(shooterId, fireTick);
            bool known = TryFaceOffset(shooterId, fireTick, out int wave, out var offset, out var target);
            float offCenter = known ? offset.magnitude : 1f;
            Record(fireTick, points);
            set.Hear(fireTick);
            scores.Show(shooterId, fireTick, course.IndexAt(fireTick, world.GameplayStartTick), points);
            if (board.ResultIsOut) { return; }   // 이름표가 이미 말한 점수다 — 글자도 가려져 번쩍임만 남는다
            if (wasShown && points < 10)
            {
                Big = new ArcheryBigHit(BigTextOf(points, offCenter, feel), ArcheryHitTone.Hit, now);
                return;
            }
            if (known && points >= 10) { wobble.Boost(wave, target.SlotIndex, Side(offset) * feel.wobbleBullKick); }
            Tell(shooterId, fireTick, points, offCenter, now, 0f);
        }

        private void Tell(string shooterId, long fireTick, int points, float offCenter, float now, float stop)
        {
            bool bull = points >= 10;
            sound.Play(ArcherySfx.CliffThunk);
            haptics.Landed();
            if (points <= 0)
            {
                ShowMiss();
                return;
            }
            bool perfect = course.IsSetLanes && set.IsPerfect(course.ArrowsPerStand);
            Big = perfect ? new ArcheryBigHit("PERFECT!", ArcheryHitTone.Perfect, now)
                          : new ArcheryBigHit(BigTextOf(points, offCenter, feel), bull ? ArcheryHitTone.Bull : ArcheryHitTone.Hit, now);
            if (bull)
            {
                if (perfect || course.IsSetLanes == false) { BullAt = now; }
                ShakeAt = now + stop;
                sound.Play(ArcherySfx.CliffBull);
                if (perfect) { sound.Play(ArcherySfx.TaDa); }
                sound.Play(ArcherySfx.CliffRoar, perfect || course.IsSetLanes == false ? 0.8f : 0.4f);
            }
            Told?.Invoke(points);
            Burst(shooterId, fireTick, points, perfect);
        }

        private void Burst(string shooterId, long fireTick, int points, bool perfect)
        {
            if ((points < 10 && points < feel.goodPoints) || TryStuckPoint(shooterId, fireTick, out var at) == false)
            {
                return;
            }
            var lane = course.SharedLane;
            if (lane.HasValue) { at -= lane.Value.Forward * 0.2f; }   // 과녁에 파묻히지 않게 앞으로
            if (points < 10)
            {
                fx.Burst(feel.goodConfetti.ToBurst(), at);
                return;
            }
            fx.Burst((perfect ? feel.perfectConfetti : course.IsSetLanes ? feel.setBullConfetti : feel.bullConfetti).ToBurst(), at);
            foreach (var ring in perfect ? feel.perfectRings : course.IsSetLanes ? feel.setBullRings : feel.bullRings)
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
            at = ArcheryTargetMotion.PositionAt(target, targetClock.At(impact.Wave, renderTick), (float)interval) + impact.OffsetFromTarget;
            return true;
        }

        private bool TryFaceOffset(string shooterId, long fireTick, out int wave, out Vector2 offset, out ArcheryTarget target)
        {
            wave = -1;
            offset = default;
            target = default;
            if (stickSystem.TryGetImpact(shooterId, fireTick, out var impact) == false
                || stickSystem.TryGetTarget(impact.Wave, impact.Slot, out target) == false)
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
