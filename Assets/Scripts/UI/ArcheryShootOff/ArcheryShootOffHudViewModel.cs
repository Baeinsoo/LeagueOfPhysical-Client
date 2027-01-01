using System;
using System.Collections.Generic;
using System.Linq;
using GameFramework;
using UnityEngine;

namespace LOP.UI
{
    /// <summary>결과 화면에서 머리 위에 붙는 한 사람의 이름표.</summary>
    public struct ArcheryPlankTag
    {
        public string Id;
        public string Name;
        public string Value;
        /// <summary>이번에 잃는 칸("-2칸"). 없으면 빈 글자.</summary>
        public string Loss;
        /// <summary>이번 라운드 1등 — 금색.</summary>
        public bool Top;
        public Color Color;
        public Vector3 World;
        public bool IsMe;
        /// <summary>떨어지는 중이거나 다음에 떨어질 수 있다.</summary>
        public bool Danger;
        /// <summary>사람이 많아 겹치지 않게 한 줄 올린다.</summary>
        public bool Raised;
    }

    /// <summary>왼쪽 위 순위표의 한 줄.</summary>
    public struct ArcheryPlankRow
    {
        public string Id;
        public string Name;
        public Color Color;
        public int Steps;
        public bool IsMe;
        public bool Out;
        /// <summary>한 발에 떨어질 수 있다.</summary>
        public bool Low;
        /// <summary>방금 벌어졌다.</summary>
        public bool Hurt;
        /// <summary>이번 라운드에 쏜 표시 — "쐈음" 또는 "●●○". 안 쐈으면 빈 글자.</summary>
        public string Shot;
    }

    /// <summary>
    /// 절벽 양궁 HUD — 위 가운데 몇 번째 화살인지와 남은 시간, 왼쪽 위 모두의 남은 칸, 가운데 알림, 결과 화면의 이름표.
    /// 값은 코스 데이터와 발판 상태(<see cref="ArcheryPlankBoard"/>)에서만 나온다.
    /// View가 매 프레임 <see cref="Tick"/>을 부르고 값을 읽어 간다.
    /// </summary>
    public class ArcheryShootOffHudViewModel : IDisposable
    {
        //  매 프레임 새 글자를 만들지 않게 미리 만들어 둔다.
        private static readonly string[] stepTexts = Enumerable.Range(0, 21).Select(n => n + "칸").ToArray();
        private static readonly string[] pointTexts = Enumerable.Range(0, 31).Select(n => n + "점").ToArray();

        public static string StepText(int steps) => steps >= 0 && steps < stepTexts.Length ? stepTexts[steps] : steps + "칸";
        private static readonly string[] lossTexts = Enumerable.Range(0, 21).Select(n => "-" + n + "칸").ToArray();
        private static string LossText(int steps) => steps < lossTexts.Length ? lossTexts[steps] : "-" + steps + "칸";
        private static readonly string[] numberTexts = Enumerable.Range(0, 11).Select(n => n.ToString()).ToArray();
        public static string NumberText(int n) => n >= 0 && n < numberTexts.Length ? numberTexts[n] : n.ToString();
        private static string PointText(int points) => points >= 0 && points < pointTexts.Length ? pointTexts[points] : points + "점";

        private readonly GameFramework.Runner.IRunner runner;
        private readonly ArcheryConfig config;
        private readonly ArcheryWorld world;
        private readonly ArcheryCourse course;
        private readonly IGameDataStore gameDataStore;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly AppearanceCatalog appearanceCatalog;

        private readonly ArcheryShootOffResultTracker resultTracker;
        private readonly ArcheryPlankBoard board;
        private readonly ArcheryPlankView plankView;
        private readonly ArcheryShootOffCameraRig cameraRig;
        private readonly CameraController cameraController;
        private readonly ArcheryShootOffHitView hitView;
        private readonly ArcheryRevealView revealView;
        private readonly ArcheryFeelSettings feel;
        private readonly List<string> roster = new List<string>();
        private readonly List<ArcheryPlankTag> tags = new List<ArcheryPlankTag>();
        private readonly List<ArcheryPlankRow> rows = new List<ArcheryPlankRow>();

        private float now;
        private float splashedAt = float.NegativeInfinity;
        private float steppedAt = float.NegativeInfinity;
        private float tenPushedAt = float.NegativeInfinity;
        private const float HurtSeconds = 0.45f;
        private const float FallTagSeconds = 0.9f;

