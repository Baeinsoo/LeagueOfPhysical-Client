using System.Collections.Generic;
using LOP.TriGrab.Brick;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LOP.UI
{
    /// <summary>
    /// 벽 허물기 HUD의 값. 판 넷(글자·글씨 색), 위 띠, 남은 수·연속·시간, 끝까지 남은 초, 기절 글, 남의 이름표, 날아가는 방해 벽돌, 알림 한 줄.
    /// 값은 매 프레임 상태에서 읽고, 화면 좌표 바꾸기는 View가 한다.
    /// </summary>
    public class BrickWallHudViewModel : System.IDisposable
    {
        public const float SwipeThresholdOfWidth = 0.04f;
        public const float PanelOffsetX = 0.285f;
        public const float PanelOffsetTop = -0.12f;
        public const float PanelOffsetBottom = 0.05f;
        public const float PanelHalfWidth = 90f;
        public const float PanelHalfHeight = 46f;
        public const float FlashSeconds = 0.7f;
        public const float NoticeSeconds = 2.2f;

        public const string BandText = "보이는 색으로";
        public const string BandReadyText = "준비";
        public const string JunkText = "아무 데나";
        public const string StunText = "기절!";
        public const float BoltSeconds = 0.5f;
        public const float PressSeconds = 0.22f;
        public const float TierSeconds = 1f;
        public const float BreakSeconds = 0.9f;
        public const float BoltShowSeconds = 0.55f;
        public const float HintSeconds = 5f;
        public const float CountGoSeconds = 0.5f;
        public const float LeftColumnLeft = 14f;
        public const float LeftColumnWidth = 122f;
        /// <summary>콤보 상자 밑 "콤보 x5 · 불붙었다!" 줄과 번개 글자까지 포함한 왼쪽 띠의 가장 오른쪽 끝(패널 좌표).</summary>
        public const float LeftColumnReach = 214f;
        public const float RankWidth = 160f;
        public const float RankRight = 18f;
        public const string CountGoText = "쾅!";
        public static readonly Color BreakColor = new Color(0.647f, 0.612f, 0.769f);
        public static readonly string[] Arrows = { "↖", "↙", "↗", "↘" };
        static readonly string[] JunkNames = { "바나나", "양말", "변기" };

        public readonly struct PanelSpec
        {
            public readonly string Text;
            public readonly Color TextColor;
            public readonly bool Junk;
            public PanelSpec(string text, Color textColor, bool junk) { Text = text; TextColor = textColor; Junk = junk; }
        }

        public readonly struct Tag
        {
            public readonly string EntityId, Text;
            public readonly Color Border;
            public Tag(string entityId, string text, Color border) { EntityId = entityId; Text = text; Border = border; }
        }

        public readonly struct Flight
        {
            public readonly string From, To;
            public readonly int Emoji;
            public readonly float K;
            public Flight(string from, string to, int emoji, float k) { From = from; To = to; Emoji = emoji; K = k; }
        }

        public readonly struct RankRow
        {
            public readonly string EntityId, Name;
            public readonly int Seat, Rank, Remaining;
            public readonly float Progress;
            public readonly bool Done, Stunned, Mine;
            public RankRow(string entityId, string name, int seat, int rank, int remaining, float progress, bool done, bool stunned, bool mine)
            {
                EntityId = entityId; Name = name; Seat = seat; Rank = rank; Remaining = remaining; Progress = progress;
                Done = done; Stunned = stunned; Mine = mine;
            }
        }

        private readonly BrickWallClientState state;
        private readonly MatchStartState startState;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly BrickWallSwipeInput swipeInput;
        private readonly BrickWallTowersView towers;
        private readonly BrickWallCameraRig rig;
        private readonly CameraController cameraController;
        private readonly List<BrickPlayer> players = new List<BrickPlayer>();
        private readonly List<Tag> tags = new List<Tag>();
        private readonly List<Flight> flights = new List<Flight>();
        private readonly List<RankRow> rankRows = new List<RankRow>();
        private readonly List<BrickPlayer> rankPlayers = new List<BrickPlayer>();
        private readonly struct FlightKey : System.IEquatable<FlightKey>
        {
            public readonly string From, To;
            public readonly long LandTick;
            public FlightKey(string from, string to, long landTick) { From = from; To = to; LandTick = landTick; }
            public bool Equals(FlightKey o) => From == o.From && To == o.To && LandTick == o.LandTick;
        }

        private struct TagCache { public int Remaining; public bool Done, Leading; public string Text; }

        private static readonly string[] SeatFallback = { "1P", "2P", "3P", "4P", "5P", "6P", "7P", "8P", "9P" };
        private List<FlightKey> prevFlights = new List<FlightKey>();
        private List<FlightKey> curFlights = new List<FlightKey>();
        private readonly Dictionary<string, TagCache> tagCache = new Dictionary<string, TagCache>();
        private readonly PanelSpec[] panelBuffer = new PanelSpec[4];
        private int panelKey = -1;
        private PanelSpec[] panels;
        private int shownRemaining = int.MinValue, shownStreak = int.MinValue, shownTimeTenths = int.MinValue, shownEndTenths = int.MinValue;
        private int lastLayout = -1;
        private bool wasLive;
        private float flashUntil = -1f;
        private long lastEndTick = -1;
        private string notice = "";
        private Color noticeColor = Color.white;
        private float noticeUntil = -1f;
        private bool flashIsChange;
        private float now;
        private int combo, maxCombo, bolts;
        private float readyAt;
        private bool started;
        private readonly IBrickWallSound sound;
        private int soundedCount = -1;
        private bool soundedGo;
        private float tierUntil = -1f, breakUntil = -1f, boltUntil = -1f, pressAt = -100f, countGoAt = -1f;
        private string tierText = "";
        private int pressDir = -1;
        private bool pressOk;
        private float firstActionDeadline = -1f;

        public BrickWallHudViewModel(BrickWallClientState state, GameFramework.Runner.IRunner runner,
            GameFramework.World.EntityRegistry entityRegistry, BrickWallSwipeInput swipeInput,
            BrickWallTowersView towers, BrickWallCameraRig rig, CameraController cameraController, MatchStartState startState,
            IBrickWallSound sound = null)
        {
            this.sound = sound;
            this.startState = startState;
            if (towers != null) towers.Fx += OnFx;
            this.state = state;
            this.runner = runner;
            this.entityRegistry = entityRegistry;
            this.swipeInput = swipeInput;
            this.towers = towers;
            this.rig = rig;
            this.cameraController = cameraController;
        }

        public bool Received => state.Received;
        public PanelSpec[] Panels => panels;
        public string Band { get; private set; } = "";
        /// <summary>배치가 바뀐 직후 1 → 0으로 줄어드는 값(0.7초).</summary>
        public float Flash { get; private set; }
        public string RemainingText { get; private set; } = "";
        public string StreakText { get; private set; } = "";
        public string TimeText { get; private set; } = "";
        public string EndText { get; private set; } = "";
        public bool Stunned { get; private set; }
        public string Why { get; private set; } = "";
        public string Notice => Time.time < noticeUntil ? notice : "";
        public Color NoticeColor => noticeColor;
        public float NoticeAlpha => Mathf.Clamp01((noticeUntil - Time.time) * 2f);
        public IReadOnlyList<Tag> Tags => tags;
        public IReadOnlyList<Flight> Flights => flights;
        /// <summary>내 줄 진행(깬 수 / 전체). 0~1.</summary>
        public float ProgressFraction { get; private set; }
        public string TotalText { get; private set; } = "";
        public string RankText { get; private set; } = "";
        public bool IsFirst { get; private set; }
        public string ComboText { get; private set; } = "–";
        public Color ComboColor { get; private set; } = TierColorOf(0);
        public string MaxComboText { get; private set; } = "";
        /// <summary>맞힌 직후 0.15초 동안 1을 넘었다 돌아오는 콤보 숫자 크기.</summary>
        public float ComboPulse { get; private set; } = 1f;
        public int JunkFilled { get; private set; }
        public string JunkLeftText { get; private set; } = "";
        public string TierLine { get; private set; } = "";
        public Color TierLineColor { get; private set; } = Color.white;
        public float TierLineAlpha { get; private set; }
        public bool BoltVisible { get; private set; }
        public float BoltAlpha { get; private set; }
        /// <summary>마지막으로 누른 판 번호와 몇 초 지났나(눌림·맞음/틀림 테두리용). 없으면 -1.</summary>
        public int PressDir => pressDir;
        public float PressAge { get; private set; } = 99f;
        public bool PressOk => pressOk;
        public string CountText { get; private set; } = "";
        public float CountScale { get; private set; } = 1f;
        public float CountAlpha { get; private set; } = 1f;
        public bool CountIsGo { get; private set; }
        public string WaitingText { get; private set; } = "";
        public bool BadgeVisible { get; private set; }
        public bool WarnVisible { get; private set; }
        public float WarnAlpha { get; private set; } = 1f;
        public bool HintVisible { get; private set; }
        public BrickCell WhyCell { get; private set; }
        public IReadOnlyList<RankRow> Ranks => rankRows;
        public int Bolts => bolts;
        public int MaxCombo => maxCombo;
        public Camera Camera => cameraController != null ? cameraController.MainCamera : null;

        public bool TryMyBottomBrickScreen(out Vector2 cameraPixels)
        {
            cameraPixels = default;
            return rig != null && rig.TryMyBottomBrickScreen(out cameraPixels);
        }

        public bool TryMyFaceScreenRect(out Rect cameraPixels)
        {
            cameraPixels = default;
            return rig != null && rig.TryMyFaceScreenRect(out cameraPixels);
        }

        /// <summary>쓸기 안내 점선이 시작하는 자리(패널 좌표): 얼굴판 옆 가장자리 바깥 — 점선이 벽돌 글자 위로 지나가지 않게.</summary>
        public static Vector2 HintFrom(Vector2 brick, float faceHalfWidth, int dir)
        {
            bool right = dir >= 2;
            return new Vector2(brick.x + (right ? 1f : -1f) * (faceHalfWidth + HintFaceGap), brick.y + (dir % 2 == 1 ? 0f : -6f));
        }

        /// <summary>쓸기 안내 점선이 끝나는 자리: 판 안쪽 가장자리 조금 안.</summary>
        public static Vector2 HintTo(Vector2 panelCenter, int dir)
            => new Vector2(panelCenter.x + (dir >= 2 ? -1f : 1f) * (PanelHalfWidth - 5f + 10f), panelCenter.y);

        public const float HintFaceGap = 14f;

        public bool TryTowerTop(string entityId, out Vector3 world)
        {
            world = default;
            return towers != null && towers.TryTowerTop(entityId, out world);
        }

        public void Swipe(int dir) => swipeInput.Swipe(dir);

        public void Tick(float now)
        {
            if (!state.Received) return;
            var match = state.Match;
            var me = state.Me;
            double local = TriGrabRenderTicks.Local(runner);
            long tick = double.IsNaN(local) ? 0 : (long)System.Math.Floor(local);
            bool live = match.Phase == BrickPhase.Live;

            var cell = me != null ? NextRuleCell(match, me) : null;
            panels = me != null ? RefreshPanels(match, me) : null;
            if (cell != null)
            {
                if (live && (!wasLive || cell.Layout != lastLayout))
                {
                    flashUntil = now + FlashSeconds;
                    flashIsChange = wasLive && cell.Layout != lastLayout;
                }
                lastLayout = cell.Layout;
            }
            wasLive = live;
            Flash = Mathf.Clamp01((flashUntil - now) / FlashSeconds);

            Band = match.Phase == BrickPhase.Over ? "" : live ? BandText : BandReadyText;
            int remaining = me != null ? me.Remaining : -1;
            if (remaining != shownRemaining) { shownRemaining = remaining; RemainingText = remaining >= 0 ? remaining.ToString() : ""; }
            int streak = me != null && me.Streak > 0 ? me.Streak : 0;
            if (streak != shownStreak) { shownStreak = streak; StreakText = streak > 0 ? $"연속 {streak}/{BrickConfig.JunkEvery}" : ""; }
            //  글은 0.1초 단위로만 바뀌니, 같은 단위면 글을 다시 만들지 않는다.
            int timeTenths = live && match.StartTick >= 0 ? (int)(System.Math.Max(0d, (local - match.StartTick) * BrickConfig.TickSeconds) * 10d) : -1;
            if (timeTenths != shownTimeTenths) { shownTimeTenths = timeTenths; TimeText = timeTenths >= 0 ? $"{timeTenths / 10}.{timeTenths % 10}초" : ""; }
            int endTenths = live && match.EndTick >= 0 ? (int)(System.Math.Max(0d, (match.EndTick - local) * BrickConfig.TickSeconds) * 10d) : -1;
            if (endTenths != shownEndTenths) { shownEndTenths = endTenths; EndText = endTenths >= 0 ? $"끝까지 {endTenths / 10}.{endTenths % 10}" : ""; }

            Stunned = me != null && me.StunUntilTick > tick && !me.Done;
            Why = Stunned ? WhyLine(me.Current) : "";
            WhyCell = Stunned && Why.Length > 0 ? me.Current : null;

            this.now = now;
            RefreshHudValues(match, me, live, local, now);

            BuildTags(match, live);
            BuildFlights(match, local, now);
            ObserveEnd(match, now);
        }

        private void OnFx(BrickWallFxEvent e)
        {
            if (!e.Mine) return;
            switch (e.Kind)
            {
                case BrickWallFxKind.Hit:
                    pressDir = e.Dir; pressOk = true; pressAt = Time.time;
                    break;
                case BrickWallFxKind.Break:
                    if (e.Junk) { readyAt = Time.time; break; }
                    combo++;
                    maxCombo = System.Math.Max(maxCombo, combo);
                    comboHitAt = Time.time;
                    string tier = ComboTierName(combo);
                    if (tier != null)
                    {
                        tierText = $"콤보 x{combo} · {tier}";
                        tierColor = TierColorOf(combo);
                        tierUntil = Time.time + TierSeconds;
                        sound?.PlayComboTier(combo);
                    }
                    if (IsBolt(Time.time, readyAt)) { bolts++; boltUntil = Time.time + BoltShowSeconds; sound?.PlayBolt(); }
                    readyAt = Time.time;
                    break;
                case BrickWallFxKind.Crack:
                    break;
                case BrickWallFxKind.Miss:
                    pressDir = e.Dir; pressOk = false; pressAt = Time.time;
                    if (ComboBroke(combo))
                    {
                        tierText = BreakText; tierColor = BreakColor; tierUntil = Time.time + BreakSeconds;
                    }
                    combo = 0;
                    readyAt = Time.time + BrickConfig.StunTicks * BrickConfig.TickSeconds;
                    break;
            }
        }

        private string waitingCache = "";
        private int shownTotal = -1, shownCombo = -1, shownMaxCombo = -1, shownJunkLeft = -1, shownReady = -1, shownTotalPlayers = -1;
        private float comboHitAt = -100f;
        private Color tierColor = Color.white;

        private void RefreshHudValues(BrickMatch match, BrickPlayer me, bool live, double local, float now)
        {
            //  출발: 카운트다운이 끝났거나 서버가 Live라고 알린 첫 순간 "벽돌이 바닥에 온 때"의 시작점을 잡는다.
            var ticker = runner?.tickUpdater;
            bool running = runner != null && runner.gameState == GameFramework.Runner.RunnerState.Playing;
            var frame = RaceCountdown.At(startState != null ? startState.StartTick.CurrentValue : long.MaxValue,
                ticker?.interval ?? 0d, ticker?.elapsedTime ?? 0d, running);
            if (!started && (live || frame.Kind == CountdownKind.Go || frame.Kind == CountdownKind.Hidden))
            {
                started = true;
                readyAt = now;
                firstActionDeadline = now + HintSeconds;
            }
            SetCountdown(frame, live);

            if (me != null)
            {
                ProgressFraction = Progress(me.Idx, me.Queue.Count);
                if (me.Queue.Count != shownTotal) { shownTotal = me.Queue.Count; TotalText = "/ " + shownTotal; }
            }
            else ProgressFraction = 0f;

            ComboColor = TierColorOf(combo);
            if (combo != shownCombo) { shownCombo = combo; ComboText = combo > 0 ? "x" + combo : "–"; }
            if (maxCombo != shownMaxCombo) { shownMaxCombo = maxCombo; MaxComboText = maxCombo > 0 ? "최고 " + maxCombo : ""; }
            float since = now - comboHitAt;
            ComboPulse = since >= 0f && since < 0.15f ? 1f + (0.15f - since) * 1.6f : 1f;
            int streak = me != null ? me.Streak : 0;
            JunkFilled = System.Math.Min(streak, BrickConfig.JunkEvery);
            int junkLeft = JunkLeft(streak);
            if (junkLeft != shownJunkLeft) { shownJunkLeft = junkLeft; JunkLeftText = "방해까지 " + junkLeft; }

            TierLineAlpha = tierUntil > now ? Mathf.Clamp01((tierUntil - now) * 3f) : 0f;
            TierLine = TierLineAlpha > 0f ? tierText : "";
            TierLineColor = tierColor;
            BoltAlpha = boltUntil > now ? Mathf.Clamp01((boltUntil - now) * 4f) : 0f;
            BoltVisible = BoltAlpha > 0f;
            PressAge = now - pressAt;

            BadgeVisible = Flash > 0f && flashIsChange;
            WarnVisible = live && me != null && IncomingTo(match, state.MyEntityId);
            WarnAlpha = WarnPulse(now);
            bool counting = frame.Kind == CountdownKind.Number;
            HintVisible = me != null && ShowHint(counting, live, me.Hits + me.Miss, me.Done, firstActionDeadline < 0f ? 0f : HintSeconds - (firstActionDeadline - now));

            BuildRanks(match, live);
            IsFirst = rankRows.Count > 0 && rankRows[0].Mine;
            RankText = MyRank > 0 ? MyRank + "등" : "";
        }

        public int MyRank { get; private set; }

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
                    if (!live && startState != null && startState.TotalCount.CurrentValue > 0)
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

        private void BuildRanks(BrickMatch match, bool live)
        {
            rankRows.Clear();
            MyRank = 0;
            BrickWallViewPlayers.Collect(state, rankPlayers);
            rankPlayers.Sort(CompareRank);
            long tick = TriGrabRenderTicksSafe();
            for (int i = 0; i < rankPlayers.Count; i++)
            {
                var p = rankPlayers[i];
                bool mine = p.EntityId == state.MyEntityId;
                if (mine) MyRank = i + 1;
                rankRows.Add(new RankRow(p.EntityId, NameOf(p.EntityId), p.Seat, i + 1, p.Remaining,
                    Progress(p.Idx, p.Queue.Count), p.Done, p.StunUntilTick > tick && !p.Done, mine));
            }
        }

        private long TriGrabRenderTicksSafe()
        {
            double local = TriGrabRenderTicks.Local(runner);
            return double.IsNaN(local) ? 0 : (long)System.Math.Floor(local);
        }

        /// <summary>순위: 남은 벽돌이 적은 쪽이 앞, 같으면 먼저 끝낸 쪽, 그래도 같으면 자리 번호 순.</summary>
        public static int CompareRank(BrickPlayer a, BrickPlayer b)
        {
            int c = a.Remaining.CompareTo(b.Remaining);
            if (c != 0) return c;
            long da = a.Done ? a.DoneTick : long.MaxValue, db = b.Done ? b.DoneTick : long.MaxValue;
            c = da.CompareTo(db);
            return c != 0 ? c : a.Seat.CompareTo(b.Seat);
        }

        public const string BreakText = "콤보 끊김";

        /// <summary>콤보 단계 이름. 3·5·10·15·20·30에서만 있고, 30을 넘으면 10마다 "멈추지 마!". 그 밖엔 null.</summary>
        public static string ComboTierName(int c)
        {
            switch (c)
            {
                case 3: return "좋아!";
                case 5: return "불붙었다!";
                case 10: return "멈출 수 없다!";
                case 15: return "벽 파괴자!";
                case 20: return "전설!";
                case 30: return "신화!";
            }
            return c > 30 && c % 10 == 0 ? "멈추지 마!" : null;
        }

        /// <summary>콤보 숫자 색 — 3·5·10·15·20·30 이상마다 단계 색. 3 미만은 옅은 흰색.</summary>
        public static Color TierColorOf(int c)
        {
            if (c >= 20) return new Color(0.702f, 0.549f, 1f);
            if (c >= 10) return new Color(1f, 0.478f, 0.659f);
            if (c >= 5) return new Color(1f, 0.702f, 0.278f);
            if (c >= 3) return new Color(1f, 0.878f, 0.541f);
            return new Color(0.937f, 0.918f, 1f);
        }

        /// <summary>"콤보 끊김"은 3 이상 이어 오다 틀릴 때만.</summary>
        public static bool ComboBroke(int comboBefore) => comboBefore >= 3;

        /// <summary>벽돌이 바닥에 온 뒤 0.5초 안에 맞혔나("⚡ 번개!").</summary>
        public static bool IsBolt(float now, float readyAt)
        {
            float d = now - readyAt;
            return d >= 0f && d < BoltSeconds;
        }

        /// <summary>방해 벽돌까지 남은 칸 = 5 − (연속 % 5).</summary>
        public static int JunkLeft(int streak) => BrickConfig.JunkEvery - (System.Math.Max(0, streak) % BrickConfig.JunkEvery);

        /// <summary>깬 수 / 전체.</summary>
        private static readonly string[] Numbers = BuildNumbers();
        private static string[] BuildNumbers() { var a = new string[200]; for (int i = 0; i < a.Length; i++) a[i] = i.ToString(); return a; }
        public static string Num(int n) => n >= 0 && n < Numbers.Length ? Numbers[n] : n.ToString();

        public static float Progress(int done, int total) => total <= 0 ? 0f : Mathf.Clamp01(done / (float)total);

        /// <summary>쓸기 안내: 카운트다운 중이거나, 출발 뒤 5초 안에 아직 한 번도 안 쓸었을 때.</summary>
        public static bool ShowHint(bool counting, bool live, int swipes, bool done, float secondsSinceStart)
            => !done && (counting || (live && swipes == 0 && secondsSinceStart < HintSeconds));

        public static float WarnPulse(float t) => 0.75f + 0.25f * Mathf.Sin(t * 20f);

        public static bool IncomingTo(BrickMatch match, string entityId)
        {
            if (match == null || string.IsNullOrEmpty(entityId)) return false;
            foreach (var inc in match.Incoming) if (inc.To == entityId) return true;
            return false;
        }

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

        /// <summary>눌린 판의 크기: 0.09초 동안 0.9에서 1로 돌아온다.</summary>
        public static float PressScale(float age) => age < 0.09f ? 0.9f + age / 0.09f * 0.1f : 1f;

        /// <summary>눌린 판 테두리: 0.22초 동안 맞음 초록·틀림 빨강. 아니면 null.</summary>
        public static Color? PressBorder(float age, bool ok)
            => age >= 0f && age < PressSeconds ? (ok ? new Color(0.239f, 0.863f, 0.518f) : new Color(1f, 0.42f, 0.42f)) : (Color?)null;

        /// <summary>기절 설명 카드 글: 읽은 말 「X」 → 보이는 색 ● Y. 함정 벽돌이 아니면 빈 글.</summary>
        public static string WhyCardText(BrickCell cell)
            => cell == null || cell.Junk || cell.Congruent
                ? ""
                : $"읽은 말 「{TriGrabPalette.ColorName(cell.Word)}」 → 보이는 색 ● {TriGrabPalette.ColorName(cell.Ink)}";

        /// <summary>왼쪽 띠(남은 벽돌·콤보 상자)가 판 넷 왼쪽 끝과 겹치지 않는 가로 여유. 음수면 겹침.</summary>
        public static float LeftColumnClearance(float panelWidth)
        {
            float brickX = panelWidth * 0.5f;
            float panelLeftEdge = brickX - PanelOffsetX * panelWidth - PanelHalfWidth;
            return panelLeftEdge - (LeftColumnLeft + LeftColumnReach);
        }

        /// <summary>순위표가 판 넷 오른쪽 끝과 겹치지 않는 가로 여유. 음수면 겹침.</summary>
        public static float RankClearance(float panelWidth)
        {
            float brickX = panelWidth * 0.5f;
            float panelRightEdge = brickX + PanelOffsetX * panelWidth + PanelHalfWidth;
            return (panelWidth - RankRight - RankWidth) - panelRightEdge;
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
            foreach (var p in players) lead = System.Math.Min(lead, p.Remaining);
            foreach (var p in players)
            {
                if (p.EntityId == state.MyEntityId) continue;
                bool leading = live && p.Remaining == lead;
                string text = null;
                if (tagCache.TryGetValue(p.EntityId, out var c) && c.Remaining == p.Remaining && c.Done == p.Done && c.Leading == leading)
                {
                    //  이름은 늦게 올 수 있어 같은 값이어도 이름이 바뀌었는지 본다.
                    string name = NameOf(p.EntityId);
                    if (c.Text.Contains(name)) text = c.Text;
                }
                if (text == null)
                {
                    text = TagText(NameOf(p.EntityId), p.Remaining, p.Done, leading);
                    tagCache[p.EntityId] = new TagCache { Remaining = p.Remaining, Done = p.Done, Leading = leading, Text = text };
                }
                tags.Add(new Tag(p.EntityId, text, TriGrabPalette.Seat(p.Seat)));
            }
        }

        private void BuildFlights(BrickMatch match, double local, float now)
        {
            flights.Clear();
            curFlights.Clear();
            foreach (var inc in match.Incoming)
            {
                curFlights.Add(new FlightKey(inc.From, inc.To, inc.LandTick));
                if (double.IsNaN(local)) continue;
                float k = Mathf.Clamp01((float)((local - (inc.LandTick - BrickConfig.JunkFlightTicks)) / BrickConfig.JunkFlightTicks));
                flights.Add(new Flight(inc.From, inc.To, inc.Emoji, k));
            }
            //  내게 오던 방해 벽돌이 사라졌다 = 도착.
            foreach (var key in prevFlights)
            {
                if (curFlights.Contains(key)) continue;
                if (key.To == state.MyEntityId) Say($"{NameOf(key.From)}의 방해 벽돌!", SeatColor(key.From), now);
            }
            (prevFlights, curFlights) = (curFlights, prevFlights);
        }

        private void ObserveEnd(BrickMatch match, float now)
        {
            if (match.EndTick >= 0 && lastEndTick < 0)
            {
                BrickPlayer first = null;
                foreach (var p in match.Players) if (p.Done && (first == null || p.DoneTick < first.DoneTick)) first = p;
                if (first != null)
                {
                    if (first.EntityId == state.MyEntityId) Say("다 허물었다! 1등!", SeatColor(first.EntityId), now);
                    else
                    {
                        int sec = Mathf.RoundToInt(BrickConfig.EndAfterFirstFinishTicks * BrickConfig.TickSeconds);
                        Say($"{NameOf(first.EntityId)} 다 허물었다! {sec}초 남음", SeatColor(first.EntityId), now);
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

        private PanelSpec[] RefreshPanels(BrickMatch match, BrickPlayer me)
        {
            var cell = NextRuleCell(match, me);
            if (cell == null || cell.Layout < 0 || cell.Layout >= match.Sequence.Layouts.Count) { panelKey = -1; return null; }
            var p = match.Sequence.Layouts[cell.Layout];
            bool junk = me.Current != null && me.Current.Junk;
            int key = (junk ? 256 : 0) | p[0] | (p[1] << 2) | (p[2] << 4) | (p[3] << 6);
            if (key != panelKey)
            {
                panelKey = key;
                FillPanels(panelBuffer, p, junk);
            }
            return panelBuffer;
        }

        public static string JunkName(int emoji) => JunkNames[((emoji % JunkNames.Length) + JunkNames.Length) % JunkNames.Length];

        /// <summary>판 글자를 정할 벽돌 — 내 줄에서 지금 칸부터 첫 일반 벽돌. 다 방해 벽돌이면 판 순서의 마지막 칸.</summary>
        public static BrickCell NextRuleCell(BrickMatch match, BrickPlayer me)
        {
            for (int i = me.Idx; i < me.Queue.Count; i++) if (!me.Queue[i].Junk) return me.Queue[i];
            var cells = match.Sequence.Cells;
            return cells.Count > 0 ? cells[cells.Count - 1] : null;
        }

        /// <summary>판 넷(0 왼위·1 왼아래·2 오른위·3 오른아래). 글자 = 판 i의 색 이름, 글씨 색 = 판 3-i의 색. 지금 칸이 방해 벽돌이면 "아무 데나".</summary>
        public static PanelSpec[] PanelsFor(BrickMatch match, BrickPlayer me)
        {
            var cell = NextRuleCell(match, me);
            if (cell == null || cell.Layout < 0 || cell.Layout >= match.Sequence.Layouts.Count) return null;
            var res = new PanelSpec[4];
            FillPanels(res, match.Sequence.Layouts[cell.Layout], me.Current != null && me.Current.Junk);
            return res;
        }

        private static void FillPanels(PanelSpec[] into, int[] p, bool junk)
        {
            for (int i = 0; i < 4; i++)
            {
                into[i] = junk
                    ? new PanelSpec(JunkText, JunkColor, true)
                    : new PanelSpec(TriGrabPalette.ColorName(p[i]), TriGrabPalette.Ink(p[3 - i]), false);
            }
        }

        public static readonly Color JunkColor = new Color(1f, 0.851f, 0.627f);

        /// <summary>기절 이유 줄. 읽은 말과 보이는 색이 달랐던 함정 벽돌일 때만, 아니면 빈 글.</summary>
        public static string WhyLine(BrickCell cell)
            => cell == null || cell.Junk || cell.Congruent
                ? ""
                : $"읽은 말 {TriGrabPalette.ColorName(cell.Word)} · 보이는 색 {TriGrabPalette.ColorName(cell.Ink)}";

        public static string TagText(string name, int remaining, bool done, bool leading)
            => (done ? "완주 " : leading ? "선두 " : "") + name + " " + remaining;

        /// <summary>화면 폭의 4%를 넘게 끌면 그 방향(화면 y는 아래가 +라 뒤집는다). 못 미치면 -1.</summary>
        public static int SwipeDir(Vector2 dragPanel, float width)
            => dragPanel.magnitude > width * SwipeThresholdOfWidth
                ? BrickWallSwipeInput.DirOf(new Vector2(dragPanel.x, -dragPanel.y))
                : -1;

        /// <summary>내 맨 아래 벽돌 중심(패널 좌표) 양옆의 판 넷 자리.</summary>
        public static Vector2[] PanelCenters(Vector2 brick, float width, float height)
        {
            var res = new Vector2[4];
            PanelCenters(brick, width, height, res);
            return res;
        }

        public static void PanelCenters(Vector2 brick, float width, float height, Vector2[] into)
        {
            float l = brick.x - PanelOffsetX * width, r = brick.x + PanelOffsetX * width;
            float top = brick.y + PanelOffsetTop * height, bottom = brick.y + PanelOffsetBottom * height;
            into[0] = new Vector2(l, top); into[1] = new Vector2(l, bottom);
            into[2] = new Vector2(r, top); into[3] = new Vector2(r, bottom);
        }

        /// <summary>짧게 눌러 뗀 자리가 판 안이면 그 판 번호, 아니면 -1. 판이 안 그려져 있으면(<paramref name="shown"/> false) 자리가 낡았으니 늘 -1.</summary>
        public static int PanelAt(IReadOnlyList<Vector2> centers, Vector2 point, bool shown = true)
        {
            if (!shown) return -1;
            for (int i = 0; i < centers.Count; i++)
            {
                if (Mathf.Abs(point.x - centers[i].x) < PanelHalfWidth && Mathf.Abs(point.y - centers[i].y) < PanelHalfHeight) return i;
            }
            return -1;
        }

        public static int KeyDir(Key key)
        {
            switch (key)
            {
                case Key.Q: case Key.Digit7: case Key.Numpad7: return 0;
                case Key.A: case Key.Digit1: case Key.Numpad1: return 1;
                case Key.E: case Key.Digit9: case Key.Numpad9: return 2;
                case Key.D: case Key.Digit3: case Key.Numpad3: return 3;
                default: return -1;
            }
        }

        public static readonly Key[] SwipeKeys =
        {
            Key.Q, Key.A, Key.E, Key.D, Key.Digit7, Key.Digit1, Key.Digit9, Key.Digit3,
            Key.Numpad7, Key.Numpad1, Key.Numpad9, Key.Numpad3,
        };

        /// <summary>이 프레임에 눌린 쓸기 키(에디터·PC). 없으면 -1.</summary>
        public int PollKeyboard()
        {
            var keyboard = Keyboard.current;
            return keyboard == null ? -1 : PickKey(key => keyboard[key].wasPressedThisFrame, KeyboardBlocked);
        }

        /// <summary>나가기 확인 창 같은 모달이 떠 있는 동안 true — 키보드 쓸기를 받지 않는다.</summary>
        public bool KeyboardBlocked { get; set; }

        public static int PickKey(System.Func<Key, bool> wasPressed, bool blocked)
        {
#if UNITY_EDITOR || UNITY_STANDALONE
            if (blocked) return -1;
            foreach (var key in SwipeKeys)
            {
                if (wasPressed(key)) return KeyDir(key);
            }
#endif
            return -1;
        }

        public void Dispose()
        {
            if (towers != null) towers.Fx -= OnFx;
        }
    }
}
