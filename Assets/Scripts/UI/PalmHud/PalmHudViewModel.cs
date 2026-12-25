using System;
using System.Collections.Generic;
using LOP.TriGrab.Palm;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LOP.UI
{
    /// <summary>손바닥 수련 HUD의 값 — 남은 제자·시간·등수·연속, 위 진행 줄, 남의 이름표, 가운데 외침, 틀렸을 때 정답 안내, 카운트다운.</summary>
    public sealed class PalmHudViewModel : IDisposable
    {
        public const float SwipeThresholdOfWidth = 0.04f;
        public const string GoText = "수련 시작!";
        public const float GoSeconds = 0.6f;
        public const string UpWasAnswer = "둘 다 아니었어요 — 위로 쓸기";

        private static readonly Color Cream = new Color(1f, 0.973f, 0.918f), Sand = new Color(1f, 0.886f, 0.678f), Blush = new Color(1f, 0.616f, 0.525f);

        public readonly struct Racer
        {
            public readonly string EntityId, Name;
            public readonly int Remaining;
            public readonly float Progress;
            public readonly bool Mine, Done;
            public readonly Color Color;
            public Racer(string entityId, string name, int remaining, float progress, bool mine, bool done, Color color)
            {
                EntityId = entityId; Name = name; Remaining = remaining; Progress = progress; Mine = mine; Done = done; Color = color;
            }
        }

        private readonly PalmClientState state;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly BrickWallSwipeInput swipeInput;
        private readonly PalmStage stage;
        private readonly CameraController cameraController;
        private readonly MatchStartState startState;
        private readonly PalmAudio sound;
        private readonly List<PalmPlayer> players = new List<PalmPlayer>();
        private readonly List<Racer> racers = new List<Racer>();
        private int soundedCount = -1;
        private bool soundedGo;
        private float now, popAt = -100f, popSeconds = 1f, missAt = -100f;
        private int longStage;

        public PalmHudViewModel(PalmClientState state, GameFramework.Runner.IRunner runner, GameFramework.World.EntityRegistry entityRegistry,
            BrickWallSwipeInput swipeInput, PalmStage stage, CameraController cameraController, MatchStartState startState, PalmAudio sound)
        {
            this.state = state;
            this.runner = runner;
            this.entityRegistry = entityRegistry;
            this.swipeInput = swipeInput;
            this.stage = stage;
            this.cameraController = cameraController;
            this.startState = startState;
            this.sound = sound;
            if (stage != null) stage.Fx += OnFx;
        }

        public bool Received => state.Received;
        public int Remaining { get; private set; }
        /// <summary>출발 뒤 지난 시간(0.1초 단위). 아직이면 -1.</summary>
        public int TimeTenths { get; private set; } = -1;
        /// <summary>첫 완주자가 나온 뒤 남은 시간(0.1초 단위). 아직이면 -1.</summary>
        public int EndTenths { get; private set; } = -1;
        public int Rank { get; private set; }
        public int Streak { get; private set; }
        public IReadOnlyList<Racer> Racers => racers;
        public string PopText { get; private set; } = "";
        public Color PopColor { get; private set; } = Color.white;
        public float PopAge => now - popAt;
        public float PopSeconds => popSeconds;
        public string Why { get; private set; } = "";
        public Color WhyColor { get; private set; } = Color.white;
        public string CountText { get; private set; } = "";
        public float CountScale { get; private set; } = 1f;
        public string WaitingText { get; private set; } = "";
        public bool Playing { get; private set; }
        public Camera Camera => cameraController != null ? cameraController.MainCamera : null;
        /// <summary>나가기 확인 창이 떠 있는 동안 true — 키보드 쓸기를 받지 않는다.</summary>
        public bool KeyboardBlocked { get; set; }

        public bool TryHead(string entityId, out Vector3 world)
        {
            world = default;
            return stage != null && stage.TryHead(entityId, out world);
        }

        public void Swipe(int dir) => swipeInput.Swipe(dir);

        /// <summary>끈 양(패널 좌표, 아래가 +y)을 방향으로. 덜 끌었거나 아래로 끌면 -1.</summary>
        public static int SwipeDir(Vector2 drag, float width)
        {
            if (drag.magnitude <= width * SwipeThresholdOfWidth) return -1;
            if (Mathf.Abs(drag.y) > Mathf.Abs(drag.x)) return drag.y < 0f ? PalmDir.Up : -1;
            return drag.x > 0f ? PalmDir.Right : PalmDir.Left;
        }

        public static int TapDir(float x, float width) => x > width * 0.5f ? PalmDir.Right : PalmDir.Left;

        public int PollKeyboard()
        {
#if UNITY_EDITOR || UNITY_STANDALONE
            var k = Keyboard.current;
            if (k == null || KeyboardBlocked) return -1;
            if (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame) return PalmDir.Left;
            if (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame) return PalmDir.Right;
            if (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame) return PalmDir.Up;
#endif
            return -1;
        }

        public void Tick(float time)
        {
            now = time;
            if (!state.Received) return;
            var match = state.Match;
            var me = state.Me;
            double local = TriGrabRenderTicks.Local(runner);
            long tick = double.IsNaN(local) ? -1 : (long)Math.Floor(local);
            long open = state.OpenTick;
            Playing = me != null && match.Phase != PalmPhase.Over && !me.Done && tick >= 0 && tick >= open;

            Remaining = me != null ? match.Remaining(me) : match.Height;
            Streak = me?.Streak ?? 0;
            long end = me != null && me.Done ? me.DoneTick : tick;
            //  판이 끝나면 못 끝낸 사람의 시계도 멈춘다.
            if (match.Phase != PalmPhase.Over || (me != null && me.Done) || TimeTenths < 0) TimeTenths = open != long.MaxValue && tick >= open ? (int)((end - open) * PalmConfig.TickSeconds * 10f) : -1;
            EndTenths = match.Phase == PalmPhase.Live && match.EndTick >= 0 ? Mathf.Max(0, (int)((match.EndTick - local) * PalmConfig.TickSeconds * 10d)) : -1;
            Rank = RankOf(match, state.MyEntityId);

            Why = "";
            if (me != null && !me.Done && match.Phase != PalmPhase.Over && me.Tries > 0 && tick < me.StunUntilTick)
            {
                var q = match.Sequence.Question(me.Idx, me.Tries - 1);
                bool up = q.Answer == PalmDir.Up;
                Why = up ? UpWasAnswer : "정답은 " + TriGrabPalette.ColorName(q.Ink);
                WhyColor = up ? Cream : TriGrabPalette.Ink(q.Ink);
            }
            StepLongMiss();
            StepCountdown(match);

            state.Collect(players);
            racers.Clear();
            foreach (var p in players)
            {
                bool mine = p.EntityId == state.MyEntityId;
                racers.Add(new Racer(p.EntityId, NameOf(p), match.Remaining(p), p.Idx / (float)match.Height, mine, p.Done, TriGrabPalette.Seat(p.Seat)));
            }
        }

        /// <summary>서버가 확정한 내 등수. 예측으로 세면 되감길 때 등수가 깜박인다.</summary>
        public static int RankOf(PalmMatch match, string entityId)
        {
            foreach (var (id, place) in match.Placements()) if (id == entityId) return place;
            return 0;
        }

        private void OnFx(PalmFxEvent e)
        {
            if (!e.Mine) return;
            if (e.Kind != PalmFxKind.Finish) longStage = 0;
            switch (e.Kind)
            {
                case PalmFxKind.Clap:
                case PalmFxKind.Pinch:
                    if (e.Streak == 5 || (e.Streak > 0 && e.Streak % 10 == 0)) Pop(e.Streak + "연속!", Sand, 0.6f);
                    else if (e.Kind == PalmFxKind.Pinch) Pop("쭈욱!", Sand, 0.45f);
                    break;
                case PalmFxKind.Miss: Pop("짝!", Cream, 0.5f); break;
                case PalmFxKind.LongMiss:
                    Pop("따다다닥!", Blush, 0.9f);
                    missAt = Time.time;
                    longStage = 1;
                    break;
                case PalmFxKind.Finish: Pop("돌파!", Sand, 1.4f); break;
            }
        }

        //  연속 뺨 → 볼 당기기 → 놓기에 맞춰 외침을 바꾼다.
        private void StepLongMiss()
        {
            if (longStage == 1 && now - missAt >= PalmMotion.PullStart) { longStage = 2; Pop("쭈우욱", Blush, 0.5f); }
            else if (longStage == 2 && now - missAt >= PalmMotion.PullStart + PalmMotion.PullSeconds) { longStage = 0; Pop("뽀용!", Sand, 0.6f); }
        }

        private void Pop(string text, Color color, float seconds)
        {
            PopText = text;
            PopColor = color;
            popSeconds = seconds;
            popAt = Time.time;
        }

        private void StepCountdown(PalmMatch match)
        {
            CountText = "";
            WaitingText = "";
            var ticker = runner?.tickUpdater;
            bool running = runner != null && runner.gameState == GameFramework.Runner.RunnerState.Playing;
            var frame = RaceCountdown.At(startState != null ? startState.StartTick.CurrentValue : long.MaxValue,
                ticker?.interval ?? 0d, ticker?.elapsedTime ?? 0d, running);
            switch (frame.Kind)
            {
                case CountdownKind.Number:
                    if (frame.Number != soundedCount) { soundedCount = frame.Number; sound?.Play(PalmSfx.Count); }
                    CountText = frame.Number.ToString();
                    CountScale = RaceCountdown.Scale(frame.SecondsIn);
                    break;
                case CountdownKind.Go:
                    if (!soundedGo) { soundedGo = true; sound?.Play(PalmSfx.Go); }
                    if (frame.SecondsIn < GoSeconds) { CountText = GoText; CountScale = 0.6f; }
                    break;
                case CountdownKind.Waiting:
                    if (match.Phase == PalmPhase.Waiting && startState != null && startState.TotalCount.CurrentValue > 0)
                        WaitingText = $"{startState.ReadyCount.CurrentValue} / {startState.TotalCount.CurrentValue} 대기 중";
                    break;
            }
        }

        private string NameOf(PalmPlayer p)
        {
            string name = entityRegistry?.Get(p.EntityId)?.Get<PlayerLook>()?.DisplayName;
            return string.IsNullOrEmpty(name) ? p.Seat + 1 + "P" : name;
        }

        public void Dispose()
        {
            if (stage != null) stage.Fx -= OnFx;
        }
    }
}
