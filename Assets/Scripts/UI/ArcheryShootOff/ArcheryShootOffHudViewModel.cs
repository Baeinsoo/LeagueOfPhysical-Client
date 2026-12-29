using System;
using System.Collections.Generic;
using GameFramework;
using MessagePipe;
using UnityEngine;

namespace LOP.UI
{
    /// <summary>머리 위에 붙는 한 사람의 표시.</summary>
    public struct ArcheryNeedleTag
    {
        public string Id;
        public string Name;
        public Color Color;
        public Vector3 World;
        public bool IsMe;
        public bool Popped;
        public bool Danger;
        /// <summary>남은 칸.</summary>
        public int Count;
        /// <summary>이번 화살 점수를 보이나. 빗나감은 0점.</summary>
        public bool ShowScore;
        public int Points;
        /// <summary>지금까지 내려온 칸(연출 중에만, 0이면 안 보인다).</summary>
        public int Dropped;
    }

    /// <summary>
    /// 물풍선 양궁 HUD — 라운드·남은 시간, 내 바늘 칸, 머리 위 숫자와 점수, 해설 자막, "펑!".
    /// 값은 코스 데이터와 바늘 상태(<see cref="ArcheryNeedleBoard"/>)에서만 나온다.
    /// View가 매 프레임 <see cref="Tick"/>을 부르고 값을 읽어 간다.
    /// </summary>
    public class ArcheryShootOffHudViewModel : IDisposable
    {
        private readonly GameFramework.Runner.IRunner runner;
        private readonly ArcheryConfig config;
        private readonly ArcheryWorld world;
        private readonly ArcheryCourse course;
        private readonly IGameDataStore gameDataStore;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly AppearanceColorPalette palette;
        private readonly IDisposable subscription;

        private readonly ArcheryShootOffResultTracker resultTracker;
        private readonly ArcheryNeedleBoard board;
        private readonly ArcheryNeedleView needleView;
        private readonly ArcheryShootOffCameraRig cameraRig;
        private readonly CameraController cameraController;
        private readonly ArcheryShootOffHitView hitView;
        private readonly ArcheryFeelSettings feel;
        private readonly ArcheryArrowLandings landings;
        private readonly ArcheryChickenView chickenView;
        private readonly ArcheryCommentary commentary = new ArcheryCommentary(n => UnityEngine.Random.Range(0, n));
        private readonly ArcheryShootOffNarrator narrator = new ArcheryShootOffNarrator();
        private readonly List<string> roster = new List<string>();
        private readonly List<ArcheryNeedleTag> tags = new List<ArcheryNeedleTag>();

        private float now;
        private float poppedAt = float.NegativeInfinity;
        private const float PopShakeSeconds = 0.3f;
        private const float PopShakeMeters = 0.13f;
        private int warnedVersion;
        private readonly Queue<(string text, Vector3 world, Color color)> pendingShouts = new Queue<(string, Vector3, Color)>();

        private readonly ArcheryCutInFreeze freeze;
        private float cutInAt = float.NegativeInfinity;

        public bool CutInVisible { get; private set; }
        public float CutInSlideX { get; private set; }
        public Vector2 CutInShake { get; private set; }
        public string CutInShout { get; private set; } = string.Empty;
        public string CutInName { get; private set; } = string.Empty;
        public Color CutInSkin { get; private set; } = Color.white;
        public Color CutInHair { get; private set; } = Color.white;

        public Camera Camera => cameraController != null ? cameraController.MainCamera : null;
        public float FlashAlpha { get; private set; }

        /// <summary>내 바늘이 코앞일 때 화면 가장자리가 붉게 뛰는 정도(0~1).</summary>
        public float DangerAlpha { get; private set; }

        public string RoundLabel { get; private set; } = string.Empty;

        /// <summary>이 라운드에 쏠 수 있는 시간이 얼마나 남았나(1 → 0).</summary>
        public float TimeLeft01 { get; private set; }

