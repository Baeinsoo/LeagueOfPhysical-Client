using System;
using System.Collections.Generic;
using GameFramework;
using MessagePipe;
using UnityEngine;

namespace LOP.UI
{
    /// <summary>
    /// 투석기 사냥 HUD — 라운드 소개(내 자리), "준비!", 남은 시간, 라운드 결과판, "OO +3" 팝업, 사격 금지.
    /// 무리·라운드 시각은 <see cref="ArcheryCatapultSchedule"/>이, 점수는 스냅샷이, 누가 맞혔는지는 적중 사건이 준다.
    /// View가 매 프레임 <see cref="Tick"/>을 부르고 값을 읽어 간다(한 발 승부 HUD와 같은 꼴).
    /// </summary>
    public sealed class ArcheryCatapultHudViewModel : IDisposable
    {
        public readonly struct Row
        {
            public readonly string Name;
            public readonly int Total;
            public readonly int Gain;
            public readonly Color Color;
            public Row(string name, int total, int gain, Color color) { Name = name; Total = total; Gain = gain; Color = color; }
        }

        private readonly GameFramework.Runner.IRunner runner;
        private readonly ArcheryWorld world;
        private readonly ArcheryCourse course;
        private readonly ArcheryConfig config;
        private readonly IGameDataStore gameDataStore;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly CameraController cameraController;
        private readonly LOP.MasterData.LOPMasterData md;
        private readonly IDisposable subscription;
        private readonly ArcheryShouts shouts;
        private readonly List<int> scores = new List<int>();
        private ArcheryStanding shownStanding;
        private int shownPlayers = -1;
        private readonly ArcheryConsumed consumed;
        private float callUntil = -1f, goldenBannerUntil = -1f, now;
        private bool goldenSeen;

        private readonly List<string> roster = new List<string>();
        private readonly List<Row> rows = new List<Row>();
        private readonly List<ArcheryTarget> scratch = new List<ArcheryTarget>();
        private readonly Queue<(Vector3 world, Color color, string text, ArcheryCatapultPopupStyle style)> popups
            = new Queue<(Vector3, Color, string, ArcheryCatapultPopupStyle)>();
        private readonly Dictionary<string, int> roundStartScore = new Dictionary<string, int>();
        private int baselineRound = -1;

        //  내 사격 금지 — 서버가 적중 사건에 실어 보낸 끝 틱과 그 길이(막대 비율의 분모).
        private long myStunUntilTick;
        private long myStunTicks;

        public string RoundLabel { get; private set; } = string.Empty;
        public float TimeLeft01 { get; private set; }
        public bool CueVisible { get; private set; }
        public bool IntroVisible { get; private set; }
        public string IntroTitle { get; private set; } = string.Empty;
        public string IntroDetail { get; private set; } = string.Empty;
        public bool ResultVisible { get; private set; }
        public IReadOnlyList<Row> ResultRows => rows;
        public bool StunVisible { get; private set; }
        public float StunLeft01 { get; private set; }
        /// <summary>내 화살이 맞은 횟수 — 화면이 이 수가 바뀔 때 조준점에 "맞았다" 표시를 한 번 튕긴다.</summary>
        public int MyHitCount { get; private set; }
        public bool MyLastHitWasTrap { get; private set; }
        /// <summary>내 등수 한 줄. 혼자인 판이면 빈 글.</summary>
        public string RankLabel { get; private set; } = string.Empty;
        public int Rank { get; private set; }
        /// <summary>황금 타임 동안 참 — 위 막대를 금색으로 바꾼다.</summary>
        public bool Golden { get; private set; }
        /// <summary>황금 타임이 시작하고 잠깐 — 큰 글을 띄운다.</summary>
        public bool GoldenBannerVisible { get; private set; }
        /// <summary>연속 명중 해설 한 줄. 없으면 빈 글.</summary>
        public string StreakCall { get; private set; } = string.Empty;
        public Camera Camera => cameraController != null ? cameraController.MainCamera : null;

        public ArcheryCatapultHudViewModel(GameFramework.Runner.IRunner runner, ArcheryWorld world, ArcheryCourse course,
                                           ArcheryConfig config, IGameDataStore gameDataStore,
                                           GameFramework.World.EntityRegistry entityRegistry,
                                           CameraController cameraController,
                                           LOP.MasterData.LOPMasterData md,
                                           ISubscriber<WorldEventBatchToC> batchSubscriber,
                                           ArcheryShouts shouts, ArcheryConsumed consumed)
        {
            this.runner = runner;
            this.world = world;
            this.course = course;
            this.config = config;
            this.gameDataStore = gameDataStore;
            this.entityRegistry = entityRegistry;
            this.cameraController = cameraController;
            this.md = md;
            this.shouts = shouts;
            this.consumed = consumed;
            subscription = batchSubscriber.Subscribe(OnWorldEventBatch);
            shouts.Said += OnSaid;
        }

        private void OnSaid(Vector3 at, string text)
            => popups.Enqueue((at, Color.white, text, ArcheryCatapultPopupStyle.Shout));

