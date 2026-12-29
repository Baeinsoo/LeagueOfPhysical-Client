using System;
using System.Collections.Generic;
using R3;
using UnityEngine;

namespace LOP.UI
{
    /// <summary>
    /// 넉백 판 정보 표시: 남은 사람, 원 안내 문구, 내 위험도 %.
    /// 시간 흐름은 <see cref="Tick"/>이 만든다 — 화면(View)이 매 프레임 불러 준다.
    /// </summary>
    public class KnockbackHudViewModel : IDisposable
    {
        private readonly GameFramework.Runner.IRunner runner;
        private readonly KnockbackWorld world;
        private readonly KnockbackConfig config;
        private readonly KnockbackClientState state;
        private readonly IGameDataStore gameDataStore;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly KnockbackKoBroadcaster koBroadcaster;

        private const float KoLineSeconds = 3f;
        private readonly KnockbackKoLines koLines = new KnockbackKoLines();
        private readonly ReactiveProperty<string> koText = new ReactiveProperty<string>("");
        private readonly ReactiveProperty<string> finishText = new ReactiveProperty<string>("");

        /// <summary>중계 자막. 새 줄이 위, 줄바꿈으로 이어 붙인 색 글자(rich text).</summary>
        public ReadOnlyReactiveProperty<string> KoText => koText;
        public ReadOnlyReactiveProperty<string> FinishText => finishText;

        private readonly ReactiveProperty<string> aliveText = new ReactiveProperty<string>("");
        private readonly KnockbackTheme theme;
        private readonly ReactiveProperty<KnockbackZoneStatus> zoneStatus = new ReactiveProperty<KnockbackZoneStatus>(default);
        private readonly ReactiveProperty<string> myDamageText = new ReactiveProperty<string>("");
        private readonly ReactiveProperty<Color> myDamageColor = new ReactiveProperty<Color>(Color.white);
        private readonly ReactiveProperty<int> myDamagePercent = new ReactiveProperty<int>(-1);
        private readonly Subject<Unit> myHit = new Subject<Unit>();
        private readonly KnockbackHitShake hitShake = new KnockbackHitShake();

        /// <summary>중계판 남은 사람 숫자(rich text — 팀전은 우리 팀 수가 하늘색).</summary>
        public ReadOnlyReactiveProperty<string> AliveText => aliveText;
        /// <summary>중계판 원 상태: 글자·색 단계·남은 시간 막대.</summary>
        public ReadOnlyReactiveProperty<KnockbackZoneStatus> ZoneStatus => zoneStatus;
        /// <summary>내 위험도(몸이 없으면 -1). 150 이상의 빨간 빛을 그릴 때 쓴다.</summary>
        public ReadOnlyReactiveProperty<int> MyDamagePercent => myDamagePercent;
        /// <summary>내 위험도가 오를 때마다(맞았을 때) 한 번 — 숫자를 흔든다.</summary>
        public Observable<Unit> MyHit => myHit;

        /// <summary>내 몸이 없으면(탈락·관전) 빈 글자.</summary>
        public ReadOnlyReactiveProperty<string> MyDamageText => myDamageText;
        public ReadOnlyReactiveProperty<Color> MyDamageColor => myDamageColor;

        private readonly ReactiveProperty<string> rosterText = new ReactiveProperty<string>("");
        /// <summary>남은 사람 점(살아 있으면 색, 떨어지면 회색).</summary>
        public ReadOnlyReactiveProperty<string> RosterText => rosterText;

        private static readonly Color OutColor = new Color(0.45f, 0.45f, 0.5f);