        /// <summary>바다에 뜬 사람을 자막이 가리지 않게 절벽 쪽으로 올린다.</summary>
        public bool CaptionHigh => cameraRig.Sea > 0.5f;

        public string Caption => commentary.IsShowing(now) ? commentary.Text : string.Empty;

        /// <summary>내 바늘의 처음 칸 수와 지금 남은 칸.</summary>
        public int MyStart { get; private set; }
        public int MySteps { get; private set; }
        public string MyStatus { get; private set; } = string.Empty;
        public bool MyDanger { get; private set; }

        public IReadOnlyList<ArcheryNeedleTag> Tags => tags;

        public bool ResultVisible { get; private set; }

        /// <summary>라운드 소개 띠가 얼마나 보이나(0~1).</summary>
        public float IntroAlpha { get; private set; }
        public string IntroTitle { get; private set; } = string.Empty;
        public string IntroDetail { get; private set; } = string.Empty;

        public ArcheryShootOffHudViewModel(GameFramework.Runner.IRunner runner, ArcheryWorld world,
                                           ArcheryCourse course, IGameDataStore gameDataStore,
                                           GameFramework.World.EntityRegistry entityRegistry,
                                           ISubscriber<WorldEventBatchToC> batchSubscriber,
                                           ArcheryConfig config,
                                           ArcheryShootOffResultTracker resultTracker,
                                           ArcheryNeedleBoard board, ArcheryNeedleView needleView,
                                           ArcheryShootOffCameraRig cameraRig,
                                           CameraController cameraController,
                                           ArcheryShootOffHitView hitView, ArcheryFeelSettings feel,
                                           ArcheryArrowLandings landings, ArcheryChickenView chickenView,
                                           ArcheryCutInFreeze freeze, AppearanceColorPalette palette)
        {
            this.palette = palette;
            this.freeze = freeze;
            this.runner = runner;
            this.config = config;
            this.world = world;
            this.course = course;
            this.gameDataStore = gameDataStore;
            this.entityRegistry = entityRegistry;
            this.resultTracker = resultTracker;
            this.board = board;
            this.needleView = needleView;
            this.cameraRig = cameraRig;
            this.cameraController = cameraController;
            this.hitView = hitView;
            this.feel = feel;
            this.landings = landings;
            this.chickenView = chickenView;
            subscription = batchSubscriber.Subscribe(OnWorldEventBatch);
            landings.Landed += OnLanded;
            chickenView.Scared += OnChickenScared;
            board.Popped += OnPopped;
            board.Splashed += OnSplashed;
            board.Decided += OnDecided;
        }

        /// <summary>남의 화살이 꽂힌 자리에 띄울 이름과 점수 하나를 꺼낸다(내 것은 <see cref="BigHit"/>).</summary>
        public bool TryTakePop(out string text, out Vector3 worldPosition, out Color color, out bool bull)
        {
            text = null;
            worldPosition = default;
            color = default;
            bull = false;
            while (hitView.TryTakePop(out var pop))
            {
                //  결과가 열려도 카메라는 잠깐 과녁에 머문다 — 마지막 화살의 점수는 그때 보여야 한다.
                //  물러난 뒤에는 머리 위에 점수를 따로 적으니 띄우지 않는다.
                if (cameraRig.Wide > 0.5f) { continue; }
                bull = pop.Points >= 10;
                text = $"{NameOf(pop.ShooterId)} {(pop.Points > 0 ? pop.Points.ToString() : "빗나감")}";
                worldPosition = pop.World;
                color = ColorOf(pop.ShooterId);
                return true;
            }
            return false;
        }

        /// <summary>
        /// 내 화살의 점수를 알리는 큰 글자. 결과가 열려도 제 시간은 다 채운다 — 마지막으로 꽂은 사람은
        /// 점수와 라운드 결과를 <b>한꺼번에</b> 받으므로, 결과가 열렸다고 감추면 한 번도 못 본다.
        /// </summary>
        public bool TryGetBigHit(out string text, out ArcheryHitTone tone, out float scale, out float alpha)
        {
            var big = hitView.Big;
            text = big.Text;
            tone = big.Tone;
            bool showing = ArcheryShootOffHitView.BigTextAt(now - big.At, feel, out scale, out alpha);
            return showing && text != null;
        }