        public void Tick(float now)
        {
            this.now = now;
            if (runner?.tickUpdater == null || runner.tickUpdater.interval <= 0d)
            {
                IntroVisible = ResultVisible = CueVisible = StunVisible = false;
                return;
            }
            double interval = runner.tickUpdater.interval;
            //  화면에 그리는 시각 — ArcheryTargetView와 같은 식이다.
            long tick = (long)Math.Floor((runner.tickUpdater.elapsedTime - interval) / interval);
            long start = world.GameplayStartTick;
            var s = config.Catapult;
            FillRoster();

            var phase = ArcheryCatapultSchedule.PhaseAt(s, tick, start, out int round);
            int shown = Mathf.Max(round, 0);
            RoundLabel = ArcheryCatapultHudText.RoundLabel(shown, s.RoundCount);

            if (phase == ArcheryCatapultPhase.Intro && baselineRound != round)
            {
                RememberRoundStart(round);
            }

            IntroVisible = phase == ArcheryCatapultPhase.Intro;
            if (IntroVisible)
            {
                IntroTitle = "라운드 " + (round + 1);
                IntroDetail = ArcheryCatapultHudText.SeatText(MySlot(tick, start));
            }

            if (phase == ArcheryCatapultPhase.Hunt)
            {
                long huntEnd = ArcheryCatapultSchedule.HuntEndTick(s, shown, start);
                TimeLeft01 = Mathf.Clamp01((huntEnd - tick) / (float)s.HuntTicks);
            }
            else
            {
                TimeLeft01 = phase == ArcheryCatapultPhase.Intro ? 1f : 0f;
            }

            UpdateRank();
            if (now >= callUntil) { StreakCall = string.Empty; }

            int volley = ArcheryCatapultSchedule.VolleyIndexAt(s, tick, start);
            Golden = phase == ArcheryCatapultPhase.Hunt && ArcheryCatapultSchedule.IsGoldenAt(s, tick, start);
            if (Golden && goldenSeen == false)
            {
                goldenSeen = true;
                goldenBannerUntil = now + GoldenBannerSeconds;
            }
            GoldenBannerVisible = Golden && now < goldenBannerUntil;
            CueVisible = phase == ArcheryCatapultPhase.Hunt && volley >= 0 && volley < s.VolleyCount
                      && tick < ArcheryCatapultSchedule.LaunchTick(s, volley, start);

            ResultVisible = phase == ArcheryCatapultPhase.Result || phase == ArcheryCatapultPhase.Over;
            if (ResultVisible)
            {
                BuildRows();
            }

            //  사격 금지는 "이 틱까지(포함)" — 막대는 사건이 알려 준 길이에 대한 남은 비율이다.
            StunVisible = myStunTicks > 0 && tick <= myStunUntilTick;
            StunLeft01 = StunVisible ? Mathf.Clamp01((myStunUntilTick - tick) / (float)myStunTicks) : 0f;
        }

        public bool TryTakePopup(out Vector3 worldPosition, out Color color, out string text, out ArcheryCatapultPopupStyle style)
        {
            if (popups.Count == 0)
            {
                worldPosition = default; color = default; text = null; style = default;
                return false;
            }
            (worldPosition, color, text, style) = popups.Dequeue();
            return true;
        }

        private void OnWorldEventBatch(WorldEventBatchToC msg)
        {
            bool rosterFilled = false;
            foreach (var rec in msg.Events)
            {
                if (rec.EventCase != WorldEventToC.EventOneofCase.ArcheryHit)
                {
                    continue;
                }
                var hit = (ArcheryTargetHitEvent)WorldEventWire.FromWire(rec);
                if (hit.shooterId == gameDataStore.userEntityId)
                {
                    MyHitCount++;
                    MyLastHitWasTrap = hit.points < 0 || hit.stunUntilTick > 0;
                }
                if (hit.shooterId == gameDataStore.userEntityId && hit.stunUntilTick > 0 && hit.stunUntilTick > hit.hitTick)
                {
                    myStunUntilTick = hit.stunUntilTick;
                    myStunTicks = hit.stunUntilTick - hit.hitTick;
                }
                if (runner?.tickUpdater == null
                    || ArcheryCatapultHits.TryLocate(course, world.GameplayStartTick, (float)runner.tickUpdater.interval,
                                                     hit, scratch, out var target, out var at) == false)
                {
                    continue;
                }
                if (rosterFilled == false)
                {
                    FillRoster();
                    rosterFilled = true;
                }
                var style = target.IsJackpot ? ArcheryCatapultPopupStyle.Jackpot : ArcheryCatapultPopupStyle.Normal;
                popups.Enqueue((at, ColorOf(hit.shooterId), ArcheryCatapultHudText.PopupText(NameOf(hit.shooterId), hit.points), style));
                NoteStreakAndRobbery(hit, target, at);
                //  종은 "땡~"을 금색으로 위에 하나 더 — 소리를 끄고 하는 사람이 많다(spec 2차 §4, 시각 우선).
                string code = md.Tables.TbArcheryTarget.GetOrDefault(target.KindId)?.Code;
                if (ArcheryHitFxRecipe.For(code).Ding)
                {
                    popups.Enqueue((at + Vector3.up * 1.2f, new Color(1f, 0.84f, 0.3f), ArcheryCatapultHudText.DingText, ArcheryCatapultPopupStyle.Ding));
                }
            }
        }