        /// <summary>사람마다 점 하나. 팀전은 팀 색, 개인전은 흰색, 탈락은 회색.</summary>
        public static string RosterTextFor(IReadOnlyList<KoPlayer> players, int teamCount, int myTeam)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var p in players)
            {
                Color c = p.EliminatedTick >= 0 ? OutColor
                    : teamCount >= 2 ? (KnockbackTeamRingView.RingColor(myTeam, p.Team) ?? Color.white) : Color.white;
                sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(c)).Append(">●</color>");
            }
            return sb.ToString();
        }

        private void OnStateChanged()
        {
            int team = state.TeamCount >= 2 ? state.MyTeamOf(gameDataStore?.userEntityId, gameDataStore?.formerEntityId) : 0;
            rosterText.Value = RosterTextFor(state.SnapshotKoPlayers(), state.TeamCount, team);
        }

        private readonly ReactiveProperty<IReadOnlyList<KnockbackItemSlot>> itemSlots
            = new ReactiveProperty<IReadOnlyList<KnockbackItemSlot>>(Array.Empty<KnockbackItemSlot>());
        private readonly List<KnockbackItemSlot> slotScratch = new List<KnockbackItemSlot>();
        private readonly KnockbackHudMotion.SlotTracker slotTracker = new KnockbackHudMotion.SlotTracker();

        /// <summary>마지막으로 나간 <see cref="ItemSlots"/>의 칸마다 무엇이 바뀌었나(튀는 움직임용). 같은 순서·길이.</summary>
        public IReadOnlyList<KnockbackHudMotion.SlotChange> ItemSlotChanges { get; private set; }
            = Array.Empty<KnockbackHudMotion.SlotChange>();

        /// <summary>아이템 맵에서만 스탯 점·스킬 이름을 보인다.</summary>
        public bool StatsVisible => config.ItemsEnabled;

        private readonly KnockbackScreenGlow glow;
        private readonly KnockbackFxSource fxSource;
        private readonly ReactiveProperty<float> hurtGlow = new ReactiveProperty<float>(0f);
        private readonly ReactiveProperty<float> heatGlow = new ReactiveProperty<float>(0f);
        /// <summary>내가 맞았을 때 빨간 둘레 불투명도.</summary>
        public ReadOnlyReactiveProperty<float> HurtGlow => hurtGlow;
        /// <summary>위험 칸 위에 있는 동안 테마 둘레 불투명도.</summary>
        public ReadOnlyReactiveProperty<float> HeatGlow => heatGlow;
        public KnockbackThemeKind ThemeKind => theme.Kind;
        /// <summary>내가 가진 아이템 칸(오른쪽 위). 바뀔 때만 새 목록이 나간다.</summary>
        public ReadOnlyReactiveProperty<IReadOnlyList<KnockbackItemSlot>> ItemSlots => itemSlots;

        /// <summary>스탯 점 세 줄과 스킬 이름. 몸이 없으면 모두 빈 칸·빈 글자.</summary>
        /// <summary>가진 아이템 칸 — 속도·사거리·탄·왕주먹·스킬 순, 없는 것은 뺀다.</summary>
        public static List<KnockbackItemSlot> SlotsOf(KnockbackLoadout loadout, KnockbackSkill skill, bool rapidOn = false)
        {
            var slots = new List<KnockbackItemSlot>();
            FillSlots(loadout, skill, rapidOn, slots);
            return slots;
        }

        private static void FillSlots(KnockbackLoadout loadout, KnockbackSkill skill, bool rapidOn, List<KnockbackItemSlot> into)
        {
            into.Clear();
            if (loadout != null)
            {
                if (loadout.SpeedLevel > 0)
                    into.Add(new KnockbackItemSlot(KnockbackItemKind.Speed, loadout.SpeedLevel, KnockbackLoadout.MaxSpeedLevel));
                if (loadout.RangeLevel > 0)
                    into.Add(new KnockbackItemSlot(KnockbackItemKind.Range, loadout.RangeLevel, KnockbackLoadout.MaxRangeLevel));
                if (loadout.AmmoBonus > 0)
                    into.Add(new KnockbackItemSlot(KnockbackItemKind.Ammo, loadout.AmmoBonus, KnockbackLoadout.MaxAmmoBonus));
                if (loadout.GloveLevel > 0)
                    into.Add(new KnockbackItemSlot(KnockbackItemKind.Glove, loadout.GloveLevel, KnockbackLoadout.MaxGloveLevel));
            }
            if (skill == KnockbackSkill.Bomb) into.Add(new KnockbackItemSlot(KnockbackItemKind.Bomb, 1, 1));
            else if (skill == KnockbackSkill.Spread) into.Add(new KnockbackItemSlot(KnockbackItemKind.Spread, 1, 1));
            else if (skill == KnockbackSkill.Shield) into.Add(new KnockbackItemSlot(KnockbackItemKind.Shield, 1, 1));
            //  속사는 쓴 뒤에도 빨라져 있는 동안 남겨 둔다 — 언제 끝나는지 보이게.
            if (skill == KnockbackSkill.Rapid || rapidOn) into.Add(new KnockbackItemSlot(KnockbackItemKind.Rapid, 1, 1));
        }

        public KnockbackHudViewModel(GameFramework.Runner.IRunner runner, KnockbackWorld world, KnockbackConfig config,
                                     KnockbackClientState state, IGameDataStore gameDataStore,
                                     GameFramework.World.EntityRegistry entityRegistry,
                                     KnockbackKoBroadcaster koBroadcaster, KnockbackTheme theme, KnockbackScreenGlow glow,
                                     KnockbackFxSource fxSource, KnockbackOffscreenMarkers offscreen)
        {
            this.offscreen = offscreen;
            this.fxSource = fxSource;
            fxSource.Fx += OnFx;
            state.Changed += OnStateChanged;
            this.theme = theme;
            this.glow = glow;
            this.runner = runner;
            this.world = world;
            this.config = config;
            this.state = state;
            this.gameDataStore = gameDataStore;
            this.entityRegistry = entityRegistry;
            this.koBroadcaster = koBroadcaster;
            koBroadcaster.Ko += OnKo;
            koBroadcaster.Finished += OnFinished;
        }

        private void OnFinished(Vector3? _)
        {
            finished = true;
            spectateAt = -1f;
            finishText.Value = "경기 종료!";
        }

        private void OnKo(KoAnnouncement a)
        {
            //  내가 날렸으면 같은 자리에 큰 글자가 뜬다(KnockbackKoJuice) — 그동안 자막은 비켜 있는다.
            if (KnockbackKoJuice.ReactTo(a).BigWord != null) koLines.Hide(Time.unscaledTime, KnockbackKoJuice.BigWordSeconds);
            AddLine(KoLine(a, theme.Kind), KoLineSeconds);
            if (a.VictimIsMe && !finished)
            {
                spectateAt = Time.unscaledTime + SpectateDelay;
                spectateText = SpectateTextFor(knockedByOther: a.KillerName != null);
            }
        }

        private void OnFx(KnockbackFx fx)
        {
            if (fx.Kind == KnockbackFxKind.ZoneRevealed) AddLine(RevealBanner(theme.Kind, fx.LastZone), RevealSeconds);
        }

        public const float RevealSeconds = 3f;
        public const float SpectateDelay = 1.3f;
        public const string SpectateText = "관전 중 — 나를 떨어뜨린 선수를 따라갑니다";
        public const string SpectateSelfText = "관전 중 — 남은 선수를 따라갑니다";
        private string spectateText = SpectateText;

        /// <summary>스스로 떨어졌으면(떨어뜨린 사람 없음) 누구를 탓하는 말을 쓰지 않는다.</summary>
        public static string SpectateTextFor(bool knockedByOther) => knockedByOther ? SpectateText : SpectateSelfText;
        private float spectateAt = -1f;
        private bool finished;

        /// <summary>원 공개 띠(시안 ban·banLast).</summary>
        public static string RevealBanner(KnockbackThemeKind kind, bool last)
        {
            switch (kind)
            {
                case KnockbackThemeKind.Arcade: return last ? "마지막 원 — 무대 불이 다 꺼진다" : "다음 원 공개 — 6초 뒤 바깥 불이 꺼진다";
                case KnockbackThemeKind.Lava: return last ? "마지막 원 — 전부 용암이 된다" : "다음 원 공개 — 6초 뒤 용암이 차오른다";
                default: return last ? "마지막 원" : "다음 원 공개 — 6초 뒤 원이 줄어든다";
            }
        }

        private void AddLine(string text, float seconds)
        {
            koLines.Add(text, Time.unscaledTime, seconds);
            koText.Value = koLines.TextAt(Time.unscaledTime);
        }

        public const string CrateNoticeText = "보급 상자! 주우면 다음 탄이 충격파 폭탄";
        private const float CrateNoticeSeconds = 5f;
        private bool crateAnnounced;

        public static string CrackNoticeText(int hitsToCollapse) => $"금 간 바닥 — 사거리 끝 탄 {hitsToCollapse}발이면 칸이 무너진다";
        private const float CrackNoticeSeconds = 12f;
        private bool crackAnnounced;

        /// <summary>금 가는 바닥 맵에서 처음 한 번만 안내한다.</summary>
        public static bool ShouldAnnounceCrack(bool alreadyAnnounced, bool crackEnabled) => crackEnabled && !alreadyAnnounced;

        /// <summary>첫 상자가 예고될 때 한 번만 안내한다.</summary>
        public static bool ShouldAnnounceCrate(bool alreadyAnnounced, bool crateExists) => crateExists && !alreadyAnnounced;

        /// <summary>문장에 팀 색을 입힌다. 이름 속 꺾쇠는 rich text로 읽히지 않게 뺀다.</summary>
        public static string KoLine(KoAnnouncement a, KnockbackThemeKind kind = KnockbackThemeKind.Plain)
        {
            string line = KnockbackKoFeed.Line(
                a.KillerName == null ? null : Colorize(a.KillerName, a.KillerColor),
                Colorize(a.VictimName, a.VictimColor), a.Chain, a.Streak, KnockbackKoFeed.SelfPlace(kind), a.LimitOut);
            //  내가 날렸거나 떨어진 줄은 금빛 바탕(시안 .ko.mine).
            return a.KillerIsMe || a.VictimIsMe ? $"<mark=#FFC94A66>{line}</mark>" : line;
        }

        private static string Colorize(string name, Color? color)
        {
            string safe = name.Replace("<", "").Replace(">", "");
            return color.HasValue ? $"<color=#{ColorUtility.ToHtmlStringRGB(color.Value)}>{safe}</color>" : safe;
        }

        /// <summary>
        /// 원 안내 문구. 정수 틱 하나로 정한다. 다음 단계 공개는 앞 단계 축소가 끝나는 순간이라 단계 사이에 빈 틈은 없다.
        /// </summary>
        public static string ZoneTextFor(IReadOnlyList<ZoneStage> stages, long tick, float interval,
                                         long firstRevealTick, int lastStageIndex, bool hazardEdge = false,
                                         KnockbackZoneWords words = null)
        {
            words ??= KnockbackZoneWords.Plain;
            ZoneStage? latest = null;
            for (int i = stages.Count - 1; i >= 0; i--)
            {
                if (stages[i].revealTick <= tick) { latest = stages[i]; break; }
            }
            if (latest == null)
            {
                if (firstRevealTick == long.MaxValue) return "";
                return SecondsText(words.BeforeFirstReveal, SecondsLeft(firstRevealTick - tick, interval));
            }
            var s = latest.Value;
            if (tick < s.shrinkStartTick) return SecondsText(words.BeforeShrink, SecondsLeft(s.shrinkStartTick - tick, interval));
            if (s.index >= lastStageIndex && lastStageIndex > 0)
            {
                if (!hazardEdge) return "마지막 원";
                // 마지막 축소가 끝난 뒤에는 바닥이 바깥부터 무너진다(서든데스).
                if (tick >= s.shrinkEndTick) return words.SuddenDeath;
                // 반지름이 0까지 가는 축소 중일 때만 "전부"가 사실이다.
                if (s.toRadius <= 0f) return words.LastAll;
            }
            // 축소가 끝나도 다음 단계 메시지가 오기 전 한두 틱은 같은 문구 — 깜박이지 않게.
            return hazardEdge ? words.Shrinking : "원이 줄어듭니다 — 바깥 칸이 무너져요";
        }

        public static KnockbackZoneStatus ZoneStatusFor(IReadOnlyList<ZoneStage> stages, long tick, float interval, long gameplayStartTick,
                                                        long firstRevealTick, int lastStageIndex, bool hazardEdge = false,
                                                        KnockbackZoneWords words = null)
        {
            string text = ZoneTextFor(stages, tick, interval, firstRevealTick, lastStageIndex, hazardEdge, words);
            ZoneStage? latest = null;
            for (int i = stages.Count - 1; i >= 0; i--)
            {
                if (stages[i].revealTick <= tick) { latest = stages[i]; break; }
            }
            if (latest == null)
            {
                if (firstRevealTick == long.MaxValue) return new KnockbackZoneStatus(text, KnockbackZoneTone.Calm, 0f);
                return new KnockbackZoneStatus(text, KnockbackZoneTone.Calm, Share(firstRevealTick - tick, firstRevealTick - gameplayStartTick));
            }
            var s = latest.Value;
            if (tick < s.shrinkStartTick)
                return new KnockbackZoneStatus(text, KnockbackZoneTone.Calm, Share(s.shrinkStartTick - tick, s.shrinkStartTick - s.revealTick));
            bool last = s.index >= lastStageIndex && lastStageIndex > 0;
            if (tick >= s.shrinkEndTick)
                return new KnockbackZoneStatus(text, last ? KnockbackZoneTone.Final : KnockbackZoneTone.Shrinking, last ? 1f : 0f);
            return new KnockbackZoneStatus(text, last ? KnockbackZoneTone.Final : KnockbackZoneTone.Shrinking,
                                           Share(s.shrinkEndTick - tick, s.shrinkEndTick - s.shrinkStartTick));
        }

        private static float Share(long left, long total) => total <= 0 ? 0f : Mathf.Clamp01(left / (float)total);

        public static Color ZoneToneColor(KnockbackZoneTone tone)
            => tone == KnockbackZoneTone.Final ? KnockbackDamageLabel.RedColor
             : tone == KnockbackZoneTone.Shrinking ? KnockbackDamageLabel.OrangeColor
             : Color.white;

        /// <summary>맞았나 — 위험도가 올랐을 때만. 몸이 처음 생길 때(이전 -1)와 0으로 돌아갈 때는 아니다.</summary>
        /// <summary>위험 지대는 0.1초마다 +1씩 올린다 — 그보다 크게 한 번에 오를 때만 맞은 것으로 본다.</summary>
        public const int HitJumpMin = 5;

        public static bool IsHit(int previousPercent, int percent) => previousPercent >= 0 && percent - previousPercent >= HitJumpMin;

        // "N초" 문구는 1초에 한 번만 바뀐다 — 같은 (문구, 초)면 만들어 둔 글자를 다시 써서 매 프레임 할당하지 않는다.
        private static readonly Dictionary<(string, int), string> secondsTexts = new Dictionary<(string, int), string>();

        private static string SecondsText(string format, int seconds)
        {
            if (!secondsTexts.TryGetValue((format, seconds), out var text))
            {
                if (secondsTexts.Count > 512) secondsTexts.Clear();
                text = string.Format(format, seconds);
                secondsTexts[(format, seconds)] = text;
            }
            return text;
        }

        private static int SecondsLeft(long ticks, float interval)
            => Mathf.Max(0, Mathf.CeilToInt(ticks * interval - 1e-4f));

        /// <summary>첫 원이 공개될 틱. 판이 아직 시작하지 않았으면 long.MaxValue. 서버 KnockbackZoneSystem과 같은 정의.</summary>
        private long FirstRevealTick(double interval)
        {
            long start = world.GameplayStartTick;
            return start == long.MaxValue
                ? long.MaxValue
                : start + (long)System.Math.Ceiling(config.ZoneFirstRevealSeconds / interval);
        }

        /// <summary>중계판 사람 아이콘 옆 숫자. 개인전은 남은 사람 수, 팀전은 "우리 팀 : 상대"(우리 팀 수만 하늘색).</summary>
        public static string AliveNumberText(int myTeam, int alive, int mine, int theirs)
        {
            if (myTeam == 0) return alive < 0 ? "" : alive.ToString();
            return $"<color=#{ColorUtility.ToHtmlStringRGB(LOP.KnockbackHeadDisplay.AllyColor)}>{mine}</color> : {theirs}";
        }

        private string AliveTextNow()
        {
            if (state.PlayerCount == 0) return "";
            int team = state.TeamCount >= 2 ? state.MyTeamOf(gameDataStore?.userEntityId, gameDataStore?.formerEntityId) : 0;
            return team == 0
                ? AliveNumberText(0, state.AliveCount, 0, 0)
                : AliveNumberText(team, state.AliveCount, state.AliveCountOfTeam(team), state.AliveCountOfOtherTeams(team));
        }

        private readonly KnockbackOffscreenMarkers offscreen;

        /// <summary>화면 밖 선수 화살표(매 프레임 Tick에서 새로 잰다).</summary>
        public System.Collections.Generic.IReadOnlyList<KnockbackOffscreenMarker> OffscreenMarkers => offscreen.Current;

        public void Tick()
        {
            offscreen.Refresh();
            hurtGlow.Value = glow.Hurt(Time.unscaledTime);
            if (rosterText.Value.Length == 0) OnStateChanged();
            if (spectateAt >= 0f && Time.unscaledTime >= spectateAt)
            {
                spectateAt = -1f;
                AddLine(spectateText, RevealSeconds);
            }
            heatGlow.Value = glow.Heat;
            koText.Value = koLines.TextAt(Time.unscaledTime);

            if (ShouldAnnounceCrate(crateAnnounced, state.Crate.HasValue))
            {
                crateAnnounced = true;
                AddLine(CrateNoticeText, CrateNoticeSeconds);
            }

            if (ShouldAnnounceCrack(crackAnnounced, config.CrackEnabled))
            {
                crackAnnounced = true;
                AddLine(CrackNoticeText(config.CrackHitsToCollapse), CrackNoticeSeconds);
            }

            aliveText.Value = AliveTextNow();

            var tickUpdater = runner?.tickUpdater;
            if (tickUpdater != null && tickUpdater.interval > 0d)
            {
                double interval = tickUpdater.interval;
                double renderTick = (tickUpdater.elapsedTime - interval) / interval;
                zoneStatus.Value = ZoneStatusFor(state.ZoneStages, (long)System.Math.Floor(renderTick), (float)interval,
                                                 world.GameplayStartTick, FirstRevealTick(interval), config.ZoneStages.Count,
                                                 config.EdgeMode == 1, theme.Zone);
            }

            string myId = gameDataStore?.userEntityId;
            var myEntity = string.IsNullOrEmpty(myId) ? null : entityRegistry?.Get(myId);
            var myGun = myEntity?.Get<KnockbackGun>();
            bool rapidOn = myGun != null && tickUpdater != null && tickUpdater.tick < myGun.RapidEndTick;
            FillSlots(myEntity?.Get<KnockbackLoadout>(), myGun?.Skill ?? KnockbackSkill.None, rapidOn, slotScratch);
            if (!SameSlots(itemSlots.Value, slotScratch))
            {
                ItemSlotChanges = slotTracker.Changes(slotScratch);
                itemSlots.Value = slotScratch.ToArray();
            }
            slotTracker.Observe(myEntity?.Get<KnockbackLoadout>() != null, slotScratch);

            var body = myEntity?.Get<KnockbackBody>();
            bool flying = body != null && runner?.tickUpdater != null && body.KnockbackEndTick > runner.tickUpdater.tick;
            if (hitShake.Observe(body != null ? myId : null, body?.DamagePercent ?? -1, flying)) myHit.OnNext(Unit.Default);
            if (body == null)
            {
                myDamageText.Value = "";
                myDamagePercent.Value = -1;
                return;
            }
            if (body.DamagePercent != myDamagePercent.Value) myDamageText.Value = $"{body.DamagePercent}%";
            myDamagePercent.Value = body.DamagePercent;
            myDamageColor.Value = KnockbackDamageLabel.ColorFor(body.DamagePercent);
        }

        public void Dispose()
        {
            koBroadcaster.Ko -= OnKo;
            fxSource.Fx -= OnFx;
            state.Changed -= OnStateChanged;
            myDamagePercent.Dispose();
            myHit.Dispose();
            rosterText.Dispose();
            koBroadcaster.Finished -= OnFinished;
            koText.Dispose();
            finishText.Dispose();
            aliveText.Dispose();
            zoneStatus.Dispose();
            myDamageText.Dispose();
            myDamageColor.Dispose();
            itemSlots.Dispose();
        }

        private static bool SameSlots(IReadOnlyList<KnockbackItemSlot> a, List<KnockbackItemSlot> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (!a[i].Equals(b[i])) return false;
            }
            return true;
        }
    }

    public enum KnockbackZoneTone { Calm, Shrinking, Final }

    /// <summary>위쪽 중계판의 원 상태: 글자, 색 단계, 막대(지금 기다리는 구간의 남은 몫 0~1).</summary>
    public readonly struct KnockbackZoneStatus : System.IEquatable<KnockbackZoneStatus>
    {
        public readonly string Text;
        public readonly KnockbackZoneTone Tone;
        public readonly float Remaining01;

        public KnockbackZoneStatus(string text, KnockbackZoneTone tone, float remaining01)
        {
            Text = text;
            Tone = tone;
            Remaining01 = remaining01;
        }

        public bool Equals(KnockbackZoneStatus other)
            => Tone == other.Tone && Remaining01.Equals(other.Remaining01) && string.Equals(Text, other.Text);

        public override bool Equals(object obj) => obj is KnockbackZoneStatus other && Equals(other);

        public override int GetHashCode() => System.HashCode.Combine(Text, Tone, Remaining01);
    }

    /// <summary>오른쪽 위 아이템 칸 하나: 종류와 단계(가득 = Max).</summary>
    public readonly struct KnockbackItemSlot : IEquatable<KnockbackItemSlot>
    {
        public readonly KnockbackItemKind Kind;
        public readonly int Level;
        public readonly int Max;

        public KnockbackItemSlot(KnockbackItemKind kind, int level, int max)
        {
            Kind = kind;
            Level = level;
            Max = max;
        }

        public bool Equals(KnockbackItemSlot other) => Kind == other.Kind && Level == other.Level && Max == other.Max;
        public override bool Equals(object obj) => obj is KnockbackItemSlot o && Equals(o);
        public override int GetHashCode() => ((int)Kind * 31 + Level) * 31 + Max;
    }
}