        /// <summary>"펑!"·"풍덩!"처럼 그 자리에 크게 띄울 글 하나를 꺼낸다.</summary>
        public bool TryTakeShout(out string text, out Vector3 worldPosition, out Color color)
        {
            if (pendingShouts.Count == 0)
            {
                text = null;
                worldPosition = default;
                color = default;
                return false;
            }
            (text, worldPosition, color) = pendingShouts.Dequeue();
            return true;
        }

        public void Tick(float now)
        {
            this.now = now;
            board.Refresh(now);
            float sinceBull = now - hitView.BullAt;
            FlashAlpha = ArcheryBullseyeFx.FlashAlpha(sinceBull, feel.flashSeconds, feel.flashPeak);
            if (cameraController != null)
            {
                //  10점의 떨림은 내 것만, 풍선이 터지는 떨림은 모두가 같이 본다(결과 화면이라 조준을 안 흔든다).
                cameraController.ShakeOffset = ArcheryBullseyeFx.ShakeOffset(sinceBull, feel.shakeSeconds, feel.shakeMeters)
                                               + ArcheryBullseyeFx.ShakeOffset(now - poppedAt, PopShakeSeconds, PopShakeMeters);
            }
            if (runner?.tickUpdater == null || runner.tickUpdater.interval <= 0d)
            {
                ResultVisible = false;
                IntroAlpha = 0f;
                return;
            }

            double interval = runner.tickUpdater.interval;
            //  화면에 그리는 시각 — ArcheryTargetView와 같은 식이다(내 캐릭터를 그리는 시각).
            double renderTick = (runner.tickUpdater.elapsedTime - interval) / interval;
            long tick = (long)Math.Floor(renderTick);
            long start = world.GameplayStartTick;
            ResultVisible = resultTracker.IsShowing(renderTick);
            UpdateCutIn();
            UpdateIntro(renderTick, start);
            UpdateMine();
            UpdateTags();
            WarnDanger();

            int index = course.IndexAt(tick, start);
            bool inRound = index >= 0 && index < course.StepCount && board.IsDecided == false;
            int labelled = inRound ? index + 1 : 0;
            if (labelled != labelledRound)
            {
                labelledRound = labelled;
                RoundLabel = inRound ? $"라운드 {labelled}" : string.Empty;
            }
            TimeLeft01 = inRound ? TimeLeftOf(index, start, renderTick) : 0f;
        }

        private readonly Dictionary<string, string> shortNames = new Dictionary<string, string>();
        private readonly List<long> seatChangeTicks = new List<long>();
        private int lastSeatRound = -1;
        private int labelledRound = -1;

        //  라운드 소개 띠 — 결과가 닫히고 카메라가 돌아오는 동안 다음 과녁을 알린다.
        private void UpdateIntro(double renderTick, long start)
        {
            IntroAlpha = 0f;
            if (start == long.MaxValue || course.StepCount == 0 || board.IsDecided)
            {
                return;   // 아직 판이 시작 안 했거나 이미 끝났다
            }
            //  모두 쏘면 라운드가 일찍 닫혀 뒤 라운드가 당겨진다 — 매번 새로 센다.
            seatChangeTicks.Clear();
            for (int i = 0; i < course.StepCount; i++)
            {
                seatChangeTicks.Add(i == 0 ? start : course.ResultEndTick(i - 1, start));
            }
            int round = ArcheryShootOffIntro.ActiveRound(renderTick, seatChangeTicks);
            if (round >= 0)
            {
                IntroAlpha = ArcheryShootOffIntro.AlphaAt(renderTick, seatChangeTicks[round]);
                IntroTitle = $"라운드 {round + 1}";
                IntroDetail = IntroDetailOf(round);
            }

            int seatRound = course.SeatRoundAt((long)Math.Floor(renderTick), start);
            if (seatRound != lastSeatRound && FaceTarget(seatRound))
            {
                lastSeatRound = seatRound;
            }
        }

