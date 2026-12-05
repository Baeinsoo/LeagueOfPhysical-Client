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

        private readonly BrickWallClientState state;
        private readonly GameFramework.Runner.IRunner runner;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly BrickWallSwipeInput swipeInput;
        private readonly BrickWallTowersView towers;
        private readonly BrickWallCameraRig rig;
        private readonly CameraController cameraController;
        private readonly List<BrickPlayer> players = new List<BrickPlayer>();
        private readonly List<Tag> tags = new List<Tag>();
        private readonly List<Flight> flights = new List<Flight>();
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

        public BrickWallHudViewModel(BrickWallClientState state, GameFramework.Runner.IRunner runner,
            GameFramework.World.EntityRegistry entityRegistry, BrickWallSwipeInput swipeInput,
            BrickWallTowersView towers, BrickWallCameraRig rig, CameraController cameraController)
        {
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
        public Camera Camera => cameraController != null ? cameraController.MainCamera : null;

        public bool TryMyBottomBrickScreen(out Vector2 cameraPixels)
        {
            cameraPixels = default;
            return rig != null && rig.TryMyBottomBrickScreen(out cameraPixels);
        }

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
                if (live && (!wasLive || cell.Layout != lastLayout)) flashUntil = now + FlashSeconds;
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

            BuildTags(match, live);
            BuildFlights(match, local, now);
            ObserveEnd(match, now);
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
#if UNITY_EDITOR || UNITY_STANDALONE
            var keyboard = Keyboard.current;
            if (keyboard == null) return -1;
            foreach (var key in SwipeKeys)
            {
                if (keyboard[key].wasPressedThisFrame) return KeyDir(key);
            }
#endif
            return -1;
        }

        public void Dispose() { }
    }
}
