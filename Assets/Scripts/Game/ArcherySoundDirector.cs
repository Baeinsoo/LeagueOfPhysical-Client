using System;
using System.Collections.Generic;
using GameFramework;
using MessagePipe;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 경기에서 일어난 일을 보고 소리를 고른다 — 내가 당김·놓음, 남이 쏨, 과녁이 나옴·맞음, 라운드가 시작·끝남.
    /// 판정과 다른 화면 부품은 건드리지 않고 상태와 적중 사건을 읽기만 한다.
    /// </summary>
    public sealed class ArcherySoundDirector : IStartable, ITickable, IDisposable
    {
        private readonly IArcherySound sound;
        private readonly ArcheryWorld world;
        private readonly ArcheryCourse course;
        private readonly ArcheryConfig config;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly IGameDataStore gameDataStore;
        private readonly LOP.MasterData.LOPMasterData md;
        private readonly ISubscriber<WorldEventBatchToC> batchSubscriber;

        private readonly List<ArcheryTarget> scratch = new List<ArcheryTarget>();
        //  사람마다 마지막으로 소리 낸 발사 틱. 되감아 다시 계산해도 같은 화살은 틱이 같아 두 번 안 운다.
        private readonly Dictionary<string, long> lastFire = new Dictionary<string, long>();
        private IDisposable subscription;
        private bool wasDrawing;
        private int cuedVolley = -1, poppedVolley = -1;
        private ArcheryCatapultPhase phase = ArcheryCatapultPhase.Waiting;

        public ArcherySoundDirector(IArcherySound sound, ArcheryWorld world, ArcheryCourse course, ArcheryConfig config,
                                    GameFramework.Runner.IRunner runner, GameFramework.World.EntityRegistry entityRegistry,
                                    IGameDataStore gameDataStore, LOP.MasterData.LOPMasterData md,
                                    ISubscriber<WorldEventBatchToC> batchSubscriber)
        {
            this.sound = sound; this.world = world; this.course = course; this.config = config; this.runner = runner;
            this.entityRegistry = entityRegistry; this.gameDataStore = gameDataStore; this.md = md;
            this.batchSubscriber = batchSubscriber;
        }

        public void Start() => subscription = batchSubscriber.Subscribe(OnBatch);

        public void Dispose() => subscription?.Dispose();

        public void Tick()
        {
            if (runner?.tickUpdater == null || runner.tickUpdater.interval <= 0d)
            {
                return;
            }
            string me = gameDataStore.userEntityId;
            HearDraw(me);
            HearShots(me);
            if (course.IsCatapult)
            {
                double interval = runner.tickUpdater.interval;
                HearSchedule((runner.tickUpdater.elapsedTime - interval) / interval, (float)interval);
            }
        }

        private void HearDraw(string me)
        {
            var aim = me != null ? entityRegistry.Get(me)?.Get<ArcheryAim>() : null;
            bool drawing = aim != null && aim.Drawing;
            if (drawing && wasDrawing == false)
            {
                sound.Play(ArcherySfx.Draw);
            }
            wasDrawing = drawing;
        }

        private void HearShots(string me)
        {
            var shots = world.Shots;
            for (int i = 0; i < shots.Count; i++)
            {
                var shot = shots[i];
                if (lastFire.TryGetValue(shot.ShooterId, out long last) && shot.FireTick <= last)
                {
                    continue;
                }
                lastFire[shot.ShooterId] = shot.FireTick;
                if (course.IsShootOff && course.IsSetLanes == false && shot.ShooterId != me)
                {
                    continue;   // 한 발 맵은 남의 화살을 나중에 보여 준다 — 소리로 먼저 들키지 않게
                }
                sound.Play(course.IsShootOff ? ArcherySfx.CliffShot : ArcherySfx.Release, ArcherySoundRules.VolumeOf(shot.ShooterId == me));
            }
        }

        private void HearSchedule(double renderTick, float interval)
        {
            long start = world.GameplayStartTick;
            long tick = (long)Math.Floor(renderTick);
            var s = config.Catapult;

            var now = ArcheryCatapultSchedule.PhaseAt(s, tick, start, out _);
            if (now != phase)
            {
                //  소개 → 시작음, 결과 → 끝음. 판 끝(Over)은 마지막 결과에서 이미 울렸다.
                if (now == ArcheryCatapultPhase.Intro) { sound.Play(ArcherySfx.RoundStart); }
                if (now == ArcheryCatapultPhase.Result) { sound.Play(ArcherySfx.RoundEnd); }
                phase = now;
            }

            int v = ArcheryCatapultSchedule.VolleyIndexAt(s, tick, start);
            if (now != ArcheryCatapultPhase.Hunt || v < 0 || v >= s.VolleyCount)
            {
                return;
            }
            long launch = ArcheryCatapultSchedule.LaunchTick(s, v, start);
            //  늦게 들어왔거나 앱이 멈췄다 돌아왔으면 지나간 신호는 건너뛴다.
            if (cuedVolley != v && tick < launch)
            {
                cuedVolley = v;
                sound.Play(ArcherySfx.Cue);
            }
            if (poppedVolley != v && ArcheryCatapultSpawnPop.IsRevealing(renderTick, launch, interval))
            {
                poppedVolley = v;
                sound.Play(ArcherySfx.Pop);
                if (ArcheryCatapultSchedule.IsGolden(s, v) && ArcheryCatapultSchedule.IsGolden(s, v - 1) == false)
                {
                    sound.Play(ArcherySfx.Golden);
                }
            }
        }

        private void OnBatch(WorldEventBatchToC msg)
        {
            if (course.IsShootOff)
            {
                return;   // 화살이 화면에서 꽂힐 때 울린다(ArcheryShootOffHitView, ArcheryRevealView)
            }
            foreach (var rec in msg.Events)
            {
                if (rec.EventCase != WorldEventToC.EventOneofCase.ArcheryHit)
                {
                    continue;
                }
                var hit = (ArcheryTargetHitEvent)WorldEventWire.FromWire(rec);
                bool mine = hit.shooterId == gameDataStore.userEntityId;
                bool isTrap = hit.points < 0 || hit.stunUntilTick > 0;
                string code = null;
                bool isJackpot = false;
                if (runner?.tickUpdater != null
                    && ArcheryCatapultHits.TryLocate(course, world.GameplayStartTick, (float)runner.tickUpdater.interval,
                                                     hit, scratch, out var target, out _))
                {
                    code = md.Tables.TbArcheryTarget.GetOrDefault(target.KindId)?.Code;
                    isJackpot = ArcherySoundRules.IsBigHit(target);
                }
                sound.Play(ArcherySoundRules.HitOf(code, isTrap), ArcherySoundRules.VolumeOf(mine));
                var crowd = ArcherySoundRules.CrowdOf(isTrap, isJackpot);
                if (crowd.HasValue)
                {
                    sound.Play(crowd.Value, mine ? 0.8f : 0.4f);
                }
                if (mine)
                {
                    var combo = hit.bonusPoints > 0 ? ArcherySfx.Nice : ArcherySoundRules.ComboOf(hit.streak);
                    if (combo.HasValue) { sound.Play(combo.Value, 0.9f); }
                }
            }
        }
    }
}