        private string toast = string.Empty;
        private float toastUntil = float.NegativeInfinity;
        private int toastedRound = -1;
        private int toastedResult;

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

        public string RoundLabel { get; private set; } = string.Empty;

        /// <summary>한 세트에 쏘는 화살 수. 한 발 맵이면 0 — 화살마다의 점수 칸을 안 보인다.</summary>
        public int SetArrows => board.IsSet ? course.ArrowsPerStand : 0;

        /// <summary>이번 세트에 내가 쏜 화살들의 점수(쏜 순서).</summary>
        public IList<int> SetPoints => hitView.Set.Round == labelledRound ? hitView.Set.Points : NoPoints;
        private static readonly int[] NoPoints = new int[0];

        /// <summary>나갔다 돌아온 사람이 이번 세트에 나가기 전에 쏜 화살 수. 몇 점이었는지는 모른다.</summary>
        public int SetUnknown { get; private set; }

        /// <summary>그 합계. 아직 안 쐈거나 점수를 모르는 화살이 있으면 빈 글자.</summary>
        public string SetSum => SetPoints.Count > 0 && SetUnknown == 0 ? PointText(hitView.Set.Sum) : string.Empty;

        /// <summary>지금 걸린 위험 한 줄. 없으면 빈 글자.</summary>
        public string Risk { get; private set; } = string.Empty;

        /// <summary>이 라운드에 쏠 수 있는 시간이 얼마나 남았나(1 → 0).</summary>
        public float TimeLeft01 { get; private set; }

        /// <summary>결과 화면인가 — 위 막대와 순위표를 감추고 알림을 아래로 내린다.</summary>
        public bool OnStage => cameraRig.HidesTarget;

        /// <summary>과녁을 가리지 않게 아래에 띄우는 알림인가.</summary>
        public bool ToastLow { get; private set; }

        public string Toast => now < toastUntil ? toast : string.Empty;

        public IReadOnlyList<ArcheryPlankTag> Tags => tags;
        public IReadOnlyList<ArcheryPlankRow> Rows => rows;

        public ArcheryShootOffHudViewModel(GameFramework.Runner.IRunner runner, ArcheryWorld world,
                                           ArcheryCourse course, IGameDataStore gameDataStore,
                                           GameFramework.World.EntityRegistry entityRegistry,
                                           ArcheryConfig config,
                                           ArcheryShootOffResultTracker resultTracker,
                                           ArcheryPlankBoard board, ArcheryPlankView plankView,
                                           ArcheryShootOffCameraRig cameraRig,
                                           CameraController cameraController,
                                           ArcheryShootOffHitView hitView, ArcheryRevealView revealView,
                                           ArcheryFeelSettings feel,
                                           ArcheryCutInFreeze freeze, AppearanceCatalog appearanceCatalog)
        {
            this.appearanceCatalog = appearanceCatalog;
            this.freeze = freeze;
            this.runner = runner;
            this.config = config;
            this.world = world;
            this.course = course;
            this.gameDataStore = gameDataStore;
            this.entityRegistry = entityRegistry;
            this.resultTracker = resultTracker;
            this.board = board;
            this.plankView = plankView;
            this.revealView = revealView;
            this.cameraRig = cameraRig;
            this.cameraController = cameraController;
            this.hitView = hitView;
            this.feel = feel;
            board.Stepped += OnStepped;
            board.Splashed += OnSplashed;
            board.Decided += OnDecided;
        }

        /// <summary>남의 화살이 꽂힌 자리에 띄울 이름과 점수 하나를 꺼낸다(내 것은 큰 글자로 뜬다).</summary>
        public bool TryTakePop(out string text, out Vector3 worldPosition, out bool bull)
        {
            text = null;
            worldPosition = default;
            bull = false;
            while (revealView.TryTakePop(out var pop))
            {
                if (OnStage) { continue; }
                bull = pop.Points >= 10;
                text = $"{NameOf(pop.ShooterId)} {(pop.Points > 0 ? pop.Points.ToString() : "빗나감")}";
                worldPosition = pop.World;
                return true;
            }
            return false;
        }

        /// <summary>내 화살의 점수를 알리는 큰 글자.</summary>
        public bool TryGetBigHit(out string text, out ArcheryHitTone tone, out float scale, out float alpha)
        {
            var big = hitView.Big;
            text = big.Text;
            tone = big.Tone;
            bool showing = ArcheryShootOffHitView.BigTextAt(now - big.At, feel, out scale, out alpha);
            return showing && text != null && OnStage == false;
        }

