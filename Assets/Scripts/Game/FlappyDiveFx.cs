using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 다이브 충전 연출(클라 전용, spec 2026-10-23-flappy-dive-charge §2). 날갯짓을 참고 빠르게 떨어지는 동안
    /// 새 둘레에 하늘색 기운이 감기고 위로 빛줄기가 끌린다 — 남의 새도 보인다. 내 새는 충전음·"대시 1칸!"·박아서 잃을 때 흩어짐.
    /// (둘레 고리 게이지는 10-24 사람 판 "굳이 없어도 된다"로 뺐다 — 게이지는 대시 버튼이 보여 준다.)
    ///
    /// <para><b>판정·게이지와 무관하다.</b> 게이지는 시뮬(<see cref="FlappyDashSystem"/>)이 정한다. 충전 중인지는 시뮬과 같은 문턱으로
    /// 보되, 내 새는 시뮬 속도로, 남의 새는 그림 자리의 세로 속도로 본다(남의 새는 시뮬하지 않는다).</para>
    /// </summary>
    public class FlappyDiveFx : ITickable, System.IDisposable
    {
        private const int StreakCount = 8;
        private const float AuraSize = 2.2f;

        private static readonly Color Cyan = new Color(0.5f, 0.94f, 1f, 1f);
        //  세기 단계 색(10-24 사람 판 "채워지는 정도에 따라 강약·색을 다르게"): 옅은 하늘 → 진한 하늘(최고 낙하). 금빛은 뺐다.
        private static readonly Color LightCyan = new Color(0.78f, 0.97f, 1f, 1f);
        private static readonly Color DeepCyan = new Color(0.22f, 0.78f, 1f, 1f);

        //  깊은 낙하 맵(12-27 사용자 "좋다"): 이어 떨어진 시간으로 하늘 → 노랑 → 주황, 바람 소리가 커지고 음이 계단으로 오른다.
        private static readonly Color HeatSky = new Color(0.56f, 0.9f, 1f, 1f);
        private static readonly Color HeatYellow = new Color(1f, 0.89f, 0.36f, 1f);
        private static readonly Color HeatOrange = new Color(1f, 0.54f, 0.24f, 1f);
        //  남의 새는 그림의 움직임으로 보므로 그림이 한 장 멈칫하면 낙하가 끊긴 것처럼 보인다 — 이만큼(초)은 이어진 것으로 친다.
        private const float RemoteDiveGrace = 0.1f;
        private const float RainbowTurns = 0.9f;     // 무지개가 1초에 도는 바퀴
        private const float RushVolume = 0.12f;
        private const float GainShown = 0.08f;       // 이보다 적게 모은 낙하는 숫자를 안 띄운다(칸)
        private const float GainFull = 0.6f;         // 이만큼 모으면 숫자가 가장 크다(칸)

        private readonly IPlayerContext playerContext;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly FlappyMapRulesField rules;
        private readonly FlappyConfig config;
        private readonly FlappyMoteFeed feed;

        //  다이브 충전음(10-26 사용자: 반짝 차오름이 별로 — 작게, 일반 게이지 차는 소리로): 조용한 사인파가 칸이
        //  찰수록 음이 조금씩 올라간다. 칸이 완성되면 fraction이 되감겨 음이 뚝 떨어지고 그 자리에 완성음(blipClip)이 튄다.
        private const float FillVolumeStep = 0.04f;
        private const float FillVolumeStrengthScale = 0.03f;
        private const float FillVolumeMax = 0.07f;       // 일부러 작게 — "그냥 게이지가 찬다" 정도
        private const float FillFadeRate = 0.6f;
        private const float FillPitchBase = 0.75f;       // 440Hz 클립 기준 330Hz부터
        private const float FillPitchRange = 0.75f;      // ~660Hz까지

        private GameObject root;
        private Sprite glow;
        private Sprite streak;
        private AudioSource sfx;
        private AudioSource fill;
        private AudioClip fillClip;
        private AudioClip blipClip;
        private AudioSource step;
        private AudioClip rushClip;
        private AudioClip stepClip;
        private Sprite ringSprite;
        private Sprite rainbowRingSprite;
        private SpriteRenderer ring;
        private int heatStep;
        private float diveFrom;
        private float diveGain;
        private float diveHeat;      // 이번 낙하의 가장 깊었던 깊이
        private bool diveRainbow;    // 이번 낙하에 무지개 꼬리가 나왔나
        private bool diving;
        private readonly Dictionary<string, Bird> birds = new Dictionary<string, Bird>();
        private readonly Dictionary<string, LOPEntityView> views = new Dictionary<string, LOPEntityView>();
        private float nextScan;
        private float time;
        private int announcedStacks = -1;   // "대시 1칸!"을 띄운 칸 수 — 경계에서 흔들려도 한 번만
        private float lastCharge = -1f;
        private bool wasStunned;
        private readonly List<Scatter> scatters = new List<Scatter>();

        //  박아서 잃은 게이지만큼 새에서 사방으로 흩어지는 알갱이.
        private class Scatter
        {
            public SpriteRenderer Renderer;
            public Vector3 Velocity;
            public float Age, Life;
        }

        //  테스트 seam — 실제로는 씬의 LOPEntityView 그림, 테스트는 가짜를 끼운다.
        internal System.Func<string, UnityEngine.Transform> viewLookup;
        internal float StrengthOf(string entityId) => birds.TryGetValue(entityId, out var b) ? b.Strength : 0f;
        internal float AuraAlphaOf(string entityId) => birds.TryGetValue(entityId, out var b) && b.Aura != null ? b.Aura.color.a : 0f;
        internal Color AuraColorOf(string entityId) => birds.TryGetValue(entityId, out var b) && b.Aura != null ? b.Aura.color : Color.clear;
        internal int ActiveStreaksOf(string entityId) => birds.TryGetValue(entityId, out var b) ? b.ActiveStreaks : 0;
        internal float AuraScaleOf(string entityId) => birds.TryGetValue(entityId, out var b) && b.Aura != null ? b.Aura.transform.localScale.x : 0f;
        internal Vector3 StreakPositionOf(string entityId, int index) => birds[entityId].Streaks[index].transform.position;
        internal int ScatterCount => scatters.Count;
        internal float FillVolume => fill != null ? fill.volume : 0f;   // 테스트 seam — 게이지 차는 소리 크기
        internal float HeatOf(string entityId) => birds.TryGetValue(entityId, out var b) ? b.Heat : 0f;
        internal bool RainbowRing => ring.sprite == rainbowRingSprite;
        internal Color StreakColorOf(string entityId, int index) => birds[entityId].Streaks[index].color;
        internal float FillPitch => fill != null ? fill.pitch : 0f;     // 테스트 seam — 게이지 차는 소리 높이

        private class Bird
        {
            public UnityEngine.Transform View;
            public float LastY;
            public bool HasLast;
            public float RenderVy;
            public float Strength;   // 0 = 충전 안 함, 0.4~1 = 충전 세기
            public float DiveTime;   // 이어 떨어진 시간(초)
            public float NotDiving;  // 낙하가 끊긴 지 얼마나 됐나(초)
            public float Heat;       // 0~1, 깊은 낙하 맵에서만
            public bool Rainbow;     // 가장 깊이 떨어지는 중 — 게이지가 꽉 차도 낙하가 끝날 때까지 이어진다
            public bool Seen;        // 이번 프레임에 그림을 찾았나
            public Color Tint = Cyan; // 지금 색(단계 색으로 부드럽게 옮겨 간다)
            public int ActiveStreaks;
            public SpriteRenderer Aura;
            public SpriteRenderer[] Streaks;
            public float[] Phase;
        }

        public FlappyDiveFx(IPlayerContext playerContext, GameFramework.World.EntityRegistry entityRegistry,
                            FlappyMapRulesField rules, FlappyConfig config, FlappyMoteFeed feed)
        {
            this.playerContext = playerContext;
            this.entityRegistry = entityRegistry;
            this.rules = rules;
            this.config = config;
            this.feed = feed;
            viewLookup = DefaultViewLookup;
        }

        public void Tick()
        {
            Tick(Time.deltaTime);
        }

        internal void Tick(float deltaTime)
        {
            if (rules.DiveCharge == false)
            {
                ClearAll();
                return;
            }
            time += deltaTime;
            EnsureRoot();
            float min = config.MaxFallSpeed * rules.DiveMinFallRatio;
            bool mineSeen = false;
            foreach (var b in birds.Values) { b.Seen = false; }
            foreach (var entity in entityRegistry.All)
            {
                if (entity.Get<EntityKind>()?.Kind != EntityType.Character)
                {
                    continue;
                }
                var view = viewLookup(entity.Id);
                if (view == null)
                {
                    continue;
                }
                if (birds.TryGetValue(entity.Id, out var bird) == false)
                {
                    bird = MakeBird();
                    birds[entity.Id] = bird;
                }
                bird.View = view;
                bird.Seen = true;
                bool mine = entity.Id == playerContext.entityId;
                Vector3 center = view.position + Vector3.up * config.BodyRadius;

                //  충전 세기: 시뮬과 같은 문턱. 내 새는 시뮬 속도, 남의 새는 그림이 움직인 세로 속도(부드럽게).
                if (bird.HasLast && deltaTime > 0f)
                {
                    float vy = (center.y - bird.LastY) / deltaTime;
                    //  스냅 교정·외삽 되돌림으로 그림이 한 프레임에 튀면(최고 낙하의 1.5배 넘게) 속도로 치지 않는다 — 가짜 기운이 깜빡인다.
                    if (Mathf.Abs(vy) <= config.MaxFallSpeed * 1.5f)
                    {
                        bird.RenderVy = Mathf.Lerp(bird.RenderVy, vy, Mathf.Min(1f, deltaTime * 20f));
                    }
                }
                bird.LastY = center.y;
                bird.HasLast = true;
                float fall = mine ? -(entity.Get<GameFramework.World.Velocity>()?.Linear.Y ?? 0f) : -bird.RenderVy;
                bool dashing = (entity.Get<FlappyDash>()?.DashRemaining ?? 0f) > 0f;
                bool stunned = (entity.Get<FlappyStun>()?.StunRemaining ?? 0f) > 0f;   // 남의 새는 스냅이 스턴을 안 채워 늘 false
                //  10-26 사람 판: 게이지가 꽉 차도 다이빙 중엔 기운·빛줄기를 계속 보여준다 — 더 안 차는 것과 "떨어지는 느낌"은 별개다.
                //  소리만 끈다(UpdateMine의 fraction 문턱이 이미 꽉 찼을 때 게이지 차는 소리를 막는다).
                float target = 0f;
                if (dashing == false && stunned == false && fall >= min && config.MaxFallSpeed > min)
                {
                    float k = Mathf.Clamp01((fall - min) / (config.MaxFallSpeed - min));
                    target = 0.4f + 0.6f * k;
                }
                bird.Strength = target;
                bird.NotDiving = target > 0f ? 0f : bird.NotDiving + deltaTime;
                if (target > 0f)
                {
                    bird.DiveTime += deltaTime;
                }
                else if (mine || bird.NotDiving > RemoteDiveGrace)
                {
                    bird.DiveTime = 0f;
                }
                bird.Heat = Deep ? Mathf.Clamp01(bird.DiveTime / rules.DiveRampSeconds) : 0f;
                bird.Rainbow = target > 0f && bird.Heat >= 1f;
                AnimateBird(bird, center, deltaTime);

                if (mine)
                {
                    mineSeen = true;
                    UpdateMine(entity, center, bird, deltaTime);
                }
            }

            //  그림이 사라진 새(퇴장·그림 교체): 기운·빛줄기를 끄고, 엔티티가 없어졌으면 지운다.
            var gone = new List<string>();
            foreach (var pair in birds)
            {
                if (pair.Value.Seen)
                {
                    continue;
                }
                pair.Value.Strength = 0f;
                pair.Value.DiveTime = 0f;
                pair.Value.Heat = 0f;
                FadeOut(pair.Value, deltaTime);
                if (entityRegistry.Get(pair.Key) == null)
                {
                    gone.Add(pair.Key);
                }
            }
            foreach (var id in gone)
            {
                DestroyBird(birds[id]);
                birds.Remove(id);
            }
            AnimateScatters(deltaTime);
            //  내 새가 이번 틱에 안 보였다(퇴장·그림 교체) — UpdateMine을 안 불렀으니 게이지 소리를 직접 끈다.
            if (mineSeen == false)
            {
                FadeFill(deltaTime);
                diving = false;
                lastCharge = -1f;   // 다시 나타나면 처음 보는 게이지부터 센다
                ShowRing(default, 0f, false);
                feed.SetDiveColor(Color.clear);
            }
        }

        private bool Deep => rules.DiveRampSeconds > 0f;

        /// <summary>깊이 색: 하늘 → 노랑(0.4부터) → 주황(0.8부터). 섞지 않고 단계로 바뀌어 "지금부터 빨리 찬다"가 읽힌다.</summary>
        internal static Color HeatColor(float heat) => heat < 0.4f ? HeatSky : heat < 0.8f ? HeatYellow : HeatOrange;

        /// <summary>가장 빨리 차는 깊이(1)의 색 — 돌고 도는 무지개. 툰 배경에 어울리게 살짝 옅다.</summary>
        internal static Color Rainbow(float turn) => Color.HSVToRGB(Mathf.Repeat(turn, 1f), 0.6f, 1f);

        /// <summary>글자마다 다른 무지개 색(UI Toolkit 서식 글자).</summary>
        internal static string RainbowText(string text)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(Rainbow(i / (float)text.Length))).Append('>').Append(text[i]).Append("</color>");
            }
            return sb.ToString();
        }

        //  게이지 차는 소리를 목표 0으로 서서히 줄이고, 다 줄면 멈춘다(내 새가 안 보일 때 전용).
        private void FadeFill(float deltaTime)
        {
            fill.volume = Mathf.MoveTowards(fill.volume, 0f, deltaTime * FillFadeRate);
            if (fill.volume <= 0f && fill.isPlaying)
            {
                fill.Stop();
            }
        }

        private void FadeOut(Bird bird, float deltaTime)
        {
            var ac = bird.Aura.color;
            ac.a = Mathf.MoveTowards(ac.a, 0f, deltaTime * 6f);
            bird.Aura.color = ac;
            foreach (var st in bird.Streaks)
            {
                var sc = st.color;
                sc.a = 0f;
                st.color = sc;
            }
            bird.HasLast = false;   // 다시 붙을 때 낡은 높이로 튀지 않게
            bird.Tint = LightCyan;
        }

        private void DestroyBird(Bird bird)
        {
            DestroyObject(bird.Aura != null ? bird.Aura.gameObject : null);
            foreach (var st in bird.Streaks) { DestroyObject(st != null ? st.gameObject : null); }
        }

        /// <summary>세기(0 = 충전 안 함, 0.4 = 문턱 ~ 1 = 최고 낙하)를 0~1 단계로.</summary>
        internal static float Level(float strength) => strength <= 0f ? 0f : Mathf.Clamp01((strength - 0.4f) / 0.6f);

        /// <summary>단계 색: 옅은 하늘(문턱) → 진한 하늘(최고 낙하). 금빛·번쩍은 과해서 뺐다(10-24 사람 판) —
        /// 다이브엔 금빛 보너스가 없어 금색이 없는 보상을 약속하기도 했다.</summary>
        internal static Color TierColor(float level) => Color.Lerp(LightCyan, DeepCyan, Mathf.Clamp01(level));

        private void AnimateBird(Bird bird, Vector3 center, float deltaTime)
        {
            bool on = bird.Strength > 0f;
            float level = Deep ? bird.Heat : Level(bird.Strength);
            //  색은 단계 색으로 부드럽게 옮겨 간다. 꺼지면 다음 충전이 옅은 하늘부터 시작하게 그쪽으로 되돌린다.
            Color target = on ? (Deep ? HeatColor(level) : TierColor(level)) : LightCyan;
            bird.Tint = bird.Rainbow ? Rainbow(time * RainbowTurns) : Color.Lerp(bird.Tint, target, Mathf.Min(1f, deltaTime * 12f));

            var ac = bird.Tint;
            float alpha = on ? 0.3f + 0.35f * level : 0f;
            ac.a = Mathf.MoveTowards(bird.Aura.color.a, Mathf.Clamp01(alpha), deltaTime * 6f);
            bird.Aura.color = ac;
            bird.Aura.transform.position = new Vector3(center.x, center.y, center.z + 0.1f);
            //  강약: 문턱에선 작게, 최고 낙하에선 몸 둘레보다 조금 크게 — 빠른 낙하 중이라 화면이 이미 바쁘다.
            float size = AuraSize * (0.75f + 0.45f * level) + 0.1f * Mathf.Sin(time * 18f);
            bird.Aura.transform.localScale = Vector3.one * size;

            //  빛줄기: 떨어지는 반대(위)로 끌린다. 세기에 따라 2줄 → 8줄, 빠르고 진하게.
            bird.ActiveStreaks = on ? 2 + Mathf.RoundToInt(6f * level) : 0;
            for (int i = 0; i < bird.Streaks.Length; i++)
            {
                bird.Phase[i] = (bird.Phase[i] + deltaTime * (2f + 4f * level)) % 1f;
                //  켜진 줄 수만큼 몸 둘레를 고르게 나눈다 — 고정 8칸으로 나누면 줄이 적을 때 한쪽에 몰린다.
                float ang = i / (float)Mathf.Max(1, bird.ActiveStreaks) * Mathf.PI * 2f;
                var st = bird.Streaks[i];
                st.transform.position = new Vector3(center.x + Mathf.Cos(ang) * 0.45f - 0.15f,
                                                    center.y + 0.4f + bird.Phase[i] * (1.4f + 0.8f * level), center.z + 0.2f);
                var sc = bird.Rainbow ? Rainbow(time * RainbowTurns + i / (float)bird.Streaks.Length) : bird.Tint;
                sc.a = i < bird.ActiveStreaks ? Mathf.Sin(bird.Phase[i] * Mathf.PI) * (0.35f + 0.55f * level) : 0f;
                st.color = sc;
            }
        }

        private void UpdateMine(GameFramework.World.Entity entity, Vector3 center, Bird bird, float deltaTime)
        {
            float strength = bird.Strength;
            float charge = entity.Get<FlappyDash>()?.Charge ?? 0f;
            int stacks = Mathf.FloorToInt(charge + 1e-6f);
            float fraction = charge >= FlappyDash.MaxCharge ? 1f : charge - stacks;

            //  박아서 잃었다 — 스턴이 막 걸린 순간, 직전 프레임보다 줄어든 만큼 알갱이가 흩어진다.
            bool stunned = (entity.Get<FlappyStun>()?.StunRemaining ?? 0f) > 0f;
            if (stunned && wasStunned == false && lastCharge >= 0f)
            {
                float lost = LostOnStun(lastCharge - charge, rules.StunLoss);
                if (lost > 0.01f)
                {
                    SpawnScatter(center, lost);
                    feed.Publish(FlappyMotePopup.Loss(center + PopupOffset, lost));
                }
            }
            UpdateGain(center, charge, strength > 0f, stunned, bird);
            wasStunned = stunned;
            lastCharge = charge;
            feed.SetDiveColor(bird.Rainbow ? Rainbow(time * RainbowTurns) : bird.Heat > 0.1f ? HeatColor(bird.Heat) : Color.clear);
            ShowRing(center, bird.Heat, bird.Rainbow);

            //  게이지 차는 소리(10-26 사용자: 반짝 차오름이 별로 — 작게, 일반 게이지 차는 소리로): 차는 동안
            //  (fraction < 1f, 꽉 찼을 때 끈다 — 기운은 그대로, 소리만) 조용한 사인파를 조금씩 키운다. 세기가 셀수록
            //  살짝 더 크게(최대 0.07로 일부러 작게). 음높이는 칸 안 몫(fraction)으로 올라가다가 칸이 완성되면 뚝 떨어진다.
            bool charging = strength > 0f && fraction < 1f;
            if (Deep)
            {
                UpdateRush(bird.Heat, charging, deltaTime);
            }
            else
            {
                float targetVolume = charging ? Mathf.Min(FillVolumeMax, FillVolumeStep + FillVolumeStrengthScale * strength) : 0f;
                fill.volume = Mathf.MoveTowards(fill.volume, targetVolume, deltaTime * FillFadeRate);
                fill.pitch = FillPitchBase + FillPitchRange * fraction;
                if (fill.volume > 0f && fill.isPlaying == false)
                {
                    fill.Play();
                }
                else if (fill.volume <= 0f && fill.isPlaying)
                {
                    fill.Stop();
                }
            }

            //  칸이 막 찼다 — 글자와 짧은 소리(버튼 튕김은 FlapPadView가 한다). 되감기 교정으로 경계에서 흔들려(1.002 → 0.998 → 1.004)
            //  두 번 뜨지 않게, 띄운 칸 수는 게이지가 반 칸 넘게 줄어야(대시 사용·박음) 내린다.
            if (announcedStacks < 0)
            {
                announcedStacks = stacks;
            }
            else if (stacks > announcedStacks)
            {
                feed.Publish(new FlappyMotePopup(center + Vector3.up * 1.4f, "대시 1칸!", FlappyMotePopupKind.Count));
                sfx.PlayOneShot(blipClip, 0.4f);
                if (Deep)
                {
                    Burst(center, 10, HeatOrange);
                }
                announcedStacks = stacks;
            }
            else if (charge < announcedStacks - 0.5f)
            {
                announcedStacks = stacks;
            }
        }

        /// <summary>
        /// 스턴이 막 걸린 순간 줄어든 양에서 박아서 잃은 몫만 뽑는다. 같은 틱에 쓴 대시 한 칸(정수 부분)은 빼고 —
        /// 박아서 잃는 양은 늘 한 칸보다 작다 — 상한(StunLoss)보다 많이 줄었으면 박아서가 아니다
        /// (서버 교정, 또는 두 칸이 차자마자 쓴 대시). 숫자로 단정하지 않는다.
        /// </summary>
        internal static float LostOnStun(float drop, float stunLoss)
        {
            if (drop <= 0f)
            {
                return 0f;
            }
            float frac = drop - Mathf.Floor(drop + 1e-4f);
            return frac > stunLoss + 1e-3f ? 0f : Mathf.Max(0f, frac);
        }

        //  숫자 자리는 새의 뒤쪽 아래 — 낙하가 끝난 새는 앞으로 떠오르므로 위에 두면 새를 가린다.
        internal static readonly Vector3 PopupOffset = new Vector3(-1.6f, -0.4f, 0f);

        private void SpawnScatter(Vector3 center, float lost)
        {
            //  0.3칸이면 약 9알 — 잃은 양이 눈에 들어오게.
            Burst(center, Mathf.Clamp(Mathf.RoundToInt(lost * 30f), 3, 24), Cyan);
            sfx.PlayOneShot(blipClip, 0.25f);
        }

        private void Burst(Vector3 center, int n, Color color)
        {
            for (int i = 0; i < n; i++)
            {
                float a = Random.Range(0f, Mathf.PI * 2f);
                float speed = Random.Range(2f, 6f);
                var r = MakeSprite("DiveLoss", glow, 3, color);
                r.transform.position = center;
                r.transform.localScale = Vector3.one * 0.35f;
                scatters.Add(new Scatter { Renderer = r, Velocity = new Vector3(Mathf.Cos(a) * speed, Mathf.Sin(a) * speed + 2f, 0f), Life = Random.Range(0.6f, 0.9f) });
            }
        }

        //  한 번 떨어져 모은 게이지를 낙하가 끝나는 순간(날갯짓·대시) "+83"으로 띄운다. 박아서 끝나면 안 띄운다.
        //  실제로 늘어난 게이지만 센다 — 가득 차서 안 들어간 몫을 보여 주면 거짓말이 된다.
        private void UpdateGain(Vector3 center, float charge, bool falling, bool stunned, Bird bird)
        {
            if (Deep == false)
            {
                return;
            }
            if (falling)
            {
                if (diving == false)
                {
                    diving = true;
                    diveHeat = 0f;
                    diveRainbow = false;
                    diveFrom = lastCharge >= 0f ? Mathf.Min(lastCharge, charge) : charge;
                }
                diveGain = charge - diveFrom;
                diveHeat = Mathf.Max(diveHeat, bird.Heat);
                diveRainbow |= bird.Rainbow;
                return;
            }
            if (diving == false)
            {
                return;
            }
            diving = false;
            //  끝난 틱도 게이지가 먼저 차고 나서 날갯짓·대시가 나간다 — 그 마지막 몫까지 센다. 대시로 끝났으면 쓴 한 칸을 되돌려 놓고 센다.
            bool dashed = charge < diveFrom + diveGain - 0.5f;
            float gain = Mathf.Max(diveGain, charge + (dashed ? 1f : 0f) - diveFrom);
            if (stunned == false && gain > GainShown)
            {
                feed.Publish(new FlappyMotePopup(center + PopupOffset, "+" + Mathf.RoundToInt(gain * 100f),
                                                 FlappyMotePopupKind.Dive, Mathf.Clamp01(gain / GainFull), diveHeat, diveRainbow));
            }
        }

        //  바람 소리가 깊이만큼 커지고 높아진다. 깊이 네 단계마다 음이 한 계단씩 오른다.
        private void UpdateRush(float heat, bool charging, float deltaTime)
        {
            fill.volume = Mathf.MoveTowards(fill.volume, charging ? heat * RushVolume : 0f, deltaTime * FillFadeRate);
            fill.pitch = 0.5f + 1.3f * heat;
            if (fill.clip != rushClip) { fill.clip = rushClip; }
            if (fill.volume > 0f && fill.isPlaying == false) { fill.Play(); }
            else if (fill.volume <= 0f && fill.isPlaying) { fill.Stop(); }

            int now = charging ? 1 + Mathf.FloorToInt(heat * 4f) : 0;
            if (now > heatStep && now > 1)
            {
                step.pitch = (300f + 110f * now) / 520f;
                step.PlayOneShot(stepClip, 0.12f);
            }
            heatStep = now;
        }

        //  내 새 둘레의 고리 — 깊을수록 크고 진하다.
        private void ShowRing(Vector3 center, float heat, bool rainbow)
        {
            //  무지개일 때는 색을 그림에 담은 고리를 돌린다.
            ring.sprite = rainbow ? rainbowRingSprite : ringSprite;
            ring.transform.rotation = rainbow ? Quaternion.Euler(0f, 0f, time * RainbowTurns * 360f) : Quaternion.identity;
            Color c = rainbow ? Color.white : HeatColor(heat);
            c.a = rainbow ? 0.9f : heat > 0.1f ? 0.25f + 0.35f * heat : 0f;
            ring.color = c;
            ring.transform.position = new Vector3(center.x, center.y, center.z + 0.05f);
            ring.transform.localScale = Vector3.one * (1.5f + 0.4f * heat);
        }

        private void AnimateScatters(float deltaTime)
        {
            for (int i = scatters.Count - 1; i >= 0; i--)
            {
                var sc = scatters[i];
                sc.Age += deltaTime;
                sc.Velocity += Vector3.down * 18f * deltaTime;
                sc.Renderer.transform.position += sc.Velocity * deltaTime;
                var c = sc.Renderer.color;
                c.a = Mathf.Clamp01(1f - sc.Age / sc.Life);
                sc.Renderer.color = c;
                if (sc.Age >= sc.Life)
                {
                    DestroyObject(sc.Renderer.gameObject);
                    scatters.RemoveAt(i);
                }
            }
        }

        private Bird MakeBird()
        {
            var bird = new Bird { Streaks = new SpriteRenderer[StreakCount], Phase = new float[StreakCount] };
            bird.Aura = MakeSprite("DiveAura", glow, 1, new Color(Cyan.r, Cyan.g, Cyan.b, 0f));
            for (int i = 0; i < StreakCount; i++)
            {
                bird.Streaks[i] = MakeSprite("DiveStreak", streak, 2, new Color(Cyan.r, Cyan.g, Cyan.b, 0f));
                bird.Streaks[i].transform.localScale = new Vector3(1f, 1.4f, 1f);
                bird.Phase[i] = i / (float)StreakCount;
            }
            return bird;
        }

        private SpriteRenderer MakeSprite(string name, Sprite sprite, int order, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = sprite;
            r.sortingOrder = order;
            r.color = color;
            return r;
        }

        private void EnsureRoot()
        {
            if (root != null)
            {
                return;
            }
            root = new GameObject("FlappyDiveFx");
            glow = MakeGlow();
            streak = MakeStreak();
            sfx = root.AddComponent<AudioSource>();
            sfx.playOnAwake = false;
            sfx.spatialBlend = 0f;
            //  게이지 차는 소리는 계속 도는(loop) 조용한 사인파라 전용 AudioSource가 하나 더 필요하다 — sfx는 한 번
            //  튕기는 소리(완성음·흩어짐)만 쓴다.
            fill = root.AddComponent<AudioSource>();
            fill.loop = true;
            fill.playOnAwake = false;
            fill.spatialBlend = 0f;
            fill.volume = 0f;
            fillClip = MakeFillClip();
            fill.clip = fillClip;
            blipClip = MakeSlotPop();
            step = root.AddComponent<AudioSource>();
            step.playOnAwake = false;
            step.spatialBlend = 0f;
            rushClip = MakeRushClip();
            stepClip = MakeStepClip();
            ringSprite = MakeRing(rainbow: false);
            rainbowRingSprite = MakeRing(rainbow: true);
            ring = MakeSprite("DiveRing", ringSprite, 2, Color.clear);
        }

        //  번지는 빛 한 점(가운데 밝고 가장자리로 사라짐).
        private static Sprite MakeGlow()
        {
            const int size = 64;
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                    float a = Mathf.Clamp01(1f - d);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255 * a * a));
                }
            }
            return SpriteFrom(pixels, size, size, "FlappyDiveGlow");
        }

        //  둥근 고리(안팎 끝이 부드럽다).
        private static Sprite MakeRing(bool rainbow)
        {
            const int size = 128;
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                    Color32 c = rainbow ? (Color32)Rainbow(Mathf.Atan2(y - half, x - half) / (2f * Mathf.PI)) : new Color32(255, 255, 255, 255);
                    c.a = (byte)(255 * Mathf.Clamp01((0.13f - Mathf.Abs(d - 0.85f)) / 0.05f));
                    pixels[y * size + x] = c;
                }
            }
            return SpriteFrom(pixels, size, size, "FlappyDiveRing");
        }

        //  가는 빛줄기 한 줄: 가운데가 밝고 위아래 끝이 사라진다.
        private static Sprite MakeStreak()
        {
            const int w = 8, h = 64;
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float a = Mathf.Sin(Mathf.PI * y / (h - 1));
                for (int x = 0; x < w; x++)
                {
                    float e = 1f - Mathf.Abs(x - (w - 1) * 0.5f) / (w * 0.5f);
                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)(255 * a * e));
                }
            }
            return SpriteFrom(pixels, w, h, "FlappyDiveStreak");
        }

        private static Sprite SpriteFrom(Color32[] pixels, int w, int h, string name)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = name };
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), Mathf.Max(w, h));
        }

        //  게이지 차는 소리 클립: 440Hz + 옅은 880Hz(9%)를 섞은 조용한 사인파 1초. 정수 주기라 루프 이음매가
        //  안 들린다 — AudioSource.loop가 이 클립을 매끄럽게 계속 돈다. pitch로 음높이를 바꿔 쓴다.
        private static AudioClip MakeFillClip()
        {
            const int rate = 44100;
            const int length = rate;   // 1초
            var data = new float[length];
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)rate;
                data[i] = 0.6f * Mathf.Sin(2f * Mathf.PI * 440f * t) + 0.09f * Mathf.Sin(2f * Mathf.PI * 880f * t);
            }
            var clip = AudioClip.Create("FlappyDiveFill", length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        //  바람 소리 1초: 1000Hz 둘레만 남긴 잡음. 끝을 처음과 겹쳐 섞어 돌 때 이음매가 안 들린다. pitch로 높이를 바꿔 쓴다.
        private static AudioClip MakeRushClip()
        {
            const int rate = 44100, fade = 4410;
            var random = new System.Random(7);
            var raw = new float[rate + fade];
            float low = 0f, lower = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                low += ((float)random.NextDouble() * 2f - 1f - low) * 0.2f;
                lower += (low - lower) * 0.08f;
                raw[i] = Mathf.Clamp((low - lower) * 2f, -1f, 1f);
            }
            var data = new float[rate];
            for (int i = 0; i < rate; i++)
            {
                float k = i < fade ? i / (float)fade : 1f;
                data[i] = k < 1f ? raw[i] * k + raw[rate + i] * (1f - k) : raw[i];
            }
            var clip = AudioClip.Create("FlappyDiveRush", rate, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        //  깊이가 한 단계 오를 때의 짧은 음(520 → 570Hz, 0.12초).
        private static AudioClip MakeStepClip()
        {
            const int rate = 44100;
            var data = new float[(int)(rate * 0.12f)];
            float phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float u = i / (float)data.Length;
                phase += Mathf.Lerp(520f, 570f, u) / rate;
                data[i] = 2f / Mathf.PI * Mathf.Asin(Mathf.Sin(2f * Mathf.PI * phase)) * Mathf.Exp(-4f * u) * Mathf.Min(1f, i / 80f);
            }
            var clip = AudioClip.Create("FlappyDiveStep", data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        //  칸 완성음 "톡 + 반짝"(시제품 SLOT.pop, 10-26 사용자 선택): 세모파 톡 한 번 + 사인 반짝 + 반짝이 셋이
        //  차례로 울린다. 다섯 소리를 한 클립에 겹쳐 굽는다 — PlayOneShot 한 번으로 전부 재생되게.
        private static AudioClip MakeSlotPop()
        {
            const int rate = 44100;
            const float total = 0.16f + 0.3f;   // 마지막 반짝 시작(0.16) + 길이(0.3)
            int length = (int)(rate * total);
            var data = new float[length];
            AddPopTone(data, rate, 420f, 0.07f, 0.28f, 0f, triangle: true);
            AddPopTone(data, rate, 980f, 0.05f, 0.12f, 0.01f);
            AddPopTone(data, rate, 1568f, 0.3f, 0.06f, 0.06f);
            AddPopTone(data, rate, 2093f, 0.3f, 0.06f, 0.11f);
            AddPopTone(data, rate, 2637f, 0.3f, 0.06f, 0.16f);
            var clip = AudioClip.Create("FlappyDiveSlotPop", length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        //  칸 완성음의 소리 한 조각을 섞어 더한다 — 지속시간에 반비례한 감쇠율(이전 삐- 소리의 exp(-14t)/0.18초와
        //  같은 꼬리 느낌)로 짧은 소리는 빠르게, 긴 반짝임은 느리게 잦아든다.
        private static void AddPopTone(float[] data, int rate, float freq, float duration, float volume, float startTime, bool triangle = false)
        {
            int start = Mathf.RoundToInt(startTime * rate);
            int length = Mathf.RoundToInt(duration * rate);
            float decayRate = 2.52f / duration;
            for (int i = 0; i < length && start + i < data.Length; i++)
            {
                float t = i / (float)rate;
                float wave = triangle
                    ? 2f / Mathf.PI * Mathf.Asin(Mathf.Sin(2f * Mathf.PI * freq * t))
                    : Mathf.Sin(2f * Mathf.PI * freq * t);
                data[start + i] += wave * volume * Mathf.Exp(-t * decayRate);
            }
        }

        //  찾은 뷰는 들고 있고, 못 찾은 새가 있으면 씬 훑기는 0.5초에 한 번만. 그림이 아직 안 붙었으면 null(루트는 안 움직인다).
        private UnityEngine.Transform DefaultViewLookup(string entityId)
        {
            if (views.TryGetValue(entityId, out var view) == false || view == null)
            {
                if (time < nextScan)
                {
                    return null;
                }
                nextScan = time + 0.5f;
                views.Clear();
                foreach (var v in Object.FindObjectsByType<LOPEntityView>(FindObjectsSortMode.None))
                {
                    if (string.IsNullOrEmpty(v.entityId) == false)
                    {
                        views[v.entityId] = v;
                    }
                }
                if (views.TryGetValue(entityId, out view) == false)
                {
                    return null;
                }
            }
            return view.visualGameObject != null ? view.visualGameObject.transform : null;
        }

        private void ClearAll()
        {
            if (birds.Count == 0 && scatters.Count == 0 && root == null)
            {
                return;
            }
            foreach (var bird in birds.Values) { DestroyBird(bird); }
            birds.Clear();
            foreach (var sc in scatters) { DestroyObject(sc.Renderer != null ? sc.Renderer.gameObject : null); }
            scatters.Clear();
            lastCharge = -1f;
            wasStunned = false;
            announcedStacks = -1;
            diving = false;
            heatStep = 0;
            feed.SetDiveColor(Color.clear);
            if (ring != null) { ring.color = Color.clear; }
            if (fill != null)
            {
                fill.volume = 0f;
                fill.Stop();
            }
        }

        private static void DestroyObject(Object obj)
        {
            if (obj == null)
            {
                return;
            }
            if (UnityEngine.Application.isPlaying) { Object.Destroy(obj); }
            else { Object.DestroyImmediate(obj); }
        }

        public void Dispose()
        {
            ClearAll();
            DestroyObject(root);
            root = null;
            foreach (var sprite in new[] { glow, streak, ringSprite, rainbowRingSprite })
            {
                if (sprite != null)
                {
                    var tex = sprite.texture;
                    DestroyObject(sprite);
                    DestroyObject(tex);
                }
            }
            glow = streak = ringSprite = rainbowRingSprite = null;
            DestroyObject(rushClip);
            DestroyObject(stepClip);
            rushClip = stepClip = null;
            DestroyObject(fillClip);
            fillClip = null;
            DestroyObject(blipClip);
            blipClip = null;
            views.Clear();
        }
    }
}