        private string IntroDetailOf(int round)
        {
            string text = $"{Mathf.RoundToInt(course.StandDistanceAt(round))}m";
            if (config.Range.Stands[round].LateralSpan > 0f)
            {
                text += "  ·  움직이는 과녁";
            }
            return round == course.StepCount - 1 ? text + "  ·  마지막 화살!" : text;
        }

        //  새 라운드 과녁이 화면에 바로 보이게 돌려 둔다. 결과를 보는 동안 일어나 돌아가는 것이 안 보인다.
        private bool FaceTarget(int round)
        {
            var center = course.ShootOffCenterAt(round);
            if (cameraController == null || cameraController.Target == null || center.HasValue == false)
            {
                return false;   // 맵이나 내 몸이 아직 없다 — 다음 프레임에 다시(카메라는 몸이 붙을 때 각을 새로 잡는다)
            }
            var mine = entityRegistry.Get(gameDataStore.userEntityId)?.Get<GameFramework.World.Transform>();
            if (mine == null)
            {
                return false;
            }
            Vector3 eye = mine.Position.ToUnity() + Vector3.up * ArcheryAimSystem.EyeHeight;
            var offset = new Vector2((UnityEngine.Random.value < 0.5f ? -1f : 1f) * UnityEngine.Random.Range(feel.startAimSide.x, feel.startAimSide.y),
                                     UnityEngine.Random.Range(feel.startAimUp.x, feel.startAimUp.y));
            Vector2 aim = ArcheryShootOffIntro.StartAim(eye, center.Value, course.FaceRadiusAt(round), offset);
            cameraController.AimBy(CameraController.StepToward(cameraController.Yaw, cameraController.Pitch, aim.x, -aim.y, 1f));
            return true;
        }

        //  풍덩 장면이 다 지나간 다음에 띄운다.
        private const float LeaveButtonAfter = 3f;
        private int statusSteps = int.MinValue;

        /// <summary>물에 빠져 등수가 정해졌다 — 끝까지 안 보고 나가도 된다.</summary>
        public bool CanLeave { get; private set; }

        private void UpdateMine()
        {
            string me = gameDataStore.userEntityId;
            MyStart = board.StartSteps;
            DangerAlpha = 0f;
            CanLeave = false;
            if (board.TryGet(me, out var line) == false)
            {
                MySteps = MyStart;
                MyDanger = false;
                MyStatus = string.Empty;
                return;
            }
            MySteps = line.Count;
            MyDanger = line.Danger;
            int shown = line.Popped ? -1 : line.Count;
            if (shown != statusSteps || MyStatus.Length == 0)
            {
                statusSteps = shown;
                MyStatus = line.Popped ? "퐁당! 바다에서 구경 중" : $"바늘까지 {line.Count}칸";
            }
            CanLeave = line.Popped && line.PopAge > LeaveButtonAfter && board.IsDecided == false;
            if (line.Touching)
            {
                DangerAlpha = 1f;
            }
            else if (line.Danger && board.IsDecided == false)
            {
                float beat = Mathf.Repeat(now * 1.1f, 1f);
                float pulse = Mathf.Max(Mathf.Exp(-beat * 9f), 0.6f * Mathf.Exp(-Mathf.Abs(beat - 0.22f) * 16f));   // 두근-두근
                DangerAlpha = 0.25f + 0.45f * pulse;
            }
        }