        public void Tick(float now)
        {
            this.now = now;
            board.Refresh(now);
            FlashAlpha = Mathf.Max(ArcheryBullseyeFx.FlashAlpha(now - hitView.BullAt, feel.flashSeconds, feel.flashPeak),
                                   ArcheryBullseyeFx.FlashAlpha(now - tenPushedAt, feel.flashSeconds, feel.flashTenPushPeak));
            if (cameraController != null)
            {
                //  모두 내가 쏜 뒤의 일이라 조준을 안 흔든다.
                cameraController.ShakeRollDegrees = Roll(hitView.ShakeAt, feel.shakeBullSeconds)
                                                    + Roll(steppedAt, feel.shakeStepSeconds)
                                                    + Roll(tenPushedAt, feel.shakeTenPushSeconds) + Roll(splashedAt, feel.shakeSplashSeconds);
            }
            if (runner?.tickUpdater == null || runner.tickUpdater.interval <= 0d)
            {
                return;
            }

            double interval = runner.tickUpdater.interval;
            //  화면에 그리는 시각 — ArcheryTargetView와 같은 식이다(내 캐릭터를 그리는 시각).
            double renderTick = (runner.tickUpdater.elapsedTime - interval) / interval;
            long tick = (long)Math.Floor(renderTick);
            long start = world.GameplayStartTick;
            UpdateCutIn();
            UpdateRound(tick, start);
            UpdateTurn();
            UpdateResultToast();
            UpdateMine();
            UpdateTags();

            int index = course.IndexAt(tick, start);
            bool inRound = index >= 0 && index < course.StepCount && board.IsDecided == false;
            int shown = inRound ? Mathf.Max(index, course.SeatRoundAt(tick, start)) : -1;
            if (shown != labelledRound)
            {
                labelledRound = shown;
                RoundLabel = shown < 0 ? string.Empty
                    : board.IsSet ? $"{shown + 1}세트 · {Mathf.RoundToInt(course.StandDistanceAt(shown))}m{(Slides(shown) ? " · 좌우" : Rises(shown) ? " · 위아래" : string.Empty)}"
                    : $"{shown + 1} / {course.StepCount}발 · {Mathf.RoundToInt(course.StandDistanceAt(shown))}m{(Moves(shown) ? " · 움직임" : string.Empty)}";
            }
            UpdateRows(index);
            UpdateSet(inRound ? index : -1);
            TimeLeft01 = inRound ? TimeLeftOf(index, start, renderTick) : 0f;
        }

        private float Roll(float from, float seconds) => ArcheryBullseyeFx.RollDegrees(now - from, seconds, feel.shakeRollDegrees);

        private readonly Dictionary<string, string> shortNames = new Dictionary<string, string>();
        private int lastSeatRound = -1;
        private int labelledRound = -1;

        private bool Moves(int round) => Slides(round) || Rises(round);
        private bool Slides(int round) => course.RoundStandAt(round).LateralSpan > 0f;
        private bool Rises(int round) => course.RoundStandAt(round).VerticalSpan > 0f;

        //  새 라운드의 과녁이 서면 조준을 그 옆에 놓고, 알릴 것이 있으면 알린다.
        private void UpdateRound(long tick, long start)
        {
            if (start == long.MaxValue || course.StepCount == 0 || board.IsDecided)
            {
                return;   // 아직 판이 시작 안 했거나 이미 끝났다
            }
            int round = course.SeatRoundAt(tick, start);
            if (round != lastSeatRound && FaceTarget(round))
            {
                lastSeatRound = round;
            }
            if (tick < start || round == toastedRound || ToastLow && now < toastUntil)
            {
                return;   // 지난 결과 알림을 다 읽은 다음에
            }
            toastedRound = round;
            string rule = RuleToast(round, board.IsSet, board.ExtraLoss, board.TenPushSteps, round == course.StepCount - 1);
            string move = round == 0 ? null : Rises(round) && Rises(round - 1) == false ? "과녁이 오르내려요"
                        : Slides(round) && Slides(round - 1) == false ? "과녁이 움직여요" : null;
            if (rule != null) { Say(move == null ? rule : $"{move}! {rule}", round == 0 || move != null ? 2.4f : 1.7f); }
            else if (move != null) { Say(move, 1.2f); }
            else if (board.TryGet(gameDataStore.userEntityId, out var line) && line.Danger) { Say("침착해… 아직 괜찮아", 1.3f); }
        }

