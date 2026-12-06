using System;
using System.Collections.Generic;
using LOP.TriGrab.Brick;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 매 타격 빠르기 판정(시안 v7): 맨 아래 벽돌이 바닥에 온 뒤 얼마 만에 맞혔나로 ⚡번개(0.5초 안)·빠름(0.8초 안)·좋음.
    /// 판 배치가 바뀐 첫 벽돌은 새 판을 읽는 시간(0.4초)을 봐준다. 번개가 이어지면 "번개 연속", 빠를수록 망치 머리가 달아오른다(열기).
    /// 전부 그림·소리만 — 규칙·점수·기록과 무관하다.
    /// </summary>
    public static class BrickWallHitGrade
    {
        public const int None = 0, Good = 1, Quick = 2, Bolt = 3;
        public const float BoltSeconds = 0.5f, QuickSeconds = 0.8f, NewRuleGrace = 0.4f;

        private static readonly float[] HeatGain = { 0f, 0.06f, 0.14f, 0.28f };
        public const float HeatMax = 1.2f, HeatCoolPerSecond = 0.22f, HeatMissKeep = 0.3f;
        /// <summary>열기 빛 세기(시안 emissive 0.7). 남의 망치는 이만큼 더 약하게.</summary>
        public const float HeatGlow = 0.7f, OtherHeatGlow = 0.6f;
        /// <summary>번개 연속이 이만큼 되면 열기가 푸른빛으로 바뀐다.</summary>
        public const int BlueZap = 3;
        public static readonly Color HeatOrange = new Color(1f, 0.42f, 0.08f);
        public static readonly Color HeatBlue = new Color(0.2f, 0.55f, 1f);

        /// <summary>판정. 판 바뀐 첫 벽돌은 반응에서 0.4초를 뺀다.</summary>
        public static int Grade(float reactSeconds, bool firstAfterRuleChange)
        {
            //  소수 오차로 경계(딱 0.5초 = 틱 25개)가 한쪽으로 쏠리지 않게 아주 조금 여유를 둔다.
            float rg = reactSeconds - (firstAfterRuleChange ? NewRuleGrace : 0f) + 1e-4f;
            return rg < BoltSeconds ? Bolt : rg < QuickSeconds ? Quick : Good;
        }

        /// <summary>번개면 하나 늘고, 아니면(빠름·좋음·틀림 = 0) 처음으로.</summary>
        public static int NextZap(int zap, int grade) => grade == Bolt ? zap + 1 : 0;

        /// <summary>맞힐 때 열기가 오른다(좋음 .06 · 빠름 .14 · 번개 .28, 상한 1.2).</summary>
        public static float Heat(float heat, int grade) => Mathf.Min(HeatMax, heat + HeatGain[Mathf.Clamp(grade, 0, Bolt)]);

        /// <summary>틀리면 열기가 30%만 남는다.</summary>
        public static float HeatAfterMiss(float heat) => heat * HeatMissKeep;

        /// <summary>초당 0.22씩 식는다.</summary>
        public static float Cool(float heat, float dt) => Mathf.Max(0f, heat - dt * HeatCoolPerSecond);

        /// <summary>망치 머리에 더할 빛(시안 emissive). 번개 연속 3 이상이면 푸른빛, 아니면 주황.</summary>
        public static Color HeatColor(float heat, int zap, bool mine)
        {
            float hh = Mathf.Min(1f, Mathf.Max(0f, heat)) * HeatGlow * (mine ? 1f : OtherHeatGlow);
            var c = zap >= BlueZap ? HeatBlue : HeatOrange;
            return new Color(c.r * hh, c.g * hh, c.b * hh, 0f);
        }

        /// <summary>"번개 연속 xN!" 알림을 낼 수인가: 3, 5, 그 뒤로 5마다.</summary>
        public static bool AnnounceZap(int zap) => zap >= 3 && (zap == 3 || zap == 5 || zap % 5 == 0);

        /// <summary>연속 타격음 높이: 이어서 맞힐수록 반음의 반씩, 최대 6반음(콤보 12).</summary>
        public static float PitchRatio(int combo) => Mathf.Pow(2f, Mathf.Clamp(combo, 0, 12) * 0.5f / 12f);

        /// <summary>깨진 덩어리가 흩어지는 세기 — 빠를수록 세게(빠름 ×1.12, 번개 ×1.3).</summary>
        public static float BreakStrength(int grade) => grade == Bolt ? 1.3f : grade == Quick ? 1.12f : 1f;

        // ---------------------------------------------------------------- 판정 글자(소리 글자 바로 아래)

        public const string ZapAnnounceFormat = "번개 연속 x{0}!";

        /// <summary>판정 글자(번개는 앞에 번개 모양을 따로 그린다 — 글꼴에 ⚡가 없다).</summary>
        public static string Text(int grade) => grade == Bolt ? "번개!" : grade == Quick ? "빠름!" : grade == Good ? "좋음" : "";

        public static Color TextColor(int grade) => grade == Bolt ? Hex(0x9f, 0xe6, 0xff) : grade == Quick ? Hex(0x8d, 0xff, 0xb0) : Hex(0xe8, 0xe2, 0xff);

        /// <summary>글자 크기(시안 px): 좋음 17 · 빠름 21 · 번개 24.</summary>
        public static float FontProto(int grade) => grade == Bolt ? 24f : grade == Quick ? 21f : 17f;

        /// <summary>판정 글자 가운데(화면 비율): 시안은 얼굴판에서 옆 205 · 위 108 — 소리 글자(옆 200 · 위 150) 바로 아래.</summary>
        public static Vector2 TextCenter(Vector2 brickViewport, int side)
            => brickViewport + new Vector2(side * 205f / 1266f, 108f / 585f);

        public const float TextSeconds = 0.55f;

        // ---------------------------------------------------------------- 2D 번개 줄기(내 번개 — 친 자리에서 화면 바깥쪽으로)

        public const int StreakBranches = 4, StreakSteps = 5;
        public const float StreakSeconds = 0.2f;

        /// <summary>
        /// 줄기 하나의 점들(패널 좌표, 아래가 +y). <paramref name="unit"/>은 시안 1 px의 패널 크기.
        /// 다음 점까지의 선이 막힌 네모(얼굴판·판 넷)에 닿으면 그 앞에서 멈춘다 — 줄기가 그 위로 들어가지 않는다. 점 수를 돌려준다.
        /// </summary>
        public static int Streak(Vector2 hit, float outSign, int branch, float unit, Func<float> rand, Vector2[] into, IReadOnlyList<Rect> blocked)
        {
            float ang = (branch - 1.5f) * 0.55f + (rand() - 0.5f) * 0.3f;
            var cur = hit;
            into[0] = cur;
            int n = 1;
            for (int j = 0; j < StreakSteps && n < into.Length; j++)
            {
                var next = cur + new Vector2(outSign * Mathf.Cos(ang) * (16f + rand() * 10f),
                    Mathf.Sin(ang) * (16f + rand() * 10f) + (rand() - 0.5f) * 14f) * unit;
                if (blocked != null)
                {
                    bool hitRect = false;
                    for (int r = 0; r < blocked.Count && !hitRect; r++) hitRect = SegmentHitsRect(cur, next, blocked[r]);
                    if (hitRect) break;
                }
                into[n++] = next;
                cur = next;
            }
            return n;
        }

        /// <summary>선분이 네모에 닿거나 안에 있나(리앙-바스키 자르기).</summary>
        public static bool SegmentHitsRect(Vector2 a, Vector2 b, Rect r)
        {
            float t0 = 0f, t1 = 1f;
            var d = b - a;
            return Clip(-d.x, a.x - r.xMin, ref t0, ref t1) && Clip(d.x, r.xMax - a.x, ref t0, ref t1)
                && Clip(-d.y, a.y - r.yMin, ref t0, ref t1) && Clip(d.y, r.yMax - a.y, ref t0, ref t1);
        }

        private static bool Clip(float p, float q, ref float t0, ref float t1)
        {
            if (Mathf.Approximately(p, 0f)) return q >= 0f;
            float t = q / p;
            if (p < 0f)
            {
                if (t > t1) return false;
                if (t > t0) t0 = t;
            }
            else
            {
                if (t < t0) return false;
                if (t < t1) t1 = t;
            }
            return true;
        }

        private static Color Hex(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);
    }

    /// <summary>
    /// 선수마다 판정·번개 연속·열기를 기억한다. 쓸기마다 <see cref="OnSwing"/>, 매 프레임 <see cref="Cool"/>.
    /// 반응 시간 = 지금 맨 아래 벽돌이 바닥에 온 틱(앞 벽돌을 깬 틱, 틀렸으면 기절이 풀린 틱, 첫 벽돌은 판 여는 틱)부터 쓸기 틱까지.
    /// 내 선수는 예측 틱, 남은 서버가 확인한 쓸기 틱이라 남의 판정은 그림에만 쓴다.
    /// </summary>
    public sealed class BrickGradeTracker
    {
        public sealed class Entry
        {
            public long ReadyTick = -1;
            public int LastLayout = -1;
            public int Grade;
            public int Zap;
            public float Heat;
            /// <summary>최근 깬 맞힘과 아직 서버가 확인하지 않은 틀림(되감기면 되돌린다). 오래된 것부터 버린다.</summary>
            public readonly List<Undo> History = new List<Undo>(HistoryMax);
        }

        /// <summary>깬 맞힘이나 틀림 하나가 바꾼 것 — 그 뒤 순번과 그 전 값.</summary>
        public struct Undo
        {
            public int IdxAfter;
            public long ReadyTick;
            public int LastLayout, Zap;
            public float HeatGain;
            /// <summary>틀림 기록. 틀림은 순번을 안 바꾸므로 IdxAfter = 그 벽돌 순번.</summary>
            public bool Miss;
            public float HeatBefore;
            public long SwingTick;
            /// <summary>그 틀림이 건 기절 끝 틱. 서버 기절이 여기 못 미치면 서버는 그 틀림을 받지 않은 것.</summary>
            public long StunUntilTick;
        }

        public const int HistoryMax = 16;

        private readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();

        /// <summary>
        /// 쓸기 하나. <paramref name="cellLayout"/>·<paramref name="cellIdx"/>는 쓸기 전 맨 아래 벽돌의 판 배치·순번.
        /// 벽돌을 맞혀 깼으면 판정(1~3), 아니면 0을 돌려준다.
        /// </summary>
        /// <param name="maxGrade">판정 상한 — 스냅 하나에 실려 온 둘째 깨짐부터는 반응 시간을 모르므로 좋음으로 묶는다.</param>
        public int OnSwing(string entityId, bool ok, bool broke, bool junk, int cellLayout, int cellIdx, long swingTick, long stunUntilTick, long openTick,
            int maxGrade = BrickWallHitGrade.Bolt)
        {
            if (!entries.TryGetValue(entityId, out var e))
            {
                e = new Entry();
                entries[entityId] = e;
            }
            if (junk)
            {
                //  방해 상자(낡은 서버만 보낸다)는 판정 없음 — 부서지면 다음 벽돌이 바닥에 온다.
                if (broke) e.ReadyTick = swingTick;
                e.Grade = BrickWallHitGrade.None;
                return e.Grade;
            }
            //  "판 바뀐 첫 벽돌"은 마지막으로 깬 벽돌의 판과 비교한다 — 틀려도 깰 때까지 유예가 남는다.
            bool newRule = e.LastLayout >= 0 && cellLayout != e.LastLayout && cellIdx > 0;
            if (!ok)
            {
                //  예측 틀림은 서버가 버릴 수 있다 — 되돌릴 값을 남긴다(RewindMiss).
                Push(e, new Undo
                {
                    Miss = true, IdxAfter = cellIdx, ReadyTick = e.ReadyTick, LastLayout = e.LastLayout, Zap = e.Zap,
                    HeatBefore = e.Heat, SwingTick = swingTick, StunUntilTick = stunUntilTick,
                });
                e.Grade = BrickWallHitGrade.None;
                e.Zap = 0;
                e.Heat = BrickWallHitGrade.HeatAfterMiss(e.Heat);
                e.ReadyTick = stunUntilTick;
                return e.Grade;
            }
            //  깨지지 않은 맞힘(같은 틱 재생 등)은 아무것도 바꾸지 않는다.
            if (!broke)
            {
                e.Grade = BrickWallHitGrade.None;
                return e.Grade;
            }
            long ready = e.ReadyTick;
            bool openKnown = openTick >= 0 && openTick < long.MaxValue;
            if (openKnown && ready < openTick) ready = openTick;
            //  언제 바닥에 왔는지 모르면(늦게 들어와 처음 본 쓸기) 그냥 좋음.
            //  바닥에 오기 전(기절 끝 틱 전)에 깼다면 거절돼 되감긴 틀림이 기록에 남은 것 — 번개로 치지 않는다.
            e.Grade = ready < 0 || swingTick < ready ? BrickWallHitGrade.Good
                : BrickWallHitGrade.Grade(Mathf.Max(0, swingTick - ready) * BrickConfig.TickSeconds, newRule);
            e.Grade = Mathf.Min(e.Grade, maxGrade);
            float before = e.Heat;
            Push(e, new Undo { IdxAfter = cellIdx + 1, ReadyTick = e.ReadyTick, LastLayout = e.LastLayout, Zap = e.Zap });
            e.Zap = BrickWallHitGrade.NextZap(e.Zap, e.Grade);
            e.Heat = BrickWallHitGrade.Heat(e.Heat, e.Grade);
            var last = e.History[e.History.Count - 1];
            last.HeatGain = e.Heat - before;
            e.History[e.History.Count - 1] = last;
            e.ReadyTick = swingTick;
            e.LastLayout = cellLayout;
            return e.Grade;
        }

        /// <summary>
        /// 예측이 되감겨(서버가 내 쓸기를 받지 않음) 맨 아래 순번이 <paramref name="idx"/>로 돌아갔다 —
        /// 그 뒤에 깬 맞힘들의 바닥 틱·번개 연속·열기 증가를 되돌린다. 이미 날아간 조각·알림은 그림이라 둔다.
        /// </summary>
        public void Rewind(string entityId, int idx)
        {
            var e = Of(entityId);
            if (e == null) return;
            while (e.History.Count > 0 && e.History[e.History.Count - 1].IdxAfter > idx)
            {
                var u = e.History[e.History.Count - 1];
                e.History.RemoveAt(e.History.Count - 1);
                Restore(e, u);
            }
        }

        /// <summary>
        /// 내 예측 틀림을 서버 사실과 맞춘다. 서버가 그 쓸기 틱을 지났는데(<paramref name="serverSeenTick"/> — 서버가 본 내 입력 틱)
        /// 기절이 그 틀림의 기절 끝에 못 미치면 서버는 그 틀림을 받지 않은 것(늦게 닿아 버렸거나 서버에선 기절 중이었다) —
        /// 번개 연속·열기·바닥 틱을 되돌린다. 받았으면 기록만 지운다. 아직 그 틱 전이면 기다린다.
        /// 서버 기절 끝은 틀릴 때만 (쓸기 틱 + 기절 길이)로 늘어나고 줄지 않으므로 "못 미침 = 안 받음"이다.
        /// 한꺼번에 둘 이상 가려질 땐 서버 기절 끝은 가장 나중 틀림의 것이라, 앞 틀림은 자기 끝과 정확히 같을 때만 받은 것으로 본다.
        /// </summary>
        public void RewindMiss(string entityId, long serverSeenTick, long serverStunUntilTick)
        {
            var e = Of(entityId);
            if (e == null) return;
            for (int i = 0; i < e.History.Count; i++)
            {
                var u = e.History[i];
                if (!u.Miss || serverSeenTick < u.SwingTick) continue;
                bool lastDecided = true;
                for (int j = i + 1; j < e.History.Count; j++)
                {
                    if (e.History[j].Miss && serverSeenTick >= e.History[j].SwingTick) { lastDecided = false; break; }
                }
                bool accepted = lastDecided ? serverStunUntilTick >= u.StunUntilTick : serverStunUntilTick == u.StunUntilTick;
                e.History.RemoveAt(i);
                if (!accepted)
                {
                    if (i == e.History.Count) Restore(e, u);
                    else SpliceOutMiss(e, u, i);
                }
                i--;
            }
        }

        //  틀림 u가 거절됐는데 그 뒤에 기록(맞힘·다른 틀림)이 쌓여 있다 — 그 뒤 값들을 u가 없었던 것처럼 이어 붙인다.
        //  기록 [i..]가 u 뒤 것이다. 그 맞힘이 되감길 때 틀림 전 값으로 돌아가도록 되돌림 값도 함께 고친다.
        private static void SpliceOutMiss(Entry e, Undo u, int i)
        {
            //  열기: 틀림 전 값에서 뒤 기록을 다시 쌓아 본다(틀림이 있던 때와 없던 때의 차를 지금 값에 더한다 — 그 뒤 식은 만큼은 그대로).
            float withMiss = BrickWallHitGrade.HeatAfterMiss(u.HeatBefore);
            float without = u.HeatBefore;
            for (int j = i; j < e.History.Count; j++)
            {
                var n = e.History[j];
                if (n.Miss)
                {
                    withMiss = BrickWallHitGrade.HeatAfterMiss(withMiss);
                    n.HeatBefore = without;
                    without = BrickWallHitGrade.HeatAfterMiss(without);
                    e.History[j] = n;
                }
                else
                {
                    withMiss = Mathf.Min(BrickWallHitGrade.HeatMax, withMiss + n.HeatGain);
                    float next = Mathf.Min(BrickWallHitGrade.HeatMax, without + n.HeatGain);
                    n.HeatGain = next - without;   //  상한에 걸리는 양이 달라지니 이 맞힘이 되감길 때 빼는 양도 맞춘다
                    without = next;
                    e.History[j] = n;
                }
            }
            e.Heat = Mathf.Clamp(e.Heat + without - withMiss, 0f, BrickWallHitGrade.HeatMax);

            //  번개 연속: 틀림 바로 뒤의 맞힘 묶음(다음 틀림 앞까지)이 번개로만 이어졌다면 틀림 전 값 위에 이어 붙인다.
            int end = i;
            while (end < e.History.Count && !e.History[end].Miss) end++;
            int run = end - i;
            int zapAfterRun = end < e.History.Count ? e.History[end].Zap : e.Zap;
            bool unbroken = zapAfterRun == run;
            for (int j = i; j < end; j++)
            {
                var n = e.History[j];
                n.Zap = unbroken || j == i ? u.Zap + (unbroken ? j - i : 0) : n.Zap;
                e.History[j] = n;
            }
            if (unbroken)
            {
                if (end < e.History.Count)
                {
                    var m = e.History[end];
                    m.Zap += u.Zap;
                    e.History[end] = m;
                }
                else e.Zap += u.Zap;
            }
            var first = e.History[i];
            first.ReadyTick = u.ReadyTick;
            e.History[i] = first;
        }

        private static void Push(Entry e, Undo u)
        {
            if (e.History.Count >= HistoryMax) e.History.RemoveAt(0);
            e.History.Add(u);
        }

        private static void Restore(Entry e, Undo u)
        {
            e.ReadyTick = u.ReadyTick;
            e.LastLayout = u.LastLayout;
            e.Zap = u.Zap;
            //  틀림은 ×0.3이라 그때 잃은 양을 돌려준다(그 뒤 식은 만큼은 그대로 둔다).
            e.Heat = u.Miss ? Mathf.Min(BrickWallHitGrade.HeatMax, e.Heat + MissLoss(u)) : Mathf.Max(0f, e.Heat - u.HeatGain);
        }

        private static float MissLoss(Undo u) => u.HeatBefore - BrickWallHitGrade.HeatAfterMiss(u.HeatBefore);

        public void Cool(float dt)
        {
            if (dt <= 0f) return;
            foreach (var e in entries.Values) e.Heat = BrickWallHitGrade.Cool(e.Heat, dt);
        }

        public Entry Of(string entityId) => entityId != null && entries.TryGetValue(entityId, out var e) ? e : null;
        public float HeatOf(string entityId) => Of(entityId)?.Heat ?? 0f;
        public int ZapOf(string entityId) => Of(entityId)?.Zap ?? 0;
        public void Forget(string entityId) => entries.Remove(entityId);
    }

    /// <summary>
    /// 깨진 조각이 '남은 벽돌' 숫자로 날아가 닿을 때 숫자가 준다(시안 v7 collectChip). 숫자는 표시만 늦게 준다 —
    /// 날아가는 조각이 n개면 표시 = 실제 남은 + n, 0.36초 뒤 닿으면 실제와 같아진다. 동시에 30개까지(넘치면 가장 오래된 것이 바로 닿는다).
    /// </summary>
    public sealed class BrickChipCounter
    {
        public const int Max = 30;
        public const float FlightSeconds = 0.36f, BumpSeconds = 0.18f;
        public const float ChipWidth = 28f, ChipHeight = 20f;

        public struct Chip
        {
            public float Start;
            /// <summary>출발 쪽(화면 -1 왼쪽 / +1 오른쪽) — 망치 반대편, 조각이 튀는 쪽.</summary>
            public int Side;
            public Color Color;
            public float Rot;
        }

        private readonly List<Chip> chips = new List<Chip>(Max);
        private float landedAt = -100f;

        public IReadOnlyList<Chip> Chips => chips;
        public int InFlight => chips.Count;

        public void Launch(float start, int side, Color color, float rot)
        {
            if (chips.Count >= Max) chips.RemoveAt(0);
            chips.Add(new Chip { Start = start, Side = side, Color = color, Rot = rot });
        }

        /// <summary>닿은 조각을 거둔다. 이번에 닿은 수를 돌려준다(톡 소리·숫자 튐).</summary>
        public int Step(float now)
        {
            int landed = 0;
            for (int i = chips.Count - 1; i >= 0; i--)
            {
                if (now - chips[i].Start < FlightSeconds) continue;
                chips.RemoveAt(i);
                landed++;
            }
            if (landed > 0) landedAt = now;
            return landed;
        }

        public void Clear() => chips.Clear();

        /// <summary>가장 늦게 출발한 조각부터 <paramref name="n"/>개를 거둔다(되감긴 맞힘의 몫).</summary>
        public void DropNewest(int n)
        {
            for (; n > 0 && chips.Count > 0; n--) chips.RemoveAt(chips.Count - 1);
        }

        /// <summary>표시할 남은 수(실제를 모르면 그대로).</summary>
        public int Shown(int realRemaining) => realRemaining < 0 ? realRemaining : realRemaining + chips.Count;

        /// <summary>조각이 닿은 직후 0.18초 동안 숫자가 커졌다 돌아온다.</summary>
        public float Bump(float now)
        {
            float since = now - landedAt;
            return since >= 0f && since < BumpSeconds ? 1f + (BumpSeconds - since) * 1.9f : 1f;
        }

        /// <summary>날아간 몫(0~1, 아직 출발 전이면 음수).</summary>
        public static float Progress(Chip c, float now) => (now - c.Start) / FlightSeconds;

        /// <summary>출발 자리(패널 좌표): 얼굴판 가운데에서 옆 165 · 위 30(시안 px — 화면 크기에 맞춰 늘린다).</summary>
        public static Vector2 StartOf(Vector2 brick, int side, float width, float height)
            => brick + new Vector2(side * 165f / 1266f * width, -30f / 585f * height);

        /// <summary>날아가는 길(시안 bez): 먼저 위로 솟았다가 숫자 쪽으로. <paramref name="lift"/>는 위로 솟는 높이.</summary>
        public static Vector2 Path(Vector2 start, Vector2 target, float lift, float k)
        {
            float e = k * k, u = 1f - e;
            return new Vector2(u * u * start.x + 2f * u * e * start.x + e * e * target.x,
                u * u * start.y + 2f * u * e * (start.y - lift) + e * e * target.y);
        }

        /// <summary>솟는 높이(패널 px) = 시안 230 px.</summary>
        public static float Lift(float height) => 230f / 585f * height;
    }
}