        private void UpdateTags()
        {
            tags.Clear();
            float t = board.ShowTime;
            bool wide = cameraRig.Wide > 0.6f;
            //  쏘는 동안은 과녁만 보인다. 머리 위 이야기는 결과 화면에서만.
            if (wide == false)
            {
                return;
            }
            foreach (var id in board.Ids)
            {
                bool mine = id == gameDataStore.userEntityId;
                if (needleView.TryGetTagPoint(id, out var at) == false || board.TryGet(id, out var line) == false)
                {
                    continue;
                }
                bool scored = line.InShow && t >= ArcheryNeedleShow.ScoreAt;
                tags.Add(new ArcheryNeedleTag
                {
                    Id = id, Name = ShortName(id), Color = ColorOf(id), World = at, IsMe = mine, Popped = line.Popped,
                    Danger = line.Danger, Count = line.Count, ShowScore = scored && line.Popped == false, Points = line.Points,
                    Dropped = scored ? Mathf.Min(line.Loss, ArcheryNeedleShow.ClunksDone(t)) : 0,
                });
            }
        }

        //  철컥이 끝났는데 아무도 안 터졌으면, 가장 아슬아슬한 사람을 짚어 다음 라운드를 기대하게 한다.
        private void WarnDanger()
        {
            if (resultTracker.Version == warnedVersion || board.ShowTime < 2.3f || board.IsDecided)
            {
                return;
            }
            warnedVersion = resultTracker.Version;
            string nearest = null;
            int fewest = ArcheryNeedleShow.DangerSteps + 1;
            foreach (var id in board.Ids)
            {
                if (board.TryGet(id, out var line) == false)
                {
                    continue;
                }
                if (line.Touching || (line.Popped && line.PopAge < 2f))
                {
                    return;
                }
                if (line.Popped == false && line.Count < fewest)
                {
                    fewest = line.Count;
                    nearest = id;
                }
            }
            if (nearest != null)
            {
                commentary.TrySay(ArcheryLine.Danger, NameOf(nearest), fewest, now);
            }
        }

        public int ResultVersion => resultTracker.Version;
        public IReadOnlyList<ArcheryRoundPlacement> ResultByRank => resultTracker.ByRank;
        public float ResultFaceRadius => resultTracker.Current == null ? 0f : course.FaceRadiusAt(resultTracker.Current.roundIndex);
        public IReadOnlyList<ArcheryRingBand> FaceBands => course.FaceBands;
        public float ResultSeconds => now - resultTracker.OpenedAt;

        /// <summary>머리 위에 쓰는 짧은 이름 — 나는 "나", 남은 "{n}P".</summary>
        private string ShortName(string entityId)
        {
            FillRoster();
            if (shortNames.TryGetValue(entityId, out var name) == false)
            {
                string full = NameOf(entityId);
                name = full == "당신" ? "나" : full.EndsWith(" 선수") ? full.Substring(0, full.Length - 3) : full;
                shortNames[entityId] = name;
            }
            return name;
        }

        public Color ColorOf(string entityId)
        {
            FillRoster();
            return ArcheryShootOffResultLayout.ColorOf(roster, entityId);
        }

        //  매 프레임 여러 번 불린다 — 사람이 늘었을 때만 다시 채운다.
        private void FillRoster()
        {
            if (roster.Count == board.Ids.Count)
            {
                return;
            }
            roster.Clear();
            roster.AddRange(board.Ids);
            shortNames.Clear();
        }

        private float TimeLeftOf(int index, long start, double renderTick)
        {
            double roundStart = course.RoundStartTick(index, start);
            double lastShot = course.LastShotTick(index, start);
            return lastShot <= roundStart ? 0f : Mathf.Clamp01((float)((lastShot - renderTick) / (lastShot - roundStart)));
        }

        private void OnWorldEventBatch(WorldEventBatchToC msg)
        {
            foreach (var rec in msg.Events)
            {
                if (rec.EventCase == WorldEventToC.EventOneofCase.ArcheryRoundResult)
                {
                    var result = (ArcheryRoundResultEvent)WorldEventWire.FromWire(rec);
                    var line = narrator.LineFor(result, gameDataStore.userEntityId, out string subject, out int number);
                    commentary.TrySay(line, NameOf(subject), number, now);
                }
                else if (rec.EventCase == WorldEventToC.EventOneofCase.ArcheryHit)
                {
                    var hit = (ArcheryTargetHitEvent)WorldEventWire.FromWire(rec);
                    if (hit.points == 10)
                    {
                        commentary.TrySay(ArcheryLine.Bull, NameOf(hit.shooterId), 0, now);
                    }
                }
            }
        }