        /// <summary>라운드가 시작할 때 알려 줄 규칙. 없으면 null.</summary>
        public static string RuleToast(int round, bool set, int extraLoss, int tenPush, bool last)
            => set && round == 0 ? "세 발 합계로 겨뤄요. 1등보다 모자란 만큼 벌어져요!"
             : extraLoss > 0 ? $"1등이 아니면 {extraLoss}칸 더!"
             : round == 0 ? "1등보다 못 쏜 만큼 발판이 벌어져요!"
             : round == 1 && tenPush > 0 ? $"10점을 쏘면 남들 발판이 {tenPush}칸 더!"
             : last ? "마지막 한 발!" : null;

        /// <summary>다음 세트 예고. 둘만 남은 것과 막판이 겹치면 함께 알린다.</summary>
        public static string HeadsUpToast(ArcheryHeadsUp headsUp, int extraLoss)
            => headsUp != ArcheryHeadsUp.Duel ? $"막판! 1등이 아니면 {extraLoss}칸 더 벌어져요"
             : extraLoss > 0 ? $"둘만 남았다! 이제 막판, 지면 {extraLoss}칸 더" : "둘만 남았다!";

        //  발판 차례가 되면 이번 화살로 내가 어떻게 됐는지 알린다.
        private void UpdateResultToast()
        {
            if (resultTracker.Version == toastedResult || board.CountsSteps == false || (board.IsSet && board.SumsShown == false))
            {
                return;
            }
            toastedResult = resultTracker.Version;
            int round = resultTracker.Current.roundIndex;
            string text = board.IsSet
                ? SetToast(resultTracker.ByRank, gameDataStore.userEntityId, board.RosterCount, NameOf, course.Steps, round)
                : ResultToast(resultTracker.ByRank, gameDataStore.userEntityId, board.RosterCount, NameOf, course.Steps, round);
            if (text != null) { Say(text, 1.6f, low: true); }
        }

        /// <summary>이번 라운드를 한 줄로. <paramref name="nameOf"/>는 이름을 알려 준다.</summary>
        public static string ResultToast(IReadOnlyList<ArcheryRoundPlacement> placements, string me, int rosterCount, Func<string, string> nameOf,
                                         ArcherySteps rules, int round)
        {
            if (placements.Count == 0)
            {
                return null;
            }
            int best = rules.BestOf(placements, rosterCount);
            int tenPush = rules.TenPushOf(placements, rosterCount);
            int mine = -1, tops = 0, mostLost = 0;
            string top = null;
            foreach (var p in placements)
            {
                if (p.ShooterId == me) { mine = p.Points; }
                if (p.Points == best) { tops++; top ??= p.ShooterId; }
                mostLost = Mathf.Max(mostLost, rules.LossOf(p.Points, best, round, tenPush));
            }
            if (rosterCount <= 1)
            {
                return mostLost == 0 ? "좋아요! 발판이 그대로예요" : $"{best - mine}점 모자라서 {mostLost}칸 벌어져요";
            }
            if (mostLost == 0) { return "모두 똑같이 쐈어요. 모두 무사해요!"; }
            if (tenPush > 0)
            {
                if (mine == best) { return tops == 1 ? $"나의 10점! 모두 {tenPush}칸 더!" : $"10점! 못 쏜 사람은 {tenPush}칸 더!"; }
                string who = tops == 1 ? $"{nameOf(top)} 10점!" : $"10점이 {tops}명!";
                return mine < 0 ? $"{who} 모두 {tenPush}칸 더!" : $"{who} 나는 {rules.LossOf(mine, best, round, tenPush)}칸 벌어져요";
            }
            if (mine < 0) { return $"{nameOf(top)} 1등!"; }
            if (mine == best) { return tops == 1 ? "내가 1등! 못 따라온 사람은 큰일!" : "공동 1등! 나는 그대로"; }
            return $"1등보다 {best - mine}점 모자라서 {rules.LossOf(mine, best, round)}칸 벌어져요";
        }

