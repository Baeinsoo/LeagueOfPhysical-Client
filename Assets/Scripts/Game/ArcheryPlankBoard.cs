using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>한 사람의 발판이 지금 화면에서 어떤 상태인가.</summary>
    public readonly struct ArcheryPlankLine
    {
        /// <summary>남은 칸.</summary>
        public readonly int Count;
        /// <summary>이번 결과에 들어 있고 아직 그 결과를 보여 주는 중인가.</summary>
        public readonly bool InShow;
        public readonly bool Hit;
        public readonly int Points;
        /// <summary>이번 라운드에 잃는 칸(아직 안 벌어진 것까지).</summary>
        public readonly int Loss;
        /// <summary>그중 실제로 벌어지는 칸 — 남은 칸까지만.</summary>
        public readonly int Losing;
        /// <summary>벌어질 칸이 더 남았나.</summary>
        public readonly bool Pending;
        /// <summary>마지막으로 발판이 벌어진 뒤 지난 시간(초). 이번 결과에서 아직이면 무한대.</summary>
        public readonly float SinceStep;
        /// <summary>마지막 칸을 잃은 뒤 지난 시간(초). 아직 버티고 있으면 −1.</summary>
        public readonly float FallAge;

        public bool Fallen => FallAge >= 0f;
        /// <summary>한 발에 떨어질 수 있다.</summary>
        public readonly bool Danger;

        public ArcheryPlankLine(int count, bool inShow, bool hit, int points, int loss, float sinceStep, float fallAge, bool danger,
                                int losing, bool pending)
        {
            Count = count; InShow = inShow; Hit = hit; Points = points; Loss = loss; SinceStep = sinceStep; FallAge = fallAge; Danger = danger; Losing = losing; Pending = pending;
        }
    }

    /// <summary>
    /// 절벽 양궁 — 모두의 발판이 화면에서 몇 칸 남았는지 세고, 쭈욱·어라·풍덩이 일어나는 순간을 알린다.
    /// <para>칸을 깎는 값은 라운드 결과 사건에서 얻는다(점수 스냅샷은 따로 와서 연출보다 먼저 숫자가 줄어 버린다).
    /// 권위는 스냅샷(<see cref="ArcheryScore.Lost"/>)이라, 연출이 끝난 뒤에도 둘이 다르면 스냅샷을 따른다.</para>
    /// </summary>
    public sealed class ArcheryPlankBoard
    {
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
            public float FellAt = float.NaN;
            public bool Splashed;
            public float DiffersSince = float.NaN;
            public int Adopted;     // 결과 없이 스냅샷만 보고 먼저 깎아 둔 칸
        }

        private readonly ArcheryCourse course;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly ArcheryShootOffResultTracker tracker;
        private readonly PlayerPresenceStore presence;
        private readonly System.Func<bool> nextRoundIsOn;
        private readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
        private int seen;           // 지금까지 함께 있던 사수 수. 코스가 명단 수를 모를 때만 쓴다
        private int seenVersion;
        private int stepsHeard;
        private int tenPush;        // 이번 라운드에 누가 10점을 쏘아 모두가 더 잃는 칸
        private float openedAt = float.NegativeInfinity;
        private bool opened;        // 결과를 하나라도 받았나
        private bool lastRound;
        private bool decidedTold;
        private float lastNow = float.NaN;
        private int closedAtJoin;   // 들어왔을 때 이미 끝나 있던 라운드 수. 그 결과들은 다시 안 온다
        private bool started;
        private readonly List<string> ids = new List<string>();

        /// <summary>발판이 한 칸 벌어졌다(몇 번째인지, 0부터). 한 사람이라도 잃은 박자에만 난다.</summary>
        public event System.Action<int> Stepped;
        public event System.Action<string> Fell;
        public event System.Action<string> Splashed;
        /// <summary>승부가 났다. 우승자가 하나로 안 갈리면 null(남은 사람이 없는지는 <see cref="Wipeout"/>).</summary>
        public event System.Action<string> Decided;

        /// <param name="nextRoundIsOn">마지막 결과를 보여 줄 시간이 지나 다음 라운드로 넘어갔나.</param>
        public ArcheryPlankBoard(ArcheryCourse course, GameFramework.World.EntityRegistry entityRegistry,
                                  ArcheryShootOffResultTracker tracker, PlayerPresenceStore presence,
                                 System.Func<bool> nextRoundIsOn)
        {
            this.nextRoundIsOn = nextRoundIsOn;
            this.presence = presence;
            this.course = course;
            this.entityRegistry = entityRegistry;
            this.tracker = tracker;
        }

        public float ShowTime => lastNow - openedAt;
        public bool Showing => opened && ShowTime < Show.Length;

        /// <summary>이번 결과의 시간표. 서버가 다음 과녁을 세우는 때와 같은 값이다.</summary>
        public ArcheryResultShow Show { get; private set; }

        /// <summary>남의 화살을 다 보여 준 뒤 지난 시간(초). 그 전에는 음수.</summary>
        public float StageTime => ShowTime - Show.PushAt;

        /// <summary>남의 화살을 다 보고 발판 차례인가. 평범한 라운드에서는 과녁 앞에 머문 채다.</summary>
        public bool CountsSteps => Showing && StageTime >= 0f;

        /// <summary>카메라가 바다 쪽에서 모두를 보는 중인가 — 큰일이 난 라운드만.</summary>
        public bool OnStage => CountsSteps && Show.Full;

        /// <summary>누가 10점을 쏴서, 모두의 발판이 벌어지기 직전의 정적인가.</summary>
        public bool Hush => OnStage && Show.TenPush && ShowTime < Show.StepAt(0);

        /// <summary>마지막 결과까지 봤고 승부가 났다 — 카메라가 넓은 화면에 머문다.</summary>
        public bool IsDecided => decidedTold;

        /// <summary>승부가 난 뒤의 우승자. 아직이거나, 비겼거나, 아무도 안 남았으면 null.</summary>
        public string Champion { get; private set; }

        /// <summary>승부가 났는데 절벽 위에 아무도 없다.</summary>
        public bool Wipeout { get; private set; }

        /// <summary>승부가 난 뒤에 서는 과녁은 감춘다 — 서버가 판을 닫았다는 소식이 조금 늦게 와도 안 보이게.</summary>
        public bool HidesTarget(int round) => decidedTold && course != null && round >= course.ClosedTicks.Count;

        public int RosterCount => course != null && course.RosterCount > 0 ? course.RosterCount : Mathf.Max(1, seen);
        public int StartSteps => ArcherySteps.StartSteps(RosterCount);

        /// <summary>한 라운드에 잃을 수 있는 가장 많은 칸.</summary>
        private int MostLoss => ArcherySteps.MaxLossPerArrow + TenPushSteps;

        /// <summary>이 판에서 누가 10점을 쏘면 못 쏜 사람이 더 잃는 칸. 혼자 하는 판에는 없는 규칙이라 0이다.</summary>
        public int TenPushSteps => course != null && RosterCount > 1 ? course.TenPushSteps : 0;

        /// <summary>이 박자가 누군가의 10점 때문에 못 쏜 사람 모두가 함께 벌어지는 박자인가.</summary>
        public bool IsTenPush(int index) => index < tenPush;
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
            if (Showing && nextRoundIsOn() && Decides() == false)
            {
                Skip(now);
            }
            Advance(now);
        }

        //  결과가 늦게 닿았거나 화면이 멈췄다 돌아왔다. 다음 라운드를 쏘는 동안 연출이 화면을 가리면 안 되므로 다 본 것으로 친다.
        private void Skip(float now)
        {
            openedAt = now - LongAgo;
            stepsHeard = MostLoss;
            foreach (var e in entries.Values)
            {
                float fallAt = ArcheryPlankShow.FallAt(Before(e), e.Loss, Show);
                if (float.IsNaN(e.FellAt) && float.IsInfinity(fallAt) == false)
                {
                    e.FellAt = openedAt + fallAt;
                }
                e.Splashed |= float.IsNaN(e.FellAt) == false;
            }
        }

        //  이번 결과로 승부가 나는가. 그러면 다음 라운드가 없으니 끝까지 보여 준다.
        private bool Decides()
        {
            int alive = 0;
            foreach (var pair in entries)
            {
                var e = pair.Value;
                if (float.IsNaN(e.FellAt) && e.Loss < Before(e) && IsPresent(pair.Key)) { alive++; }
            }
            return lastRound || alive == 0 || (RosterCount > 1 && alive <= 1);
        }

        //  판 중간에 들어와 아직 새로 끝난 라운드가 없다 — 달라진 값은 올 결과가 없는 지난 일이라 곧장 따른다.
        private bool IsCatchingUp => closedAtJoin > 0 && seenVersion == 0 && course.ClosedTicks.Count == closedAtJoin;

        private void Seed(string id, int snapshotLost, float now)
        {
            if (entries.TryGetValue(id, out var e) == false)
            {
                e = new Entry { Lost = snapshotLost };
                if (ArcherySteps.IsOut(RosterCount, snapshotLost))
                {
                    e.FellAt = now - LongAgo;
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
                bool isOut = ArcherySteps.IsOut(RosterCount, snapshotLost);
                e.FellAt = isOut == false ? float.NaN : float.IsNaN(e.FellAt) ? now - LongAgo : e.FellAt;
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
            stepsHeard = 0;
            lastRound = course != null && result.roundIndex >= course.StepCount - 1;
            foreach (var e in entries.Values)
            {
                e.Lost += e.Loss;
                e.Loss = 0;
                e.InRound = false;
            }
            int best = ArcherySteps.BestOf(result.placements, RosterCount);
            tenPush = ArcherySteps.TenPushOf(result.placements, RosterCount, TenPushSteps);
            foreach (var p in result.placements)
            {
                if (entries.TryGetValue(p.ShooterId, out var e) == false)
                {
                    Enlist(p.ShooterId, e = new Entry());
                }
                e.InRound = true;
                e.Hit = p.Hit;
                e.Points = p.Points;
                e.Loss = float.IsNaN(e.FellAt) ? ArcherySteps.LossOf(p.Points, best, tenPush) : 0;
                //  스냅샷을 보고 이미 깎아 둔 칸이면 되돌려 놓고 연출로 다시 깎는다 — 두 번 깎지 않는다.
                int already = Mathf.Min(e.Adopted, e.Loss);
                e.Lost -= already;
                e.Adopted -= already;
            }
            int most = 0;
            bool someoneFalls = false;
            foreach (var e in entries.Values)
            {
                most = Mathf.Max(most, Mathf.Min(e.Loss, Before(e)));   // 서버도 남은 칸까지만 센다
                someoneFalls |= e.Loss > 0 && e.Loss >= Before(e);
            }
            Show = new ArcheryResultShow(result.placements.Count, most, someoneFalls, tenPush > 0,
                                         firstOrLast: lastRound || result.roundIndex == 0);
            opened = true;
        }

        //  첫 결과 전에는 지난 시간이 무한대라, 안 떨어지는 사람(무한대)과도 "지났다"가 돼 버린다.
        private static bool IsAfter(float t, float at) => float.IsInfinity(at) == false && t >= at;

        private int Before(Entry e) => ArcherySteps.StepsLeft(RosterCount, e.Lost);

        private void Advance(float now)
        {
            float t = now - openedAt;
            int steps = ArcheryPlankShow.StepsDone(t, Show, MostLoss);
            while (stepsHeard < steps)
            {
                int index = stepsHeard++;
                foreach (var e in entries.Values)
                {
                    if (e.Loss > index && Before(e) > index)
                    {
                        Stepped?.Invoke(index);
                        break;
                    }
                }
            }
            foreach (var pair in entries)
            {
                var e = pair.Value;
                float fallAt = ArcheryPlankShow.FallAt(Before(e), e.Loss, Show);
                if (float.IsNaN(e.FellAt) && IsAfter(t, fallAt))
                {
                    e.FellAt = openedAt + fallAt;
                    Fell?.Invoke(pair.Key);
                }
                if (e.Splashed == false && now - e.FellAt >= ArcheryPlankShow.SplashAt)
                {
                    e.Splashed = true;
                    Splashed?.Invoke(pair.Key);
                }
            }
            if (decidedTold == false && seenVersion > 0 && t >= Show.Length && IsOver())
            {
                decidedTold = true;
                Champion = FindChampion(out bool anyoneLeft);
                Wipeout = anyoneLeft == false;
                Decided?.Invoke(Champion);
            }
        }

        //  판 중간에 나간 사람은 남은 사람으로 세지 않는다.
        private bool IsPresent(string id) => entityRegistry.Get(id) != null;

        private bool IsOver()
        {
            int alive = 0;
            foreach (var pair in entries)
            {
                if (float.IsNaN(pair.Value.FellAt) && IsPresent(pair.Key)) { alive++; }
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
                if (float.IsNaN(e.FellAt) == false || IsPresent(pair.Key) == false)
                {
                    continue;
                }
                anyoneLeft = true;
                if (presence != null && presence.IsAway(pair.Key))
                {
                    continue;
                }
                int steps = ArcherySteps.StepsLeft(RosterCount, e.Lost + e.Loss);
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

        /// <summary>그 사람의 발판도 이번 <paramref name="index"/>번째(0부터) 벌어짐에 걸리나.</summary>
        public bool IsStepping(string id, int index) => TryGet(id, out var line) && line.InShow && line.Losing > index;

        public bool TryGet(string id, out ArcheryPlankLine line)
        {
            if (id == null || entries.TryGetValue(id, out var e) == false)
            {
                line = default;
                return false;
            }
            float t = ShowTime;
            bool fallen = float.IsNaN(e.FellAt) == false;
            int done = ArcheryPlankShow.StepsDone(t, Show, Mathf.Min(e.Loss, Before(e)));
            float sinceStep = done > 0 ? t - Show.StepAt(done - 1) : float.PositiveInfinity;
            int count = fallen ? 0 : Mathf.Max(0, Before(e) - done);
            line = new ArcheryPlankLine(count, Showing && e.InRound, e.Hit, e.Points,
                                        e.Loss, sinceStep, fallen ? Mathf.Max(0f, lastNow - e.FellAt) : -1f,
                                        danger: fallen == false && count <= MostLoss,
                                        losing: Mathf.Min(e.Loss, Before(e)), pending: Showing && done < Mathf.Min(e.Loss, Before(e)));
            return true;
        }

        public bool IsOut(string id) => TryGet(id, out var line) && line.Fallen;

        public bool AnyOut
        {
            get
            {
                foreach (var e in entries.Values)
                {
                    if (float.IsNaN(e.FellAt) == false) { return true; }
                }
                return false;
            }
        }

        /// <summary>막 떨어지는 사람이 있어 바다까지 보여 줘야 하는가.</summary>
        public bool ShowsSea
        {
            get
            {
                foreach (var e in entries.Values)
                {
                    //  한참 전에 빠진 사람까지 볼 필요는 없다 — 이번 결과에서 떨어진 사람만.
                    if (e.Loss > 0 && lastNow - e.FellAt > ArcheryPlankShow.DropAt - 0.25f) { return true; }
                }
                return false;
            }
        }
    }
}
