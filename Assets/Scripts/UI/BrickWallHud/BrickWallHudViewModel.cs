using System.Collections.Generic;
using LOP.TriGrab.Brick;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LOP.UI
{
    /// <summary>
    /// 장독 와장창 HUD의 값. 남은 장독·시간·순위, 콤보 큰 숫자와 식는 막대(끊기면 깨져 떨어지는 숫자), 도움 한 줄
    /// (기절 중 정답 색, 큰 장독 앞에서 가만히 있을 때), 남의 이름표, 알림, 선수 입장(제목·예시·이름표), 막판 어둠, 추월 알림.
    /// 치기를 평가하는 글은 없다 — 잘했는지는 탑이 깨지는 모습으로 안다.
    /// 값은 매 프레임 상태에서 읽고, 화면 좌표 바꾸기는 View가 한다.
    /// </summary>
    public class BrickWallHudViewModel : System.IDisposable
    {
        public const float NoticeSeconds = 2.2f;
        public const float CountGoSeconds = 0.5f;
        public const string CountGoText = "쾅!";
        public const string IntroTitle = "장독 와장창";
        public const string IntroSubtitle = "선수 입장";
        public const string IntroMe = "나";
        /// <summary>콤보 숫자는 이 수부터 뜬다.</summary>
        public const int ShownCombo = 2;
        /// <summary>끊긴 콤보 숫자가 떨어지는 시간, 콤보가 오를 때 튀는 시간.</summary>
        public const float LostSeconds = 0.7f, PopSeconds = 0.18f, SlamSeconds = 0.45f;
        /// <summary>식기 이만큼 전부터 심지가 달아오르고 뚜껑이 떤다.</summary>
        private const float HeatSeconds = 0.42f;
        public const string MashText = "마구 누르세요!";
        public const string LongStunText = "막 치면 더 아파요!";

        public readonly struct Tag
        {
            public readonly string EntityId, Text;
            public readonly Color Border;
            public Tag(string entityId, string text, Color border) { EntityId = entityId; Text = text; Border = border; }
        }

        /// <summary>입장 화면 아래 선수 이름표 하나. Scale 0이면 아직 안 나왔다.</summary>
        public readonly struct IntroChip
        {
            public readonly string Text;
            public readonly Color Seat;
            public readonly bool Mine;
            public readonly float Scale;
            public IntroChip(string text, Color seat, bool mine, float scale) { Text = text; Seat = seat; Mine = mine; Scale = scale; }
        }

        public readonly struct RankRow
        {
            public readonly string EntityId, Name;
            public readonly int Seat, Rank, Remaining;
            public readonly float Progress;
            public readonly bool Done, Stunned, Mine;
            /// <summary>줄이 아직 덜 미끄러진 거리(줄 단위, 그릴 자리 − 제자리). 0이면 제자리.</summary>
            public readonly float Slide;
            public RankRow(string entityId, string name, int seat, int rank, int remaining, float progress, bool done, bool stunned, bool mine, float slide = 0f)
            {
                EntityId = entityId; Name = name; Seat = seat; Rank = rank; Remaining = remaining; Progress = progress;
                Done = done; Stunned = stunned; Mine = mine; Slide = slide;
            }
        }

        private readonly BrickWallClientState state;
        private readonly MatchStartState startState;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly BrickWallSwipeInput swipeInput;
        private readonly BrickJarView towers;
        private readonly BrickWallCameraRig rig;
        private readonly CameraController cameraController;
        private readonly BrickWallAliveFx alive;
        private readonly BrickJarLesson lesson;
        private readonly IBrickWallSound sound;
        private readonly List<BrickPlayer> players = new List<BrickPlayer>();
        private readonly List<Tag> tags = new List<Tag>();
        private readonly List<IntroChip> introChips = new List<IntroChip>();
        private readonly List<RankRow> rankRows = new List<RankRow>();
        private readonly List<BrickPlayer> rankPlayers = new List<BrickPlayer>();
        private readonly BrickMashGuard mash = new BrickMashGuard();
        private readonly BrickOvertakeTracker overtake = new BrickOvertakeTracker();
        private readonly BrickRankSlide rankSlide = new BrickRankSlide();

        private struct TagCache { public int Remaining; public bool Done, Leading; public string Text; }

        private static readonly string[] SeatFallback = { "1P", "2P", "3P", "4P", "5P", "6P", "7P", "8P", "9P" };
        private static readonly string[] StunTexts = BuildStunTexts();
        private readonly Dictionary<string, TagCache> tagCache = new Dictionary<string, TagCache>();
        private int shownRemaining = int.MinValue, shownTimeTenths = int.MinValue, shownEndTenths = int.MinValue, shownTotal = -1;
        private int shownReady = -1, shownTotalPlayers = -1, soundedCount = -1;
        private string waitingCache = "", notice = "";
        private Color noticeColor = Color.white;
        private long lastEndTick = -1;
        private float noticeUntil = -1f, overtakeAt = -100f, lastTickAt = -1f, comboAt = -100f, lostAt = -100f;
        private bool overtakeUp, saidLastThree, soundedGo;

        public BrickWallHudViewModel(BrickWallClientState state, GameFramework.Runner.IRunner runner,
            GameFramework.World.EntityRegistry entityRegistry, BrickWallSwipeInput swipeInput,
            BrickJarView towers, BrickWallCameraRig rig, CameraController cameraController, MatchStartState startState,
            IBrickWallSound sound = null, BrickWallAliveFx alive = null, BrickJarLesson lesson = null)
        {
            this.state = state;
            this.runner = runner;
            this.entityRegistry = entityRegistry;
            this.swipeInput = swipeInput;
            this.towers = towers;
            this.rig = rig;
            this.cameraController = cameraController;
            this.startState = startState;
            this.sound = sound;
            this.alive = alive;
            this.lesson = lesson;
            if (towers != null) towers.Happened += OnHappened;
        }

        public bool Received => state.Received;
        public Camera Camera => cameraController != null ? cameraController.MainCamera : null;
        public string RemainingText { get; private set; } = "";
        public string TotalText { get; private set; } = "";
        public string TimeText { get; private set; } = "";
        public string EndText { get; private set; } = "";
        /// <summary>내 탑 진행(깬 수 / 전체). 0~1.</summary>
        public float ProgressFraction { get; private set; }
        public string RankText { get; private set; } = "";
        public bool IsFirst { get; private set; }
        public IReadOnlyList<RankRow> Ranks => rankRows;
        public IReadOnlyList<Tag> Tags => tags;

        /// <summary>지금 보이는 콤보(2 미만이면 0), 막 올랐을 때 튀는 크기, 식기까지 남은 정도(0~1).</summary>
        public int Combo { get; private set; }
        public float ComboScale { get; private set; } = 1f;
        public float ComboFuse { get; private set; }
        /// <summary>콤보 숫자를 노랗게: 다음 한 방에 여러 층이거나, 방금 여러 층을 깼다.</summary>
        public bool ComboHot { get; private set; }
        /// <summary>콤보를 이은 채 터뜨린 횟수(0~3) = 뚜껑에 간 금의 수. 망치가 닿은 때가 아니라 쾅 하는 때 는다.</summary>
        public int ComboCracks { get; private set; }
        private const int MaxCracks = 3;
        /// <summary>곧 식는 정도, 막 오른 정도, 막 터뜨린 정도(모두 0~1).</summary>
        public float ComboHeat { get; private set; }
        public float ComboHit { get; private set; }
        public float ComboSlam { get; private set; }
        /// <summary>방금 끊긴 콤보 숫자. 없으면 0. <see cref="LostAge"/>초 동안 깨져 떨어진다.</summary>
        public int LostCombo { get; private set; }
        public float LostAge { get; private set; } = 99f;

        /// <summary>도움 한 줄. 없으면 빈 글.</summary>
        public string HelpText { get; private set; } = "";
        /// <summary>긴 기절에 덧붙이는 줄. 없으면 빈 글.</summary>
        public string HelpExtra { get; private set; } = "";

        public string Notice => Time.time < noticeUntil ? notice : "";
        public Color NoticeColor => noticeColor;
        public float NoticeAlpha => Mathf.Clamp01((noticeUntil - Time.time) * 2f);
        /// <summary>선수 입장 진행(0~1). 1이면 입장이 끝났거나 건너뛰었다.</summary>
        public float IntroProgress { get; private set; } = 1f;
        public bool IntroActive => IntroProgress < 1f;
        public float IntroTitleAlpha { get; private set; }
        public float IntroTitleScale { get; private set; } = 1f;
        public IReadOnlyList<IntroChip> IntroChips => introChips;
        /// <summary>입장 동안 되풀이하는 예시 그림. 없으면 null.</summary>
        public RenderTexture LessonImage => lesson?.Image;
        public string CountText { get; private set; } = "";
        public float CountScale { get; private set; } = 1f;
        public float CountAlpha { get; private set; } = 1f;
        public bool CountIsGo { get; private set; }
        public string WaitingText { get; private set; } = "";
        public bool Over { get; private set; }
        /// <summary>막판 가장자리 어둠 진하기(0~1).</summary>
        public float VignetteAlpha { get; private set; }
        public Color VignetteColor { get; private set; } = BrickWallAlive.VignetteColor;
        /// <summary>추월 알림 글("추월!"·"추월당함"). 없으면 빈 글.</summary>
        public string OvertakeText { get; private set; } = "";
        public bool OvertakeUp => overtakeUp;
        public float OvertakeAge { get; private set; } = 99f;
        /// <summary>순위표 내 줄 번쩍임(0~1). 추월이면 초록, 당하면 빨강.</summary>
        public float RankFlash { get; private set; }

        public static float OvertakeSeconds(bool up) => up ? 0.9f : 0.7f;
        public static readonly Color OvertakeUpColor = new Color(0.239f, 0.863f, 0.518f);
        public static readonly Color OvertakeDownColor = new Color(1f, 0.541f, 0.541f);

        /// <summary>지금 보이는 문제 번호 — 다음 문제로 넘어가면 달라진다. 글자가 아직 안 떴으면 -1이라 못 본 문제에 답하지 못한다.</summary>
        public int Question => state.Me != null && (towers == null || towers.Mine != null && towers.Mine.Asks(state.Me))
            ? BrickAim.QuestionOf(state.Me) : BrickJarTouch.None;

        /// <summary>내 앞이 큰 장독인가 — 그러면 화면 어디를 눌러도 친다.</summary>
        public bool BigFront
        {
            get
            {
                var cell = MyCell;
                return cell != null && cell.Big;
            }
        }

        private BrickCell MyCell => state.Me != null && state.Match != null ? state.Match.Sequence?.At(state.Me) : null;

        /// <summary>화면 자리(픽셀, 왼쪽 아래 원점)에 있는 내 작은 장독. 0 왼쪽, 1 오른쪽, 없으면 -1.</summary>
        private int JarAt(Vector2 screen) => JarAtOverride != null ? JarAtOverride(screen) : rig != null ? rig.JarAt(screen) : BrickJarTouch.None;

        /// <summary>시험이 장독 자리를 직접 넣는 자리.</summary>
        internal System.Func<Vector2, int> JarAtOverride { get; set; }

        /// <summary>
        /// 손가락이 방금 누른 내 작은 장독. 큰 장독 연타가 남은 것이면 장독을 안 누른 것으로 친다 — 그 손가락으로도 옆으로 밀어 답할 수는 있다.
        /// </summary>
        public int PressJar(Vector2 screen, float time) => mash.Press(time, BigFront) ? BrickJarTouch.None : JarAt(screen);

        public void PressKey(int dir, float time)
        {
            if (!mash.Press(time, BigFront)) Strike(dir);
        }

        public bool TryTowerTop(string entityId, out Vector3 world)
        {
            world = default;
            return towers != null && towers.TryTowerTop(entityId, out world);
        }

        /// <summary>내 탑이 가리는 곳(탑 꼭대기, 월드)과 탑의 반 너비. 그 뒤의 남 이름표를 숨기는 데 쓴다.</summary>
        public bool TryMyTower(out Vector3 top) => TryTowerTop(state.MyEntityId, out top);

        public void Strike(int dir)
        {
            if (BigFront || Question != BrickJarTouch.None) swipeInput.Swipe(dir);
        }

        /// <summary>시험이 그리는 틱을 직접 넣는 자리.</summary>
        internal System.Func<double> TickOverride { get; set; }

        private double LocalTick() => TickOverride != null ? TickOverride() : TriGrabRenderTicks.Local(runner);

        public void Tick(float now)
        {
            if (!state.Received) return;
            var match = state.Match;
            var me = state.Me;
            double local = LocalTick();
            bool live = match.Phase == BrickPhase.Live;
            Over = match.Phase == BrickPhase.Over;

            RefreshStats(match, me, live, local);
            RefreshCombo(match, me, local, now);
            RefreshHelp(match, me, live, local);

            float tension = alive != null && live ? alive.Tension : 0f;
            float edge = alive != null && live ? BrickWallAlive.VignetteAlpha(tension, alive.SinceBeat(now)) : 0f, rush = live ? RushAlpha(me, local) : 0f;
            VignetteAlpha = ShownVignette(BrickWallStageLighting.HighFx, Mathf.Max(edge, rush));
            VignetteColor = BrickWallAlive.EdgeColor(edge, rush);
            RefreshIntro(local);

            //  3·2·1은 선수 입장 뒤 — 판 여는 틱(출발 틱 + 입장)에 끝난다.
            var ticker = runner?.tickUpdater;
            bool running = runner != null && runner.gameState == GameFramework.Runner.RunnerState.Playing;
            SetCountdown(RaceCountdown.At(BrickConfig.MatchStartTick(startState != null ? startState.StartTick.CurrentValue : long.MaxValue),
                ticker?.interval ?? 0d, ticker?.elapsedTime ?? 0d, running), live);

            float dt = lastTickAt < 0f ? 0f : Mathf.Max(0f, now - lastTickAt);
            lastTickAt = now;
            BuildRanks(match, live, dt);
            IsFirst = rankRows.Count > 0 && rankRows[0].Mine;
            RankText = RankLabel(MyRank);
            RefreshOvertake(me, live, local, now);
            BuildTags(match, live);
            ObserveEnd(match, now);
        }

        private void RefreshStats(BrickMatch match, BrickPlayer me, bool live, double local)
        {
            int remaining = me != null ? match.Remaining(me) : -1;
            if (remaining != shownRemaining) { shownRemaining = remaining; RemainingText = remaining >= 0 ? Num(remaining) : ""; }
            if (match.Height != shownTotal) { shownTotal = match.Height; TotalText = "/ " + shownTotal; }
            ProgressFraction = me != null ? Progress(me.Idx, match.Height) : 0f;
            if (me != null) saidLastThree = BrickWallAlive.ResetLastThree(saidLastThree, remaining);
            //  글은 0.1초 단위로만 바뀌니, 같은 단위면 글을 다시 만들지 않는다.
            int timeTenths = live && match.StartTick >= 0 ? Tenths(local - match.StartTick) : -1;
            if (timeTenths != shownTimeTenths) { shownTimeTenths = timeTenths; TimeText = timeTenths >= 0 ? $"{timeTenths / 10}.{timeTenths % 10}초" : ""; }
            int endTenths = live && match.EndTick >= 0 ? Tenths(match.EndTick - local) : -1;
            if (endTenths != shownEndTenths) { shownEndTenths = endTenths; EndText = endTenths >= 0 ? $"끝까지 {endTenths / 10}.{endTenths % 10}" : ""; }
        }

        private static int Tenths(double ticks) => double.IsNaN(ticks) ? -1 : (int)(System.Math.Max(0d, ticks * BrickConfig.TickSeconds) * 10d);

        private static float Square(float v) => v * v;

        private int shownMegas;
        private float slamAt = float.NegativeInfinity;

        private void RefreshCombo(BrickMatch match, BrickPlayer me, double local, float now)
        {
            int combo = me == null || Over ? 0 : BrickJarRead.Combo(me, local);
            if (combo < ShownCombo) combo = 0;
            if (combo > Combo) comboAt = now;
            else if (combo == 0 && Combo > 0 && !Over)
            {
                LostCombo = Combo;
                lostAt = now;
            }
            Combo = combo;
            LostAge = now - lostAt;
            if (combo > 0 || LostAge >= LostSeconds) LostCombo = 0;
            float since = now - comboAt;
            ComboHit = since >= 0f && since < PopSeconds ? Square(1f - since / PopSeconds) : 0f;
            float pop = 0.45f * ComboHit;
            int megas = me != null ? me.Megas : 0;
            if (megas > shownMegas) slamAt = now + BrickJarTiming.BoomAt(BrickConfig.FuseStage(me.Combo));
            shownMegas = megas;
            float slam = now - slamAt;
            ComboSlam = slam >= 0f && slam < SlamSeconds ? Square(1f - slam / SlamSeconds) : 0f;
            pop = Mathf.Max(pop, 0.95f * ComboSlam);
            if (combo == 0) ComboCracks = 0;
            else if (slam >= 0f) ComboCracks = Mathf.Min(MaxCracks, BrickConfig.FuseStage(combo));
            ComboHeat = combo > 0 ? Mathf.Clamp01(1f - BrickJarRead.FuseSeconds(me, local) / HeatSeconds) : 0f;
            bool full = me != null && BrickJarRead.IsFull(me, local);
            ComboHot = full || slam < SlamSeconds;
            ComboScale = (1f + pop) * (ComboHot ? 1.12f : 1f);
            ComboFuse = combo > 0 ? BrickJarRead.FuseLeft(me, local) : 0f;
        }

        private void RefreshHelp(BrickMatch match, BrickPlayer me, bool live, double local)
        {
            HelpText = HelpExtra = "";
            if (!live || me == null || me.Done || double.IsNaN(local)) return;
            if (BrickWallStunFx.IsStunned(me.StunUntilTick, local))
            {
                var missed = BrickJarRead.Shown(match.Sequence, me, true);
                if (missed == null || missed.Big) return;
                HelpText = StunText(missed.Ink);
                if (BrickJarRead.IsLongStun(me)) HelpExtra = LongStunText;
                return;
            }
            if (ShowsMash(MyCell, me, state.OpenTick, local)) HelpText = MashText;
        }

        private static float RushAlpha(BrickPlayer me, double local) => me == null ? 0f
            : BrickWallAlive.RushAlpha(BrickConfig.FuseStage(me.Combo), BrickJarRead.Rush(BrickJarRead.FuseSeconds(me, local)));

        /// <summary>큰 장독 앞에서 한동안 가만히 있나.</summary>
        public static bool ShowsMash(BrickCell cell, BrickPlayer me, long openTick, double tick) =>
            cell != null && cell.Big && !me.Done && openTick != long.MaxValue
            && (tick - System.Math.Max(openTick, System.Math.Max(me.LastTick, me.StunUntilTick))) * BrickConfig.TickSeconds >= BrickJarTiming.BigHintIdle;

        /// <summary>기절 중 글: 글씨 색 이름을 그 색으로 적는다.</summary>
        public static string StunText(int ink) => ink >= 0 && ink < StunTexts.Length ? StunTexts[ink] : "";

        private static string[] BuildStunTexts()
        {
            var a = new string[BrickConfig.ColorCount + BrickConfig.RareColorCount];
            for (int i = 0; i < a.Length; i++) a[i] = $"글씨 색은 <color={BrickJarInk.Html(i)}>{BrickJarInk.Name(i)}</color>!";
            return a;
        }

        //  추월: 판 시작 1초 뒤부터, 내 등수가 실제로 바뀐 순간만(순위표와 같은 순서).
        private void RefreshOvertake(BrickPlayer me, bool live, double local, float now)
        {
            long open = state.OpenTick;
            double sinceStart = open == long.MaxValue || double.IsNaN(local) ? -1d : (local - open) * BrickConfig.TickSeconds;
            int turn = overtake.Update(MyRank, live, sinceStart, me == null || me.Done);
            if (turn != 0)
            {
                overtakeUp = turn > 0;
                overtakeAt = now;
                sound?.PlayRank(overtakeUp);
            }
            OvertakeAge = now - overtakeAt;
            OvertakeText = OvertakeAge >= 0f && OvertakeAge < OvertakeSeconds(overtakeUp) ? (overtakeUp ? BrickWallAlive.OvertakeUpText : BrickWallAlive.OvertakeDownText) : "";
            RankFlash = OvertakeAge >= 0f && OvertakeAge < BrickWallAlive.RankFlashSeconds ? 1f - OvertakeAge / BrickWallAlive.RankFlashSeconds : 0f;
        }

        private void OnHappened(BrickJarEvent e)
        {
            if (!e.Mine || e.Kind != BrickJarHappening.Break && e.Kind != BrickJarHappening.BigBreak) return;
            if (state.Me == null || state.Match == null
                || !BrickWallAlive.ShouldSayLastThree(saidLastThree, state.Match.Remaining(state.Me), state.Match.Phase == BrickPhase.Live)) return;
            saidLastThree = true;
            Say(BrickWallAlive.LastText(state.Match.Remaining(state.Me)), BrickWallAlive.LastThreeColor, Time.time);
        }

        /// <summary>연출 효과를 끄면 막판 가장자리 어둠도 안 그린다(설정 설명과 같게).</summary>
        public static float ShownVignette(bool highFx, float alpha) => highFx ? alpha : 0f;

        public int MyRank { get; private set; }

        //  List.Sort(Comparison)는 호출마다 어댑터를 새로 만든다 — 비교기 객체를 하나 두고 재사용한다.
        private sealed class RankComparer : IComparer<BrickPlayer>
        {
            public int Compare(BrickPlayer a, BrickPlayer b) => CompareRank(a, b);
        }

        private sealed class SeatComparer : IComparer<BrickPlayer>
        {
            public int Compare(BrickPlayer a, BrickPlayer b) => a.Seat.CompareTo(b.Seat);
        }

        private static readonly RankComparer RankCmp = new RankComparer();

        private static readonly SeatComparer SeatCmp = new SeatComparer();

        private static readonly string[] RankLabels = BuildRankLabels();


        private static string[] BuildRankLabels()
        {
            var a = new string[17];
            a[0] = "";
            for (int i = 1; i < a.Length; i++) a[i] = i + "등";
            return a;
        }

        /// <summary>순위 글. 같은 등수면 같은 문자열을 돌려줘 매 프레임 새로 만들지 않는다.</summary>
        public static string RankLabel(int rank)
            => rank <= 0 ? "" : rank < RankLabels.Length ? RankLabels[rank] : rank + "등";

        /// <summary>
        /// 서버가 확정한 선수만으로 센 내 등수(없으면 0). 순위 글·순위표·추월 알림이 모두 이 등수를 본다 —
        /// 예측 등수로 알리면 서버가 내 치기를 거절해 되감길 때 "추월!"과 "추월당함"이 한 쌍으로 뜨고, 표시와 알림이 어긋난다.
        /// </summary>
        public static int ServerRank(BrickMatch match, string myEntityId, List<BrickPlayer> scratch)
        {
            if (match == null) return 0;
            scratch.Clear();
            scratch.AddRange(match.Players);
            scratch.Sort(RankCmp);
            for (int i = 0; i < scratch.Count; i++)
                if (scratch[i].EntityId == myEntityId) return i + 1;
            return 0;
        }

        private void SetCountdown(CountdownFrame frame, bool live)
        {
            WaitingText = "";
            CountIsGo = false;
            switch (frame.Kind)
            {
                case CountdownKind.Number:
                    if (frame.Number != soundedCount) { soundedCount = frame.Number; sound?.PlayCountBeat(); }
                    CountText = CountLabel(frame);
                    CountScale = RaceCountdown.Scale(frame.SecondsIn);
                    CountAlpha = 1f;
                    break;
                case CountdownKind.Go:
                    if (frame.SecondsIn >= CountGoSeconds) { CountText = ""; break; }
                    if (!soundedGo) { soundedGo = true; sound?.PlayGo(); }
                    CountText = CountLabel(frame);
                    CountIsGo = true;
                    CountScale = GoScale((float)frame.SecondsIn);
                    CountAlpha = GoAlpha((float)frame.SecondsIn);
                    break;
                case CountdownKind.Waiting:
                    CountText = "";
                    //  입장이 시작되면 "n / n 대기 중"은 거둔다 — 제목이 그 자리를 대신한다.
                    if (!live && IntroProgress <= 0f && startState != null && startState.TotalCount.CurrentValue > 0)
                    {
                        int ready = startState.ReadyCount.CurrentValue, all = startState.TotalCount.CurrentValue;
                        if (ready != shownReady || all != shownTotalPlayers)
                        {
                            shownReady = ready; shownTotalPlayers = all;
                            waitingCache = $"{ready} / {all} 대기 중";
                        }
                        WaitingText = waitingCache;
                    }
                    break;
                default:
                    CountText = "";
                    break;
            }
        }

        private void BuildRanks(BrickMatch match, bool live, float dt)
        {
            rankRows.Clear();
            MyRank = 0;
            //  순서·등수는 서버 확정 값으로, 줄에 쓰는 남은 수·진행은 내 예측 값으로(표시는 부드럽게, 등수는 알림과 같게).
            rankPlayers.Clear();
            if (match != null) rankPlayers.AddRange(match.Players);
            rankPlayers.Sort(RankCmp);
            double local = LocalTick();
            long tick = double.IsNaN(local) ? 0 : (long)System.Math.Floor(local);
            for (int i = 0; i < rankPlayers.Count; i++)
            {
                var p = rankPlayers[i];
                bool mine = p.EntityId == state.MyEntityId;
                if (mine)
                {
                    MyRank = i + 1;
                    if (state.Me != null) p = state.Me;
                }
                rankRows.Add(new RankRow(p.EntityId, NameOf(p.EntityId), p.Seat, i + 1, match.Remaining(p),
                    Progress(p.Idx, match.Height), p.Done, p.StunUntilTick > tick && !p.Done, mine, rankSlide.Step(p.EntityId, i, dt)));
            }
        }

        /// <summary>순위: 많이 깬 쪽이 앞, 같으면 먼저 끝낸 쪽, 그래도 같으면 자리 번호 순.</summary>
        public static int CompareRank(BrickPlayer a, BrickPlayer b)
        {
            int c = b.Idx.CompareTo(a.Idx);
            if (c != 0) return c;
            long da = a.Done ? a.DoneTick : long.MaxValue, db = b.Done ? b.DoneTick : long.MaxValue;
            c = da.CompareTo(db);
            return c != 0 ? c : a.Seat.CompareTo(b.Seat);
        }

        private static readonly string[] Numbers = BuildNumbers();

        private static string[] BuildNumbers() { var a = new string[200]; for (int i = 0; i < a.Length; i++) a[i] = i.ToString(); return a; }

        public static string Num(int n) => n >= 0 && n < Numbers.Length ? Numbers[n] : n.ToString();

        public static float Progress(int done, int total) => total <= 0 ? 0f : Mathf.Clamp01(done / (float)total);

        /// <summary>카운트다운 문구: 3·2·1, 출발 뒤 0.5초는 "쾅!", 그 밖엔 빈 글.</summary>
        public static string CountLabel(CountdownFrame frame)
        {
            switch (frame.Kind)
            {
                case CountdownKind.Number: return Num(frame.Number);
                case CountdownKind.Go: return frame.SecondsIn < CountGoSeconds ? CountGoText : "";
                default: return "";
            }
        }

        /// <summary>"쾅!" 팝: 0.5초 동안 0.5배에서 1.2배로 튀고 1.1배쯤으로 가라앉는다.</summary>
        public static float GoScale(float seconds)
        {
            float k = Mathf.Clamp01(seconds / CountGoSeconds);
            return k < 0.2f ? 0.5f + k / 0.2f * 0.7f : 1.2f - (k - 0.2f) * 0.2f;
        }

        public static float GoAlpha(float seconds)
        {
            float k = Mathf.Clamp01(seconds / CountGoSeconds);
            return k > 0.6f ? 1f - (k - 0.6f) / 0.4f : 1f;
        }

        private string NameOf(string id)
        {
            string name = entityRegistry?.Get(id)?.Get<PlayerLook>()?.DisplayName;
            if (!string.IsNullOrEmpty(name)) return name;
            int seat = state.Match?.Get(id)?.Seat ?? -1;
            return seat >= 0 && seat < SeatFallback.Length ? SeatFallback[seat] : "?";
        }

        private void BuildTags(BrickMatch match, bool live)
        {
            tags.Clear();
            BrickWallViewPlayers.Collect(state, players);
            int lead = int.MaxValue;
            foreach (var p in players) lead = System.Math.Min(lead, match.Remaining(p));
            foreach (var p in players)
            {
                if (p.EntityId == state.MyEntityId) continue;
                bool leading = live && match.Remaining(p) == lead;
                string text = null;
                if (tagCache.TryGetValue(p.EntityId, out var c) && c.Remaining == match.Remaining(p) && c.Done == p.Done && c.Leading == leading)
                {
                    //  이름은 늦게 올 수 있어 같은 값이어도 이름이 바뀌었는지 본다.
                    string name = NameOf(p.EntityId);
                    if (c.Text.Contains(name)) text = c.Text;
                }
                if (text == null)
                {
                    text = TagText(NameOf(p.EntityId), match.Remaining(p), p.Done, leading);
                    tagCache[p.EntityId] = new TagCache { Remaining = match.Remaining(p), Done = p.Done, Leading = leading, Text = text };
                }
                tags.Add(new Tag(p.EntityId, text, TriGrabPalette.Seat(p.Seat)));
            }
        }

        private void RefreshIntro(double local)
        {
            IntroProgress = BrickWallIntro.Progress(state, local);
            IntroTitleAlpha = BrickWallIntro.TitleAlpha(IntroProgress);
            IntroTitleScale = BrickWallIntro.TitleScale(IntroProgress);
            introChips.Clear();
            if (!IntroActive) return;
            BrickWallViewPlayers.Collect(state, players);
            players.Sort(SeatCmp);
            foreach (var p in players)
            {
                bool mine = p.EntityId == state.MyEntityId;
                introChips.Add(new IntroChip(mine ? IntroMe : NameOf(p.EntityId), TriGrabPalette.Seat(p.Seat), mine,
                    BrickWallIntro.ChipScale(p.Seat, IntroProgress)));
            }
        }

        private void ObserveEnd(BrickMatch match, float now)
        {
            if (match.EndTick >= 0 && lastEndTick < 0)
            {
                BrickPlayer first = null;
                foreach (var p in match.Players) if (p.Done && (first == null || p.DoneTick < first.DoneTick)) first = p;
                if (first != null)
                {
                    if (first.EntityId == state.MyEntityId) Say("다 깼다! 1등!", SeatColor(first.EntityId), now);
                    else
                    {
                        int sec = Mathf.RoundToInt(BrickConfig.EndAfterFirstFinishTicks * BrickConfig.TickSeconds);
                        Say($"{NameOf(first.EntityId)} 다 깼다! {sec}초 남음", SeatColor(first.EntityId), now);
                    }
                }
            }
            lastEndTick = match.EndTick;
        }

        private Color SeatColor(string id) => TriGrabPalette.Seat(state.Match?.Get(id)?.Seat ?? -1);

        private void Say(string text, Color color, float now)
        {
            notice = text;
            noticeColor = color;
            noticeUntil = now + NoticeSeconds;
        }

        public static string TagText(string name, int remaining, bool done, bool leading)
            => (done ? "완주 " : leading ? "선두 " : "") + name + " " + remaining;

        /// <summary>나가기 확인 창 같은 모달이 떠 있는 동안 true — 키보드 치기를 받지 않는다.</summary>
        public bool KeyboardBlocked { get; set; }

        public static int PickKey(System.Func<Key, bool> wasPressed, bool blocked)
        {
#if UNITY_EDITOR || UNITY_STANDALONE
            if (blocked) return -1;
            foreach (var key in StrikeKeys)
            {
                if (wasPressed(key)) return KeyDir(key);
            }
#endif
            return -1;
        }

        public static readonly Key[] StrikeKeys = { Key.LeftArrow, Key.A, Key.RightArrow, Key.D };

        public static int KeyDir(Key key)
        {
            switch (key)
            {
                case Key.LeftArrow: case Key.A: return 0;
                case Key.RightArrow: case Key.D: return 1;
                default: return -1;
            }
        }

        /// <summary>이 프레임에 눌린 치기 키(에디터·PC). 없으면 -1.</summary>
        public int PollKeyboard()
        {
            var keyboard = Keyboard.current;
            return keyboard == null ? -1 : PickKey(key => keyboard[key].wasPressedThisFrame, KeyboardBlocked);
        }

        public void Dispose()
        {
            if (towers != null) towers.Happened -= OnHappened;
        }
    }
}