        /// <summary>세트 합계를 한 줄로.</summary>
        public static string SetToast(IReadOnlyList<ArcheryRoundPlacement> placements, string me, int rosterCount, Func<string, string> nameOf,
                                      ArcherySteps rules, int round)
        {
            if (placements.Count == 0)
            {
                return null;
            }
            int best = rules.BestOf(placements, rosterCount);
            int mine = -1, tops = 0;
            string top = null;
            foreach (var p in placements)
            {
                if (p.ShooterId == me) { mine = p.Points; }
                if (p.Points == best) { tops++; top ??= p.ShooterId; }
            }
            if (rosterCount <= 1)
            {
                return mine >= best ? "좋아요! 발판이 그대로예요" : $"{best}점보다 {best - mine}점 모자라서 {rules.LossOf(mine, best, round)}칸 벌어져요";
            }
            if (tops == placements.Count) { return "모두 같은 점수! 모두 무사해요"; }
            if (mine < 0) { return tops == 1 ? $"{nameOf(top)} 1등!" : $"공동 1등이 {tops}명!"; }
            if (mine == best) { return tops == 1 ? "내가 1등! 나는 무사해!" : "공동 1등! 나는 무사해!"; }
            return $"1등 {best}점, 나 {mine}점 · {rules.LossOf(mine, best, round)}칸 벌어져요";
        }

        private int lastOneRound = -1;
        private int riskExtra = -1;
        private string riskText, riskDangerText;
        private int toastedStar, toastedHeadsUp;

        //  세트 맵에서만 나오는 알림과 위험 한 줄. round는 쏘는 중인 라운드, 아니면 −1.
        private void UpdateSet(int round)
        {
            Risk = string.Empty;
            if (board.IsSet == false)
            {
                return;
            }
            string me = gameDataStore.userEntityId;
            if (round >= 0 && board.TryGet(me, out var mine) && mine.Fallen == false)
            {
                int extra = board.ExtraLoss;
                if (riskExtra != extra)
                {
                    riskExtra = extra;
                    riskText = $"1등이 아니면 {extra}칸 더";
                    riskDangerText = riskText + " · 위험!";
                }
                Risk = extra > 0 ? mine.Danger ? riskDangerText : riskText
                     : mine.Danger ? "크게 지면 탈락!" : string.Empty;
            }
            UpdateUnknown(round, me);
            if (board.OnStar && toastedStar != resultTracker.Version && board.TryGet(board.Star, out var star))
            {
                toastedStar = resultTracker.Version;
                Say(star.Count <= 2 ? $"{NameOf(board.Star)}, {star.Count}칸 남기고 버텼다!" : $"{NameOf(board.Star)}, 한 번에 {star.Losing}칸!", 1.5f, low: true);
            }
            if (board.HeadsUp != ArcheryHeadsUp.None && toastedHeadsUp != resultTracker.Version)
            {
                toastedHeadsUp = resultTracker.Version;
                Say(HeadsUpToast(board.HeadsUp, board.ExtraLoss), 1.6f, low: true);
            }
            if (round >= 0 && round != lastOneRound && TryFindLastShooter(round, out string last))
            {
                lastOneRound = round;
                if (last != me) { Say($"{NameOf(last)}만 남았다!", 1.2f, low: true); }
            }
        }

        //  이 화면에서 이번 세트에 아직 한 발도 안 쐈는데 화살통이 줄어 있으면, 나가기 전에 쏜 것이다.
        private void UpdateUnknown(int round, string me)
        {
            var quiver = entityRegistry.Get(me)?.Get<ArcheryQuiver>();
            if (round < 0 || quiver == null || quiver.LastShotTick < course.RoundStartTick(round, world.GameplayStartTick))
            {
                SetUnknown = round < 0 ? 0 : ShotsOf(me, round);
            }
        }

        //  셋 넘게 남은 판에서 한 사람만 아직 덜 쐈나.
        private bool TryFindLastShooter(int round, out string last)
        {
            last = null;
            int alive = 0, unfinished = 0;
            foreach (var row in rows)
            {
                if (row.Out) { continue; }
                alive++;
                if (board.IsAway(row.Id) == false && ShotsOf(row.Id, round) < course.ArrowsPerStand)
                {
                    unfinished++;
                    last = row.Id;
                }
            }
            return alive > 2 && unfinished == 1;
        }

        private void Say(string text, float seconds, bool low = false)
        {
            toast = text;
            toastUntil = now + seconds;
            ToastLow = low;
        }

