using System;
using LOP.UI;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 전원이 준비된 뒤 3·2·1 전까지 선수를 소개한다. 화면만의 일이다 — 진짜 선수는 출발 자리에 그대로 있고,
    /// 언제 시작할지는 서버가 준 출발 틱에서 거꾸로 센다. 소개가 어긋나도 경기는 그대로 시작된다.
    /// </summary>
    public sealed class MatchLineupDirector : IStartable, IDisposable
    {
        private readonly MatchStartState start;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly GameFramework.World.EntityRegistry registry;
        private readonly ActorRegistry actors;
        private readonly IGameDataStore gameDataStore;
        private readonly IRoomDataStore room;
        private readonly CosmeticCatalog catalog;
        private readonly AppearanceColorPalette palette;
        private readonly IMatchLineupStage stage;
        private readonly MatchLineupState state;
        private readonly IWindowManager windows;

        private LineupLateUpdateDriver driver;
        private LineupSet set;
        private MatchLineupView view;
        private int gameModeId;
        private bool playing, finished;

        public MatchLineupDirector(MatchStartState start, GameFramework.Runner.IRunner runner, GameFramework.World.EntityRegistry registry,
            ActorRegistry actors, IGameDataStore gameDataStore, IRoomDataStore room, CosmeticCatalog catalog, AppearanceColorPalette palette,
            IMatchLineupStage stage, MatchLineupState state, IWindowManager windows)
        {
            this.start = start;
            this.runner = runner;
            this.registry = registry;
            this.actors = actors;
            this.gameDataStore = gameDataStore;
            this.room = room;
            this.catalog = catalog;
            this.palette = palette;
            this.stage = stage;
            this.state = state;
            this.windows = windows;
        }

        public void Start() => driver = LineupLateUpdateDriver.Create(OnLateUpdate);

        private void OnLateUpdate()
        {
            if (finished) return;
            try
            {
                Step();
            }
            catch (Exception e)
            {
                //  소개가 깨졌다고 조작판이 숨은 채 경기가 시작되면 안 된다.
                Debug.LogException(e);
                Finish();
            }
        }

        /// <summary>한 프레임. 시험은 직접 부른다.</summary>
        public void Step()
        {
            var ticker = runner.tickUpdater;
            if (finished || ticker == null || runner.gameState != GameFramework.Runner.RunnerState.Playing) return;

            if (!playing)
            {
                var rounds = room.match?.rounds;
                if (rounds == null || rounds.Length == 0) return;
                gameModeId = rounds[MatchSceneResolver.CurrentRoundIndex(rounds.Length)].gameModeId;
                int count = 0;
                foreach (var e in registry.All) if (e.Get<PlayerLook>() != null) count++;
                switch (LineupTimeline.Decide(start.StartTick.CurrentValue, ticker.interval, ticker.elapsedTime, gameModeId, count))
                {
                    case LineupStart.Wait: return;
                    case LineupStart.Skip: Finish(); return;
                }
                Begin();
            }

            int players = state.Players.Count;
            double secondsIn = LineupTimeline.SecondsIn(start.StartTick.CurrentValue, ticker.interval, ticker.elapsedTime, gameModeId, players);
            double intro = MatchOpening.IntroTicks(gameModeId, players) * ticker.interval;
            state.Flash = LineupTimeline.Flash(secondsIn, intro);
            if (secondsIn >= intro)
            {
                TearDownSet();
                if (secondsIn >= intro + LineupTimeline.FlashSeconds) Finish();
                return;
            }
            state.Index = LineupTimeline.At(secondsIn, players).Index;
            set.BuildNext(catalog, palette);
            foreach (var actor in actors.All) set.Hide(actor.visualGameObject);
            set.Pose(secondsIn);
        }

        private void Begin()
        {
            playing = true;
            state.Players = LineupRoster.Build(registry.All, gameDataStore.userEntityId, stage.SideOf);
            state.Active = true;
            set = new LineupSet(stage, state.Players, Resources.Load<LineupGreetings>(LineupGreetings.ResourcePath));
            view = windows.Open<MatchLineupView>();
        }

        private void TearDownSet()
        {
            state.Active = false;
            set?.Dispose();
            set = null;
        }

        private void Finish()
        {
            finished = true;
            TearDownSet();
            state.Flash = 0f;
            if (view != null) windows.Close(view);
            view = null;
        }

        public void Dispose()
        {
            Finish();
            if (driver != null) UnityEngine.Object.Destroy(driver.gameObject);
        }
    }
}