        private void OnPopped(string id)
        {
            poppedAt = now;
            commentary.TrySay(ArcheryLine.Pop, NameOf(id), 0, now);
            if (needleView.TryGetTagPoint(id, out var at))
            {
                pendingShouts.Enqueue(("펑!!", at + Vector3.down * 0.7f, ColorOf(id)));
            }
        }

        private void OnSplashed(string id)
        {
            if (needleView.TryGetTagPoint(id, out var at))
            {
                pendingShouts.Enqueue(("풍덩!", at, new Color(0.75f, 0.93f, 1f)));
            }
        }

        private void OnDecided(string champion)
        {
            if (champion == null)
            {
                commentary.TrySay(board.Wipeout ? ArcheryLine.Wipeout : ArcheryLine.Draw, string.Empty, 0, now, 4f);
                return;
            }
            commentary.TrySay(ArcheryLine.Final, NameOf(champion), 0, now, 4f);
            cutInAt = now;
            CutInShout = ArcheryGrandTitles.SurvivorShout;
            CutInName = ArcheryGrandTitles.SurvivorName(n => UnityEngine.Random.Range(0, n));
            var colors = ChibiLookApplier.ColorsFor(entityRegistry.Get(champion)?.Get<PlayerLook>(), null, palette);
            CutInSkin = colors.Skin;
            CutInHair = colors.Hair;
        }

        private void UpdateCutIn()
        {
            float t = now - cutInAt;
            CutInVisible = ArcheryCutInTimeline.IsActive(t);
            CutInSlideX = ArcheryCutInTimeline.SlideX(t);
            CutInShake = ArcheryCutInTimeline.Shake(t);
            if (freeze != null)
            {
                freeze.Weight = ArcheryCutInTimeline.Freeze(t);
            }
        }

        private void OnLanded(ArcheryArrowLanding landing)
        {
            if (landing.Kind == ArcheryLandingKind.Crowd)
            {
                commentary.TrySay(ArcheryLine.CrowdHit, NameOf(landing.ShooterId), 0, now);
            }
            else if (landing.Kind == ArcheryLandingKind.Target && landing.SplitArrow)
            {
                commentary.TrySay(ArcheryLine.RobinHood, NameOf(landing.ShooterId), 0, now);
            }
        }

        private void OnChickenScared(string shooterId) => commentary.TrySay(ArcheryLine.Chicken, NameOf(shooterId), 0, now);

        /// <summary>
        /// 나면 "당신", 남은 몸에 룩(표시 이름)이 있으면 그 이름, 없으면 "{n}P 선수". 번호는
        /// <b>엔티티 id 서수 순서</b>로 매긴다(나 포함) — 어느 클라에서 봐도 같은 사람이 같은 번호이고,
        /// 화면 좌우 배치(<see cref="ArcheryShootOffSeats"/>의 명단)와 같은 순서다.
        /// </summary>
        private string NameOf(string entityId)
        {
            if (entityId == gameDataStore.userEntityId)
            {
                return "당신";
            }
            FillRoster();
            return ArcheryShootOffResultLayout.NameOf(entityRegistry, roster, entityId);
        }

        public void Dispose()
        {
            if (freeze != null)
            {
                freeze.Weight = 0f;
            }
            subscription?.Dispose();
            landings.Landed -= OnLanded;
            chickenView.Scared -= OnChickenScared;
            board.Popped -= OnPopped;
            board.Splashed -= OnSplashed;
            board.Decided -= OnDecided;
            if (cameraController != null)
            {
                cameraController.ShakeOffset = Vector3.zero;
            }
        }
    }
}