        //  새 라운드 과녁이 화면에 바로 보이게 돌려 둔다. 결과를 보는 동안 일어나 돌아가는 것이 안 보인다.
        private bool FaceTarget(int round)
        {
            var center = course.ShootOffCenterAt(round, ArcheryLanes.SeatOf(entityRegistry, gameDataStore.userEntityId));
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
            Vector2 aim = ArcheryStartAim.For(eye, center.Value, course.FaceRadiusAt(round), offset);
            turn = CameraController.StepToward(cameraController.Yaw, cameraController.Pitch, aim.x, -aim.y, 1f);
            //  과녁이나 모두를 보는 동안에는 도는 것이 안 보이니 한 번에. 내 눈으로 보고 있으면(안 쏜 라운드) 부드럽게 돈다.
            turnAge = cameraRig.Wide > 0f || cameraRig.Look > 0f ? ArcheryStartAim.TurnSeconds : 0f;
            if (turnAge > 0f) { cameraController.AimBy(turn); }
            return true;
        }

        private Vector2 turn;
        private float turnAge = ArcheryStartAim.TurnSeconds;

        private void UpdateTurn()
        {
            if (turnAge >= ArcheryStartAim.TurnSeconds || cameraController == null) { return; }
            float before = turnAge;
            turnAge += Time.deltaTime;
            cameraController.AimBy(ArcheryStartAim.TurnStep(turn, before, turnAge));
        }

        //  풍덩 장면이 다 지나간 다음에 띄운다.
        private const float LeaveButtonAfter = 4f;

        /// <summary>바다에 빠져 등수가 정해졌다 — 끝까지 안 보고 나가도 된다.</summary>
        public bool CanLeave { get; private set; }

        private void UpdateMine()
        {
            CanLeave = board.TryGet(gameDataStore.userEntityId, out var line) && line.FallAge > LeaveButtonAfter
                       && board.IsDecided == false;
        }

        private void UpdateTags()
        {
            tags.Clear();
            //  쏘는 동안은 과녁만 보인다. 이름표는 모두를 보는 화면에서만.
            if (cameraRig.Wide <= (board.Showing ? 0.85f : 0.6f))
            {
                return;
            }
            //  벌어지기 전에는 점수와 잃을 칸, 벌어지기 시작하면 남은 칸.
            bool scores = board.OnStage && board.ShowTime < board.Show.StepAt(0);
            int best = 0;
            foreach (var p in resultTracker.ByRank) { best = Mathf.Max(best, p.Points); }
            bool sumsShown = board.IsSet == false || board.SumsShown;
            bool crowded = board.IsSet && board.Ids.Count > 5;
            for (int i = 0; i < board.Ids.Count; i++)
            {
                string id = board.Ids[i];
                if (board.TryGet(id, out var line) == false || line.FallAge > FallTagSeconds
                    || plankView.TryGetTagPoint(id, out var at) == false)
                {
                    continue;
                }
                tags.Add(new ArcheryPlankTag
                {
                    Id = id, Name = NameOf(id), Color = ColorOf(id), World = at, IsMe = id == gameDataStore.userEntityId,
                    Danger = line.Fallen || (line.Danger && (board.IsSet && scores) == false), Raised = crowded && i % 2 == 1,
                    Value = board.IsSet ? SetValueOf(id, line, scores)
                          : line.Fallen ? "어라?" : scores && line.InShow ? PointText(line.Points) : StepText(line.Count),
                    Loss = scores && sumsShown && line.Losing > 0 ? LossText(line.Losing) : string.Empty,
                    Top = scores && sumsShown && line.InShow && line.Points == best && best > 0,
                });
            }
        }

        //  세트: 낮은 합계부터 하나씩 드러나고("…" → 점수), 벌어지는 동안은 비명, 그다음 남은 칸.
        private string SetValueOf(string id, in ArcheryPlankLine line, bool scores)
        {
            if (line.Fallen) { return "어라?"; }
            if (scores && line.InShow)
            {
                int count = resultTracker.ByRank.Count;
                for (int i = 0; i < count; i++)
                {
                    if (resultTracker.ByRank[i].ShooterId == id)
                    {
                        return board.ShowTime >= ArcheryResultShow.SumAt(count - 1 - i, count) ? PointText(line.Points) : "…";
                    }
                }
            }
            if (line.InShow && line.Loss > 0 && line.SinceStep < 0.45f) { return line.Losing >= 3 ? "쭈우욱!" : "휘청!"; }
            if (board.OnStar && id == board.Star) { return line.SinceStep < 0.95f ? "휘청휘청" : "휴…"; }
            return StepText(line.Count);
        }

