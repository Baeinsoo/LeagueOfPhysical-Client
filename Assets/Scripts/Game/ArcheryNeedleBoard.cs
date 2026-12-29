using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>한 사람의 바늘이 지금 화면에서 어떤 상태인가.</summary>
    public readonly struct ArcheryNeedleLine
    {
        /// <summary>바늘 끝에서 풍선까지(칸). 연출 중엔 소수.</summary>
        public readonly float Steps;
        /// <summary>숫자로 보이는 남은 칸.</summary>
        public readonly int Count;
        public readonly bool InShow;
        public readonly bool Hit;
        public readonly int Points;
        public readonly int Loss;
        /// <summary>이번 라운드에 한 칸도 안 깎였나.</summary>
        public readonly bool Safe;
        /// <summary>바늘이 닿아 터지기 직전인가.</summary>
        public readonly bool Touching;
        /// <summary>터진 뒤 지난 시간(초). 안 터졌으면 −1.</summary>
        public readonly float PopAge;

        public bool Popped => PopAge >= 0f;
        public bool Danger => Popped == false && Count <= ArcheryNeedleShow.DangerSteps;

        public ArcheryNeedleLine(float steps, bool inShow, bool hit, int points, int loss, bool safe, bool touching, float popAge)
        {
            Steps = steps; Count = Mathf.CeilToInt(steps - 0.01f); InShow = inShow; Hit = hit; Points = points; Loss = loss;
            Safe = safe; Touching = touching; PopAge = popAge;
        }
    }

    /// <summary>
    /// 물풍선 양궁 — 모두의 바늘이 화면에서 몇 칸인지 세고, 철컥·펑·풍덩이 일어나는 순간을 알린다.
    /// <para>칸을 깎는 값은 라운드 결과 사건에서 얻는다(점수 스냅샷은 따로 와서 연출보다 먼저 숫자가 줄어 버린다).
    /// 권위는 스냅샷(<see cref="ArcheryScore.Lost"/>)이라, 연출이 끝난 뒤에도 둘이 다르면 스냅샷을 따른다.</para>
    /// </summary>
    public sealed class ArcheryNeedleBoard
    {
        private const float ShowSeconds = 3.3f;
        private const float AdoptSeconds = 1f;
        /// <summary>판 중간에 들어와 본 적 없는 탈락자 — 이미 바다에 떠 있는 것으로 그린다.</summary>
        private const float LongAgo = 60f;

        private sealed class Entry
        {
            public int Lost;        // 이번 연출 전까지 깎인 칸
            public int Loss;        // 이번 연출에서 깎이는 칸
            public int Points;
            public bool Hit;
            public bool InRound;    // 이번 결과에 들어 있나
            public float PoppedAt = float.NaN;
            public bool Splashed;
            public float DiffersSince = float.NaN;
            public int Adopted;     // 결과 없이 스냅샷만 보고 먼저 깎아 둔 칸
        }

        private readonly ArcheryCourse course;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly ArcheryShootOffResultTracker tracker;
        private readonly PlayerPresenceStore presence;
        private readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
        private int seen;           // 지금까지 함께 있던 사수 수. 코스가 명단 수를 모를 때만 쓴다
        private int seenVersion;
        private int clunksHeard;
        private float openedAt = float.NegativeInfinity;
        private bool lastRound;
        private bool decidedTold;
        private float lastNow = float.NaN;
        private int closedAtJoin;   // 들어왔을 때 이미 끝나 있던 라운드 수. 그 결과들은 다시 안 온다
        private bool started;
        private readonly List<string> ids = new List<string>();

        /// <summary>철컥 한 번(몇 번째인지, 0부터). 한 사람이라도 깎인 박자에만 난다.</summary>
        public event System.Action<int> Clunked;
        public event System.Action<string> Popped;
        public event System.Action<string> Splashed;
        /// <summary>승부가 났다. 우승자가 하나로 안 갈리면 null(남은 사람이 없는지는 <see cref="Wipeout"/>).</summary>
        public event System.Action<string> Decided;

        public ArcheryNeedleBoard(ArcheryCourse course, GameFramework.World.EntityRegistry entityRegistry,
                                  ArcheryShootOffResultTracker tracker, PlayerPresenceStore presence)
        {
            this.presence = presence;
            this.course = course;
            this.entityRegistry = entityRegistry;
            this.tracker = tracker;
        }

        public float ShowTime => lastNow - openedAt;
        public bool Showing => ShowTime < ShowSeconds;

        /// <summary>마지막 결과까지 봤고 승부가 났다 — 카메라가 넓은 화면에 머문다.</summary>
        public bool IsDecided => decidedTold;

        /// <summary>승부가 난 뒤의 우승자. 아직이거나, 비겼거나, 아무도 안 남았으면 null.</summary>
        public string Champion { get; private set; }

        /// <summary>승부가 났는데 절벽 위에 아무도 없다.</summary>
        public bool Wipeout { get; private set; }

        /// <summary>승부가 난 뒤에 서는 과녁은 감춘다 — 서버가 판을 닫았다는 소식이 조금 늦게 와도 안 보이게.</summary>
        public bool HidesTarget(int round) => decidedTold && course != null && round >= course.ClosedTicks.Count;

        public int RosterCount => course != null && course.RosterCount > 0 ? course.RosterCount : Mathf.Max(1, seen);
        public int StartSteps => ArcheryNeedle.StartSteps(RosterCount);
        /// <summary>엔티티 id 순서로 늘 정렬돼 있다.</summary>
        public List<string> Ids => ids;

        /// <summary>그 프레임의 상태로 맞춘다. 한 프레임에 여러 번 불러도 한 번만 일한다.</summary>
        public void Refresh(float now)
        {
            if (now == lastNow)
            {
                return;
            }
            lastNow = now;
            //  사람 수를 알아야 처음 칸 수가 나온다 — 첫 상태가 올 때까지는 아무도 안 센다.
            if (course != null && course.RosterCount <= 0)
            {
                return;
            }
            if (started == false)
            {
                started = true;
                closedAtJoin = course != null ? course.ClosedTicks.Count : 0;
            }
            int shooters = 0;
            foreach (var entity in entityRegistry.All)
            {
                if (entity.Has<ArcheryScore>()) { shooters++; }
            }
            seen = Mathf.Max(seen, shooters);
            foreach (var entity in entityRegistry.All)
            {
                var score = entity.Get<ArcheryScore>();
                if (score != null)
                {
                    Seed(entity.Id, score.Lost, now);
                }
            }
            if (tracker.Version != seenVersion)
            {
                seenVersion = tracker.Version;
                Open(tracker.Current, tracker.OpenedAt);
            }
            Advance(now);
        }

        //  판 중간에 들어와 아직 새로 끝난 라운드가 없다 — 달라진 값은 올 결과가 없는 지난 일이라 곧장 따른다.
        private bool IsCatchingUp => closedAtJoin > 0 && seenVersion == 0 && course.ClosedTicks.Count == closedAtJoin;

        private void Seed(string id, int snapshotLost, float now)
        {
            if (entries.TryGetValue(id, out var e) == false)
            {
                e = new Entry { Lost = snapshotLost };
                if (ArcheryNeedle.IsOut(RosterCount, snapshotLost))
                {
                    e.PoppedAt = now - LongAgo;
                    e.Splashed = true;
                }
                Enlist(id, e);
                return;
            }
            if (Showing || e.Lost + e.Loss == snapshotLost)
            {
                e.DiffersSince = float.NaN;
                return;
            }
            if (float.IsNaN(e.DiffersSince))
            {
                e.DiffersSince = now;   // 결과 사건이 아직 오는 중일 수 있다 — 잠깐 기다린다
            }
            if (now - e.DiffersSince >= AdoptSeconds || IsCatchingUp)
            {
                e.Adopted = IsCatchingUp ? 0 : Mathf.Max(0, snapshotLost - e.Lost - e.Loss);
                e.Lost = snapshotLost;
                e.Loss = 0;
                e.DiffersSince = float.NaN;
                bool isOut = ArcheryNeedle.IsOut(RosterCount, snapshotLost);
                e.PoppedAt = isOut == false ? float.NaN : float.IsNaN(e.PoppedAt) ? now - LongAgo : e.PoppedAt;
                e.Splashed = isOut;
                if (decidedTold && IsOver() == false)
                {
                    decidedTold = false;   // 터진 줄 알았는데 아니었다 — 판은 계속된다
                    Wipeout = false;
                    Champion = null;
                }
            }
        }

        private void Enlist(string id, Entry e)
        {
            entries[id] = e;
            ids.Add(id);
            ids.Sort(string.CompareOrdinal);
        }

        private void Open(ArcheryRoundResultEvent result, float at)
        {
            openedAt = at;
            clunksHeard = 0;
            lastRound = course != null && result.roundIndex >= course.StepCount - 1;
            foreach (var e in entries.Values)
            {
                e.Lost += e.Loss;
                e.Loss = 0;
                e.InRound = false;
            }
            int best = ArcheryNeedle.BestOf(result.placements, RosterCount);
            foreach (var p in result.placements)
            {
                if (entries.TryGetValue(p.ShooterId, out var e) == false)
                {
                    Enlist(p.ShooterId, e = new Entry());
                }
                e.InRound = true;
                e.Hit = p.Hit;
                e.Points = p.Points;
                e.Loss = float.IsNaN(e.PoppedAt) ? ArcheryNeedle.LossOf(p.Points, best) : 0;
                //  스냅샷을 보고 이미 깎아 둔 칸이면 되돌려 놓고 연출로 다시 깎는다 — 두 번 깎지 않는다.
                int already = Mathf.Min(e.Adopted, e.Loss);
                e.Lost -= already;
                e.Adopted -= already;
            }
        }

        //  첫 결과 전에는 지난 시간이 무한대라, 안 닿는 바늘(무한대)과도 "지났다"가 돼 버린다.
        private static bool IsAfter(float t, float at) => float.IsInfinity(at) == false && t >= at;

        private int Before(Entry e) => ArcheryNeedle.StepsLeft(RosterCount, e.Lost);

        private void Advance(float now)
        {
            float t = now - openedAt;
            int clunks = ArcheryNeedleShow.ClunksDone(t);
            while (clunksHeard < clunks)
            {
                int index = clunksHeard++;
                foreach (var e in entries.Values)
                {
                    if (e.Loss > index && Before(e) > index)
                    {
                        Clunked?.Invoke(index);
                        break;
                    }
                }
            }
            foreach (var pair in entries)
            {
                var e = pair.Value;
                float popAt = ArcheryNeedleShow.PopAt(Before(e), e.Loss);
                if (float.IsNaN(e.PoppedAt) && IsAfter(t, popAt))
                {
                    e.PoppedAt = openedAt + popAt;
                    Popped?.Invoke(pair.Key);
                }
                if (e.Splashed == false && now - e.PoppedAt >= ArcheryNeedleShow.SplashAt)
                {
                    e.Splashed = true;
                    Splashed?.Invoke(pair.Key);
                }
            }
            if (decidedTold == false && seenVersion > 0 && t >= DecideAt() && IsOver())
            {
                decidedTold = true;
                Champion = FindChampion(out bool anyoneLeft);
                Wipeout = anyoneLeft == false;
                Decided?.Invoke(Champion);
            }
        }

        //  마지막 사람이 물에 빠진 다음, 아무도 안 빠졌으면 철컥이 다 끝난 다음.
        private float DecideAt()
        {
            float at = ArcheryNeedleShow.ClunkAt(ArcheryNeedleShow.MaxClunks - 1) + 0.4f;
            foreach (var e in entries.Values)
            {
                float pop = ArcheryNeedleShow.PopAt(Before(e), e.Loss);
                if (float.IsInfinity(pop) == false)
                {
                    at = Mathf.Max(at, pop + ArcheryNeedleShow.SplashAt + 0.15f);
                }
            }
            return at;
        }

        //  판 중간에 나간 사람은 남은 사람으로 세지 않는다.
        private bool IsPresent(string id) => entityRegistry.Get(id) != null;

        private bool IsOver()
        {
            int alive = 0;
            foreach (var pair in entries)
            {
                if (float.IsNaN(pair.Value.PoppedAt) && IsPresent(pair.Key)) { alive++; }
            }
            return lastRound || alive == 0 || (RosterCount > 1 && alive <= 1);
        }

        //  서버의 등수와 같은 순서(ArcheryStandings.Compare): 버틴 사람 중 남은 칸이 많고, 같으면 마지막 화살이 가까운 사람.
        //  끊긴 사람은 서버가 맨 뒤로 보내므로 우승자로 부르지 않는다.
        private string FindChampion(out bool anyoneLeft)
        {
            anyoneLeft = false;
            string best = null;
            int bestSteps = -1;
            float bestDistance = float.PositiveInfinity;
            bool tied = false;
            foreach (var pair in entries)
            {
                var e = pair.Value;
                if (float.IsNaN(e.PoppedAt) == false || IsPresent(pair.Key) == false)
                {
                    continue;
                }
                anyoneLeft = true;
                if (presence != null && presence.IsAway(pair.Key))
                {
                    continue;
                }
                int steps = ArcheryNeedle.StepsLeft(RosterCount, e.Lost + e.Loss);
                float distance = DistanceOf(pair.Key);
                if (steps > bestSteps || (steps == bestSteps && distance < bestDistance))
                {
                    best = pair.Key;
                    bestSteps = steps;
                    bestDistance = distance;
                    tied = false;
                }
                else if (steps == bestSteps && distance == bestDistance)
                {
                    tied = true;
                }
            }
            return tied ? null : best;
        }

        private float DistanceOf(string id)
        {
            foreach (var p in tracker.ByRank)
            {
                if (p.ShooterId == id)
                {
                    return p.Hit ? p.Distance : float.PositiveInfinity;
                }
            }
            return float.PositiveInfinity;
        }

        public bool TryGet(string id, out ArcheryNeedleLine line)
        {
            if (id == null || entries.TryGetValue(id, out var e) == false)
            {
                line = default;
                return false;
            }
            float t = ShowTime;
            int before = Before(e);
            bool popped = float.IsNaN(e.PoppedAt) == false;
            bool safe = Showing && e.InRound && e.Loss == 0;
            float steps = popped ? 0f : ArcheryNeedleShow.StepsAt(before, e.Loss, t);
            bool touching = popped == false && IsAfter(t, ArcheryNeedleShow.TouchAt(before, e.Loss));
            line = new ArcheryNeedleLine(steps, Showing && e.InRound, e.Hit, e.Points, e.Loss, safe, touching,
                                         popped ? Mathf.Max(0f, lastNow - e.PoppedAt) : -1f);
            return true;
        }

        /// <summary>지금 바늘이 닿아 터지기 직전인 사람. 둘 이상이면 카메라가 한쪽만 볼 수 없으니 거짓.</summary>
        public bool TryGetOnlyTouching(out string id)
        {
            id = null;
            foreach (var pair in entries)
            {
                if (TryGet(pair.Key, out var line) && line.Touching)
                {
                    if (id != null)
                    {
                        id = null;
                        return false;
                    }
                    id = pair.Key;
                }
            }
            return id != null;
        }

        public bool PoppedWithin(float seconds)
        {
            foreach (var e in entries.Values)
            {
                if (lastNow - e.PoppedAt < seconds)
                {
                    return true;
                }
            }
            return false;
        }

        public bool IsOut(string id) => TryGet(id, out var line) && line.Popped;

        /// <summary>몸이 움찔·부들부들하는 자세(위아래 m, 옆 기움 도).</summary>
        public ArcheryReactionPose PoseOf(string id)
        {
            if (TryGet(id, out var line) == false || line.Popped)
            {
                return ArcheryReactionPose.Zero;
            }
            if (id == Champion)
            {
                return ArcheryReaction.Jumping(lastNow);
            }
            float t = ShowTime;
            if (line.Touching)
            {
                return new ArcheryReactionPose(-0.08f, 2.5f * Mathf.Sin(lastNow * 70f));
            }
            float squat = Showing ? -0.12f * ArcheryNeedleShow.FlinchAt(line.Loss, t) : 0f;
            float tremble = line.Danger ? 0.9f * Mathf.Sin(lastNow * 46f) : 0f;
            if (squat == 0f && line.Safe && line.Points > 0 && t < 0.9f)
            {
                return ArcheryReaction.Jumping(t);
            }
            return new ArcheryReactionPose(squat, tremble);
        }

        public ArcheryReactionCue CueOf(string id)
        {
            if (TryGet(id, out var line) == false || line.Popped)
            {
                return ArcheryReactionCue.None;
            }
            if (id == Champion || (line.Safe && line.Points > 0 && ShowTime < 1.6f))
            {
                return ArcheryReactionCue.Cheer;
            }
            return Showing && line.Touching == false && line.Loss >= ArcheryNeedle.MaxLossPerArrow && ShowTime > 1.9f
                ? ArcheryReactionCue.Slump
                : ArcheryReactionCue.None;
        }

        /// <summary>눈이 휘둥그레질 때 — 바늘이 코앞이거나, 결과를 기다리며 위를 올려다볼 때, 물에 빠질 때.</summary>
        public bool IsScared(string id)
            => TryGet(id, out var line) && (line.Popped ? line.PopAge < 4f : line.Touching || line.Danger
               || (line.InShow && line.Safe == false && ShowTime > ArcheryNeedleShow.ScoreAt));

        /// <summary>고개를 들어 바늘을 보는 정도(0~1).</summary>
        public float LookUpOf(string id)
        {
            if (TryGet(id, out var line) == false || line.Popped || id == Champion)
            {
                return 0f;
            }
            if (Showing)
            {
                return Mathf.Clamp01((ShowTime - 0.55f) / 0.25f) * Mathf.Clamp01((ShowSeconds - ShowTime) / 0.4f);
            }
            //  한 발이면 터질 사람은 활을 안 들 때도 자꾸 올려다본다.
            return line.Danger ? Mathf.Clamp01(Mathf.Sin(lastNow * 1.3f) * 3f - 1.6f) : 0f;
        }
    }
}