        private const float GoldenBannerSeconds = 1.8f;
        private const float CallSeconds = 1.8f;

        private void UpdateRank()
        {
            scores.Clear();
            int mine = 0;
            foreach (var id in roster)
            {
                int score = entityRegistry.Get(id)?.Get<ArcheryScore>()?.Value ?? 0;
                scores.Add(score);
                if (id == gameDataStore.userEntityId) { mine = score; }
            }
            var standing = ArcheryStanding.Of(scores, mine);
            Rank = standing.Rank;
            //  매 프레임 새 글을 만들지 않는다.
            if (standing.Equals(shownStanding) == false || roster.Count != shownPlayers)
            {
                shownStanding = standing;
                shownPlayers = roster.Count;
                RankLabel = ArcheryCatapultHudText.RankText(standing, roster.Count);
            }
        }

        //  내 연속 명중과, 내가 노리던 과녁을 남이 가져간 일.
        private void NoteStreakAndRobbery(ArcheryTargetHitEvent hit, in ArcheryTarget target, Vector3 at)
        {
            if (hit.shooterId == gameDataStore.userEntityId)
            {
                if (hit.bonusPoints > 0)
                {
                    //  사과맨은 제 머리 위에서 한마디 한다 — 그 글 위로 비켜 띄운다.
                    float up = target.LinkedSlot >= 0 ? 3.4f : 1.6f;
                    popups.Enqueue((at + Vector3.up * up, new Color(1f, 0.84f, 0.3f),
                                    ArcheryCatapultHudText.BonusText(hit.bonusPoints), ArcheryCatapultPopupStyle.Ding));
                }
                string call = ArcheryCatapultHudText.StreakCall(hit.streak);
                if (call.Length > 0)
                {
                    StreakCall = call;
                    callUntil = now + CallSeconds;
                }
                return;
            }
            if (target.StaysOnHit)
            {
                return;   // 몸을 맞힌 것은 가로챈 게 아니다
            }
            float interval = (float)runner.tickUpdater.interval;
            foreach (var shot in world.Shots)
            {
                //  이미 딴 과녁을 맞힌 화살은 날아가던 길을 이어 그려도 빼앗긴 것이 아니다.
                if (shot.ShooterId == gameDataStore.userEntityId && consumed.IsArrowGone(shot.ShooterId, shot.FireTick) == false
                    && ArcheryRobbery.WasAimedAt(shot, target, hit.hitTick, interval))
                {
                    popups.Enqueue((at + Vector3.up * 1.6f, new Color(1f, 0.55f, 0.35f),
                                    ArcheryCatapultHudText.RobbedText(NameOf(hit.shooterId)), ArcheryCatapultPopupStyle.Shout));
                    return;
                }
            }
        }

        private int MySlot(long tick, long start)
        {
            int me = roster.IndexOf(gameDataStore.userEntityId);
            return me < 0 ? 0 : course.SeatSlotAt(me, roster.Count, tick, start);
        }

        private void RememberRoundStart(int round)
        {
            roundStartScore.Clear();
            foreach (var entity in entityRegistry.All)
            {
                var score = entity.Get<ArcheryScore>();
                if (score != null) { roundStartScore[entity.Id] = score.Value; }
            }
            baselineRound = round;
        }

        private void BuildRows()
        {
            rows.Clear();
            foreach (var id in roster)
            {
                int total = entityRegistry.Get(id)?.Get<ArcheryScore>()?.Value ?? 0;
                int gain = total - (roundStartScore.TryGetValue(id, out var before) ? before : 0);
                rows.Add(new Row(NameOf(id), total, gain, ColorOf(id)));
            }
            //  점수 높은 순, 같으면 이름 순 — List.Sort는 안정 정렬이 아니라 끝까지 갈라야 줄이 프레임마다 안 흔들린다.
            rows.Sort((a, b) => b.Total != a.Total ? b.Total.CompareTo(a.Total) : string.CompareOrdinal(a.Name, b.Name));
        }

        //  명단(점수가 붙은 엔티티, id 순). Tick·사건 묶음마다 한 번 채우고, 이름·색은 그 명단을 읽기만 한다.
        private void FillRoster()
        {
            roster.Clear();
            foreach (var entity in entityRegistry.All)
            {
                if (entity.Has<ArcheryScore>()) { roster.Add(entity.Id); }
            }
            roster.Sort(string.CompareOrdinal);
        }

        private string NameOf(string entityId)
            => entityId == gameDataStore.userEntityId ? "나" : ArcheryShootOffResultLayout.NameOf(entityRegistry, roster, entityId);

        private Color ColorOf(string entityId) => ArcheryShootOffResultLayout.ColorOf(roster, entityId);

        public void Dispose()
        {
            subscription?.Dispose();
            shouts.Said -= OnSaid;
        }
    }
}