        private static readonly string[] shotMarks = { "○○○", "●○○", "●●○", "●●●" };

        //  세트에서 이 라운드에 쏜 화살 수. 돌아온 사람은 그 전에 쏜 화살을 못 봤으므로 화살통에서 센다.
        private int ShotsOf(string id, int round)
        {
            var quiver = entityRegistry.Get(id)?.Get<ArcheryQuiver>();
            return quiver != null && quiver.RefilledWave == round ? course.ArrowsPerStand - quiver.Remaining : 0;
        }

        private string ShotMark(string id, int round, in ArcheryPlankLine line)
        {
            if (line.Fallen || round < 0) { return string.Empty; }
            if (board.IsSet == false) { return board.Showing == false && revealView.HasShot(id, round) ? "쐈음" : string.Empty; }
            int shot = ShotsOf(id, round), all = course.ArrowsPerStand;
            return all == 3 ? shotMarks[Mathf.Min(shot, 3)] : $"{shot}/{all}";
        }

        //  많이 남은 사람부터. 같으면 내가 위, 그다음은 명단 순서.
        private void UpdateRows(int round)
        {
            rows.Clear();
            foreach (var id in board.Ids)
            {
                if (board.TryGet(id, out var line) == false) { continue; }
                var row = new ArcheryPlankRow
                {
                    Id = id, Name = NameOf(id), Color = ColorOf(id), Steps = line.Count, Out = line.Fallen, Low = line.Danger, Hurt = line.SinceStep < HurtSeconds,
                    IsMe = id == gameDataStore.userEntityId,
                    Shot = ShotMark(id, round, line),
                };
                int at = rows.Count;
                while (at > 0 && (rows[at - 1].Steps < row.Steps || (rows[at - 1].Steps == row.Steps && row.IsMe))) { at--; }
                rows.Insert(at, row);
            }
        }

        private Color ColorOf(string id) => ArcheryPlankColors.Of(board.Ids, id, gameDataStore.userEntityId);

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

        private void OnStepped(int index)
        {
            if (board.IsTenPush(index)) { tenPushedAt = now; }
            else if (board.IsStepping(gameDataStore.userEntityId, index)) { steppedAt = now; }
        }

        private void OnSplashed(string id)
        {
            if (id == gameDataStore.userEntityId) { splashedAt = now; }
        }

        private void OnDecided(string champion)
        {
            if (champion == null)
            {
                Say(board.Wipeout ? "모두 바다로 풍덩!" : "비겼어요!", 3f);
                return;
            }
            Say(champion == gameDataStore.userEntityId ? "우승! 마지막까지 버텼어요" : $"{NameOf(champion)} 우승!", 3f);
            if (feel.winnerCutIn == false)
            {
                return;
            }
            cutInAt = now;
            CutInShout = ArcheryGrandTitles.SurvivorShout;
            CutInName = ArcheryGrandTitles.SurvivorName(n => UnityEngine.Random.Range(0, n));
            var colors = ChibiLookApplier.ColorsFor(entityRegistry.Get(champion)?.Get<PlayerLook>(), null, appearanceCatalog);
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

        /// <summary>
        /// 나면 "나", 남은 몸에 룩(표시 이름)이 있으면 그 이름, 없으면 "{n}P". 번호는 <b>엔티티 id 서수 순서</b>로
        /// 매긴다(나 포함) — 어느 클라에서 봐도 같은 사람이 같은 번호이고, 서 있는 순서와도 같다.
        /// </summary>
        private string NameOf(string entityId)
        {
            FillRoster();
            if (shortNames.TryGetValue(entityId, out var name) == false)
            {
                const string suffix = " 선수";
                name = entityId == gameDataStore.userEntityId ? "나" : ArcheryShootOffResultLayout.NameOf(entityRegistry, roster, entityId);
                if (name.EndsWith(suffix)) { name = name.Substring(0, name.Length - suffix.Length); }
                shortNames[entityId] = name;
            }
            return name;
        }

        public void Dispose()
        {
            if (freeze != null)
            {
                freeze.Weight = 0f;
            }
            board.Stepped -= OnStepped;
            board.Splashed -= OnSplashed;
            board.Decided -= OnDecided;
            if (cameraController != null)
            {
                cameraController.ShakeRollDegrees = 0f;
            }
        }
    }
}
