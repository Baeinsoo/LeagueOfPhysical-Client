using System;
using System.Collections.Generic;
using GameFramework;
using MessagePipe;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 경기에서 일어난 일을 보고 소리를 고른다 — 내가 당김·놓음, 남이 쏨, 과녁이 맞음.
    /// 판정과 다른 화면 부품은 건드리지 않고 상태와 적중 사건을 읽기만 한다.
    /// </summary>
    public sealed class ArcherySoundDirector : IStartable, ITickable, IDisposable
    {
        private readonly IArcherySound sound;
        private readonly ArcheryWorld world;
        private readonly ArcheryCourse course;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly IGameDataStore gameDataStore;
        private readonly ISubscriber<WorldEventBatchToC> batchSubscriber;

        //  사람마다 마지막으로 소리 낸 발사 틱. 되감아 다시 계산해도 같은 화살은 틱이 같아 두 번 안 운다.
        private readonly Dictionary<string, long> lastFire = new Dictionary<string, long>();
        private IDisposable subscription;
        private bool wasDrawing;

        public ArcherySoundDirector(IArcherySound sound, ArcheryWorld world, ArcheryCourse course,
                                    GameFramework.Runner.IRunner runner, GameFramework.World.EntityRegistry entityRegistry,
                                    IGameDataStore gameDataStore,
                                    ISubscriber<WorldEventBatchToC> batchSubscriber)
        {
            this.sound = sound; this.world = world; this.course = course; this.runner = runner;
            this.entityRegistry = entityRegistry; this.gameDataStore = gameDataStore;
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
                bool isTrap = hit.points < 0;
                sound.Play(isTrap ? ArcherySfx.Wrong : ArcherySfx.Thunk, ArcherySoundRules.VolumeOf(mine));
                if (isTrap) { sound.Play(ArcherySfx.Boo, mine ? 0.8f : 0.4f); }
            }
        }
    }
}
