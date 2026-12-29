using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 몸마다 머리 위에 이름 한 줄 + 위험도 "N%" + 배지(많아야 2개)를 띄우고 몸 가장자리 빛도 위험도 색으로 물들인다.
    /// 넉백 판에서는 공용 이름표(CharacterNameplate)를 끄고 이것 하나만 쓴다 — 레벨·띠·칭호 없이 브롤스타즈처럼 간단히.
    /// 내 이름은 초록색이다. 규칙은 <see cref="KnockbackHeadDisplay"/>.
    /// 월드 공간 UI 패널 — 화면을 보는 방향으로 세우고 거리에 비례해 키워 화면에서 크기가 일정하다.
    /// 값은 몸의 KnockbackBody.DamagePercent다: 남은 서버 스냅이 쓰고, 나는 예측한 뒤 서버 결과로 보정된다.
    /// </summary>
    public class KnockbackDamageLabel : IStartable, System.IDisposable
    {
        private const string PanelSettingsResource = "UI/WorldSpaceNameplatePanelSettings";
        private const string UxmlResource = "UI/KnockbackDamageLabel";
        private static readonly Vector3 HeadOffset = new Vector3(0f, 2.5f, 0f);
        /// <summary>라벨 크기 = 카메라 거리 × 이 값 — 화면에서 크기가 일정하다.</summary>
        public const float ScreenSizeFactor = 0.075f;

        public const int YellowAt = 50;
        public const int OrangeAt = 100;
        public const int RedAt = 150;
        public const int HotAt = 150;
        /// <summary>뜨거운 구간(150 이상) 숫자 뒤 빨간 빛이 한 번 오르내리는 시간.</summary>
        public const float HotPulseSeconds = 1.2f;
        /// <summary>뜨거운 구간 빨간 빛의 번짐(px). 글꼴 여백이 이만큼 담아야 가장자리가 잘리지 않는다.</summary>
        public const float HotGlowBlur = 14f;
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int RimStrengthId = Shader.PropertyToID("_RimStrength");

        public static readonly Color YellowColor = KnockbackTheme.Hex(0xFFD23F);
        public static readonly Color OrangeColor = KnockbackTheme.Hex(0xFF8A1F);
        public static readonly Color RedColor = KnockbackTheme.Hex(0xFF3B30);

        internal class Entry
        {
            public GameObject go;
            public Label name;
            public Label label;
            public VisualElement badgeRow;
            public readonly List<KnockbackHeadBadge> shownBadges = new List<KnockbackHeadBadge>();
            public string shownName;
            public Color shownNameColor;
            public string shownRawName;
            public int shownPercent = int.MinValue;
            public Renderer[] bodyRenderers;
            public Color[] baseRimColors;
            public float[] baseRimStrengths;
            public GameObject bodyOwner;
            public float appliedTint = -1f;
        }

        private readonly ActorRegistry actors;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly KnockbackClientState state;
        private readonly IGameDataStore gameDataStore;
        private readonly MatchLineupState lineup;
        private readonly EntityRenderClock renderClock;
        private readonly KnockbackConfig config;

        private readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
        private readonly List<string> gone = new List<string>();
        private readonly List<KnockbackHeadBadge> badgeScratch = new List<KnockbackHeadBadge>(KnockbackHeadDisplay.MaxBadges + 1);
        private PanelSettings panelSettings;
        private VisualTreeAsset uxml;
        private Camera camera;
        private KnockbackLateUpdateDriver driver;
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();

        public KnockbackDamageLabel(ActorRegistry actors, GameFramework.World.EntityRegistry entityRegistry, KnockbackClientState state,
                                    IGameDataStore gameDataStore, MatchLineupState lineup, EntityRenderClock renderClock, KnockbackConfig config)
        {
            this.config = config;
            this.renderClock = renderClock;
            this.lineup = lineup;
            this.gameDataStore = gameDataStore;
            this.actors = actors;
            this.entityRegistry = entityRegistry;
            this.state = state;
        }

        /// <summary>위험도 색(HUD 2단계 시안): 0~49 흰색, 50 노랑, 100 주황, 150 이상 빨강 — 계단이라 단계가 또렷이 읽힌다. HUD·몸·머리 위 숫자가 같이 쓴다.</summary>
        public static Color ColorFor(int percent)
        {
            if (percent >= RedAt) return RedColor;
            if (percent >= OrangeAt) return OrangeColor;
            if (percent >= YellowAt) return YellowColor;
            return Color.white;
        }

        /// <summary>한계까지 이만큼 남으면 숫자가 "250/300"으로 바뀌고 깜박인다.</summary>
        public const int LimitWarnMargin = 50;
        private const float LimitBlinkSeconds = 0.4f;

        public static bool NearLimit(int percent, int limit) => limit > 0 && percent >= limit - LimitWarnMargin;

        public static string TextFor(int percent, int limit)
            => NearLimit(percent, limit) ? $"{Mathf.Min(percent, limit)}/{limit}" : percent + "%";

        /// <summary>깜박여도 숫자는 늘 읽힌다 — 빨강과 흰색을 오갈 뿐 사라지지 않는다.</summary>
        public static Color LimitBlinkColor(float time)
            => Mathf.Repeat(time, LimitBlinkSeconds) < LimitBlinkSeconds * 0.5f ? Color.white : RedColor;

        /// <summary>150 이상: 숫자는 그대로 두고 뒤에 빨간 빛이 천천히 오르내린다(깜박임은 읽기 어려워 버렸다).</summary>
        public static bool IsHot(int percent) => percent >= HotAt;

        /// <summary>뜨거운 구간 빨간 빛의 세기(0.25~0.95). 꺼지지 않는다.</summary>
        public static float HotGlowAlpha(float time) => 0.6f + 0.35f * Mathf.Sin(time / HotPulseSeconds * Mathf.PI * 2f);

        /// <summary>몸 가장자리 빛을 원래 값에서 위험도 색으로 얼마나 옮길지(0이면 원래 그대로, 150 이상 1).</summary>
        public static float BodyTintAmount(int percent) => Mathf.Clamp01(percent / (float)RedAt);

        // 몸(보간기 0)과 카메라(3000)가 다 움직인 뒤에 놓아야 한 프레임 늦어 떨리지 않는다.
        public void Start()
        {
            driver = KnockbackLateUpdateDriver.Create("KnockbackDamageLabelDriver", Place);
        }

        private void Place()
        {
            if (camera == null)
            {
                camera = Camera.main;
                if (camera == null) return;
            }
            if (panelSettings == null)
            {
                panelSettings = Resources.Load<PanelSettings>(PanelSettingsResource);
                uxml = Resources.Load<VisualTreeAsset>(UxmlResource);
                if (panelSettings == null || uxml == null)
                {
                    return;   // 리소스가 없으면 라벨만 못 띄운다 — 게임은 계속된다
                }
            }

            string myId = gameDataStore?.userEntityId;
            int myTeam = state.TeamCount >= 2 ? state.MyTeamOf(myId, gameDataStore?.formerEntityId) : 0;
            float now = Time.unscaledTime;
            foreach (var actor in actors.All)
            {
                string id = actor.entityId;
                var model = actor.visualGameObject;
                bool eliminated = state.IsEliminated(id);
                if (!entries.TryGetValue(id, out var entry))
                {
                    if (model == null || eliminated) continue;
                    entry = Create(id, panelSettings, uxml);
                    entries[id] = entry;
                }

                bool visible = model != null && !eliminated && !lineup.Active;
                SetVisible(entry, visible);
                if (!visible) continue;

                var worldEntity = entityRegistry.Get(id);
                int percent = worldEntity?.Get<KnockbackBody>()?.DamagePercent ?? 0;
                if (percent != entry.shownPercent)
                {
                    bool wasHot = IsHot(entry.shownPercent);
                    entry.shownPercent = percent;
                    entry.label.text = TextFor(percent, config.DangerLimit);
                    entry.label.style.color = ColorFor(percent);
                    if (wasHot && !IsHot(percent)) entry.label.style.textShadow = HotShadow(percent, now);
                }
                if (IsHot(percent)) entry.label.style.textShadow = HotShadow(percent, now);
                if (NearLimit(percent, config.DangerLimit)) entry.label.style.color = LimitBlinkColor(now);
                ShowName(entry, id, worldEntity, id == myId, myTeam);
                KnockbackHeadDisplay.FillBadgesOf(worldEntity, badgeScratch, renderClock.TickFor(id));
                ShowBadges(entry, badgeScratch);
                ApplyBodyTint(entry, model, percent);

                var position = model.transform.position + HeadOffset;
                entry.go.transform.position = position;
                // 카메라 회전을 그대로 복사하면 어느 위치에서든 화면과 평행해 글자가 눕지 않는다.
                entry.go.transform.rotation = camera.transform.rotation;
                entry.go.transform.localScale = Vector3.one * (Vector3.Distance(position, camera.transform.position) * ScreenSizeFactor);
            }

            // 몸이 없어진 라벨은 치운다.
            gone.Clear();
            foreach (var pair in entries)
            {
                if (!actors.Contains(pair.Key)) gone.Add(pair.Key);
            }
            for (int i = 0; i < gone.Count; i++)
            {
                if (entries[gone[i]].go != null) Object.Destroy(entries[gone[i]].go);
                entries.Remove(gone[i]);
            }
        }

        /// <summary>150 이상이면 숫자 뒤에 천천히 오르내리는 빨간 빛, 아니면 없음. HUD 숫자도 같이 쓴다.</summary>
        public static StyleTextShadow HotShadow(int percent, float time)
        {
            if (!IsHot(percent)) return new StyleTextShadow(StyleKeyword.Null);
            var glow = RedColor;
            glow.a = HotGlowAlpha(time);
            return new StyleTextShadow(new TextShadow { offset = Vector2.zero, blurRadius = HotGlowBlur, color = glow });
        }

        // 이름 글자는 원래 이름이 바뀔 때만 다시 만든다(매 프레임 자르기·바꾸기 할당 없이).
        private void ShowName(Entry entry, string id, GameFramework.World.Entity worldEntity, bool isMe, int myTeam)
        {
            string raw = worldEntity?.Get<PlayerLook>()?.DisplayName;
            var color = KnockbackHeadDisplay.NameColor(state.TeamCount, myTeam, state.TeamOf(id), isMe);
            bool sameName = entry.shownName != null && (object)raw == entry.shownRawName;
            if (sameName && color == entry.shownNameColor) return;
            string name = sameName ? entry.shownName : KnockbackHeadDisplay.NameFor(raw);
            entry.shownRawName = raw;
            entry.shownName = name;
            entry.shownNameColor = color;
            entry.name.text = name;
            entry.name.style.color = color;
        }

        private static void ShowBadges(Entry entry, List<KnockbackHeadBadge> badges)
        {
            if (Same(entry.shownBadges, badges)) return;
            entry.shownBadges.Clear();
            entry.shownBadges.AddRange(badges);
            entry.badgeRow.Clear();
            foreach (var badge in badges) entry.badgeRow.Add(LOP.UI.KnockbackHeadBadgeView.Create(badge));
        }

        private static bool Same(List<KnockbackHeadBadge> a, List<KnockbackHeadBadge> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // 옷 색이 든 블록을 지우지 않으려고 받아서 가장자리 빛 두 값만 바꿔 다시 넣는다.
        private void ApplyBodyTint(Entry entry, GameObject model, int percent)
        {
            if (entry.bodyOwner != model)
            {
                CacheBody(entry, model);
            }
            if (entry.bodyRenderers.Length == 0) return;
            float tint = BodyTintAmount(percent);
            if (Mathf.Approximately(tint, entry.appliedTint)) return;
            entry.appliedTint = tint;

            var color = ColorFor(percent);
            for (int i = 0; i < entry.bodyRenderers.Length; i++)
            {
                var r = entry.bodyRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetColor(RimColorId, Color.Lerp(entry.baseRimColors[i], color, tint));
                block.SetFloat(RimStrengthId, Mathf.Lerp(entry.baseRimStrengths[i], 1f, tint));
                r.SetPropertyBlock(block);
            }
        }

        //  얼굴 판(LOP/ToonDecal)은 뺀다 — 표정 위에 빛이 번진다.
        private static bool IsBodyShader(Shader shader) =>
            shader != null && (shader.name == "LOP/Toon" || shader.name == "LOP/ToonCharacter");

        private static void CacheBody(Entry entry, GameObject model)
        {
            entry.bodyOwner = model;
            entry.appliedTint = -1f;
            var found = new List<Renderer>();
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                var m = r.sharedMaterial;
                if (m != null && IsBodyShader(m.shader)) found.Add(r);
            }
            entry.bodyRenderers = found.ToArray();
            entry.baseRimColors = new Color[found.Count];
            entry.baseRimStrengths = new float[found.Count];
            for (int i = 0; i < found.Count; i++)
            {
                var m = found[i].sharedMaterial;
                entry.baseRimColors[i] = m.GetColor(RimColorId);
                entry.baseRimStrengths[i] = m.GetFloat(RimStrengthId);
            }
        }

        internal static Entry Create(string id, PanelSettings panelSettings, VisualTreeAsset uxml)
        {
            // 패널 값을 정한 뒤 OnEnable이 패널을 만들도록 꺼 둔 채 구성하고 켠다.
            var go = new GameObject($"KnockbackDamage_{id}");
            go.SetActive(false);
            var document = go.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            document.visualTreeAsset = uxml;
            document.worldSpaceSize = new Vector2(320f, 110f);   // 이름 8자(35px)가 잘리지 않는 너비. 높이는 그대로(늘리면 라벨 밑단이 머리 쪽으로 내려온다)
            go.SetActive(true);
            var entry = new Entry { go = go };
            Bind(entry);
            return entry;
        }

        internal static void SetVisible(Entry entry, bool visible)
        {
            if (entry.go.activeSelf == visible) return;
            entry.go.SetActive(visible);
            if (visible) Bind(entry);
        }

        //  UIDocument는 껐다 켤 때마다 글자를 새로 만든다 — 다시 찾고, 적어 둔 값을 비워 전부 다시 쓰게 한다.
        private static void Bind(Entry entry)
        {
            var root = entry.go.GetComponent<UIDocument>().rootVisualElement;
            entry.name = root.Q<Label>("name-text");
            entry.label = root.Q<Label>("percent-text");
            entry.badgeRow = root.Q<VisualElement>("badge-row");
            entry.shownPercent = int.MinValue;
            entry.shownName = null;
            entry.shownRawName = null;
            entry.shownBadges.Clear();
        }

        public void Dispose()
        {
            if (driver != null) Object.Destroy(driver.gameObject);
            foreach (var entry in entries.Values)
            {
                if (entry.go != null) Object.Destroy(entry.go);
            }
            entries.Clear();
        }
    }
}
