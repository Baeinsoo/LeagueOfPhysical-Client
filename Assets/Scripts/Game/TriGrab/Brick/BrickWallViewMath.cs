using System.Collections.Generic;
using LOP.TriGrab.Brick;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 탑이 바라보는 방향 식. "탑 틀"은 원점이 탑 바닥 가운데, +z가 바깥(내 몸 쪽), +y가 위다.
    /// 유니티는 왼손 좌표라 바깥에서 탑을 볼 때 화면 오른쪽이 -x다 — 좌우 식은 늘 <see cref="LateralX"/>를 거친다.
    /// </summary>
    public static class BrickWallLayout
    {
        /// <summary>화면 오른쪽 방향으로 <paramref name="screenRight"/> 만큼을 탑 틀 x로.</summary>
        public static float LateralX(float screenRight) => -screenRight;

        public static Vector3 RadialOf(int seat, int n) => BrickWallSeats.TowerPos(seat, n).normalized;

        /// <summary>탑 틀: 원점이 탑 바닥 가운데, +z가 바깥.</summary>
        public static Quaternion FrameRotation(int seat, int n) => Quaternion.LookRotation(RadialOf(seat, n), Vector3.up);
    }

    /// <summary>
    /// 선수 입장(시안 v7 INTRO 2.6초): 판이 열리기 전 카운트다운 3초 앞에서 돈다. 카메라가 경기장을 크게 한 바퀴 돌아 내 자리로 내려오고,
    /// 탑이 자리 순서대로 하늘에서 떨어져 쿵 내려앉는다. 진행은 판 여는 틱(출발 틱 + 입장 길이)에서 거꾸로 잰다 —
    /// 늦게 들어오거나 다시 붙어도 처음부터 다시 돌지 않고, 이미 지났으면 건너뛴다. 그림만 바꾸고 위치·판정은 건드리지 않는다.
    /// 시안은 유니티의 두 배 크기라 거리·높이는 반으로 옮겼다(시간은 그대로).
    /// </summary>
    public static class BrickWallIntro
    {
        private const float ProtoScale = 0.5f;

        /// <summary>입장 길이(초) — 규칙의 <see cref="BrickConfig.IntroTicks"/>와 같은 값.</summary>
        public const float Seconds = BrickConfig.IntroTicks * BrickConfig.TickSeconds;
        /// <summary>입장 뒤 3·2·1 카운트다운 길이(틱). 카운트다운은 판 여는 틱에 끝난다.</summary>
        public static readonly int CountdownTicks = (int)System.Math.Round(LOP.UI.RaceCountdown.CountSeconds / BrickConfig.TickSeconds);

        /// <summary>탑 낙하: 자리 i는 0.55 + i × 0.16초에 떨어지기 시작해 0.38초 뒤 닿는다. 시작 높이는 시안 16의 반.</summary>
        public const float DropDelay = 0.55f, DropStagger = 0.16f, DropSeconds = 0.38f;
        public const float DropHeight = 16f * ProtoScale;

        /// <summary>카메라 궤도: 시작 반지름은 탑 반지름 + 시안 17의 반, 높이 시안 14의 반, 원 가운데(시안 높이 2.2의 반)를 본다. 내 자리에서 -1.15바퀴 반 돌아 있다.</summary>
        public const float OrbitExtraRadius = 17f * ProtoScale, OrbitHeight = 14f * ProtoScale, OrbitLookHeight = 2.2f * ProtoScale;
        public const float OrbitAngle = -1.15f * Mathf.PI;

        /// <summary>
        /// 입장 진행(0~1). 입장 구간 = [판 여는 틱 − 입장 − 카운트다운, 판 여는 틱 − 카운트다운]. 구간 전 0, 뒤 1.
        /// 판 여는 틱을 아직 모르면(long.MaxValue) 0 — 입장 전이다.
        /// </summary>
        public static float IntroProgress(long tick, long matchStartTick) => IntroProgress((double)tick, matchStartTick);

        /// <summary>소수 틱(그리는 틱)으로 잰 입장 진행 — 프레임마다 부드럽게.</summary>
        public static float IntroProgress(double tick, long matchStartTick)
        {
            if (matchStartTick == long.MaxValue) return 0f;
            double begin = (double)matchStartTick - BrickConfig.IntroTicks - CountdownTicks;
            return Mathf.Clamp01((float)((tick - begin) / BrickConfig.IntroTicks));
        }

        /// <summary>
        /// 그림이 쓰는 입장 진행. 판 상태가 없으면 1(그릴 것이 없다). 판 여는 틱이나 그리는 틱을 모르면 판이 아직 대기 중일 때만 0,
        /// 이미 열렸거나 끝났으면 1(다시 붙은 사람에게 입장을 보이지 않는다).
        /// </summary>
        public static float Progress(BrickWallClientState state, double tick)
        {
            if (state?.Match == null) return 1f;
            bool waiting = state.Match.Phase == BrickPhase.Waiting;
            long open = state.OpenTick;
            if (open == long.MaxValue || double.IsNaN(tick)) return waiting ? 0f : 1f;
            return IntroProgress(tick, open);
        }

        /// <summary>자리 <paramref name="seat"/> 탑이 지금 하늘에 떠 있는 높이(m). 떨어지듯 빨라져 닿으면 0.</summary>
        public static float DropOffset(int seat, float progress)
        {
            float t = progress * Seconds;
            float k = Mathf.Clamp01((t - (DropDelay + seat * DropStagger)) / DropSeconds);
            return (1f - k) * (1f - k) * DropHeight;
        }

        /// <summary>위 제목("장독 와장창"·"선수 입장")의 투명도: 처음·끝 0.3초에 나타났다 사라진다.</summary>
        public static float TitleAlpha(float progress)
        {
            float k = progress * Seconds;
            return Mathf.Clamp01(Mathf.Min(1f, k / 0.3f) * Mathf.Min(1f, (Seconds - k) / 0.3f));
        }

        /// <summary>제목 크기: 0.25초 동안 0.6배에서 1배로.</summary>
        public static float TitleScale(float progress)
        {
            float k = progress * Seconds;
            return k < 0.25f ? 0.6f + k / 0.25f * 0.4f : 1f;
        }

        /// <summary>
        /// 아래 이름표 크기. 자리 i의 탑이 닿을 즈음(0.55 + i × 0.16 + 0.3초) 튀어나온다: 0.5배 → 1.15배(0.12초) → 1배(0.1초). 그 전엔 0(안 보임).
        /// </summary>
        public static float ChipScale(int seat, float progress)
        {
            float kk = progress * Seconds - (DropDelay + seat * DropStagger + 0.3f);
            if (kk < 0f) return 0f;
            if (kk < 0.12f) return 0.5f + kk / 0.12f * 0.65f;
            if (kk < 0.22f) return 1.15f - (kk - 0.12f) / 0.1f * 0.15f;
            return 1f;
        }
    }

    /// <summary>
    /// 생기 연출(시안 v6)의 순수 식 — 막판 긴장·추월·쳐다보기·끝 연출. 그림·소리만 바꾸고 위치·판정·기록은 건드리지 않는다.
    /// 거리·높이는 시안의 반(시안은 유니티의 두 배 크기), 시간은 그대로.
    /// </summary>
    public static class BrickWallAlive
    {
        // ---------------------------------------------------------------- 막판 긴장

        /// <summary>막판: 내 남은 장독이 이 수 이하.</summary>
        public const int TenseRemaining = 3;
        /// <summary>막판 카메라 다가감(m) — 시안 아래 0.45·앞 1.1의 반.</summary>
        public const float TenseCameraDown = 0.45f * 0.5f, TenseCameraIn = 1.1f * 0.5f;
        /// <summary>긴장 값이 따라가는 빠르기(1/초).</summary>
        public const float TensionRate = 4f;
        /// <summary>박수(관중 들썩) 길이(초)·높이(m, 시안 0.22의 반).</summary>
        public const float ClapSeconds = 0.15f, ClapLift = 0.22f * 0.5f;
        /// <summary>가장자리 어둠: 박자에서 이 초 동안 짙어졌다 돌아온다.</summary>
        public const float VignetteBeatSeconds = 0.35f;
        public static readonly Color VignetteColor = new Color(90f / 255f, 0f, 20f / 255f);
        /// <summary>가장자리 어둠이 덮는 띠 — 화면 가장자리에서 안쪽으로 이 몫(0~1)까지만. 그 안쪽(글자)은 늘 0.</summary>
        public const float VignetteBand = 0.1f;
        public static string LastText(int remaining) => $"마지막 {remaining}개!";
        public static readonly Color LastThreeColor = new Color(1f, 0.624f, 0.11f);

        /// <summary>막판인가: 판 중(Live)·내가 아직 못 끝냄·남은 장독 3개 이하.</summary>
        public static bool IsTense(BrickMatch match, BrickPlayer me)
            => match != null && me != null && match.Phase == BrickPhase.Live && !me.Done && match.Remaining(me) > 0 && match.Remaining(me) <= TenseRemaining;

        /// <summary>심장 박자 간격(초): 남은 3·2·1 → 0.6·0.5·0.42. 막판이 아니면 0.6.</summary>
        public static float HeartInterval(int remaining)
        {
            switch (remaining)
            {
                case 1: return 0.42f;
                case 2: return 0.5f;
                default: return 0.6f;
            }
        }

        /// <summary>"마지막 3개!"는 판당 한 번 — 판 중에 내가 깨서 남은 장독이 처음 3개 이하가 됐을 때(여러 층을 깨면 3을 건너뛴다).</summary>
        public static bool ShouldSayLastThree(bool said, int remainingAfter, bool live)
            => !said && live && remainingAfter > 0 && remainingAfter <= TenseRemaining;

        /// <summary>판이 되감겨 남은 수가 다시 4개 이상이 되면 "마지막 3개!"를 다시 말할 수 있게 푼다.</summary>
        public static bool ResetLastThree(bool said, int remaining) => said && remaining <= TenseRemaining;

        /// <summary>박수 들썩 높이(m): 박자 뒤 0.15초 동안 줄어든다. 긴장이 0.3 넘을 때만.</summary>
        public static float Clap(float sinceBeat, float tension)
            => tension > 0.3f && sinceBeat >= 0f && sinceBeat < ClapSeconds ? (1f - sinceBeat / ClapSeconds) * ClapLift : 0f;

        public static readonly Color RushColor = new Color(1f, 0.42f, 0.05f);

        /// <summary>가장자리 색: 막판은 검붉게, 콤보가 식기 직전은 주황(빨강은 답 색이라 안 쓴다). 둘이 겹치면 더 진한 쪽.</summary>
        public static Color EdgeColor(float tension, float rush) => rush > tension ? RushColor : VignetteColor;

        /// <summary>가장자리 어둠 진하기(0~1): (0.18 + 0.22 × 박자) × 긴장. 긴장이 거의 없으면 0.</summary>
        public static float VignetteAlpha(float tension, float sinceBeat)
        {
            if (tension <= 0.05f) return 0f;
            float beat = sinceBeat >= 0f ? Mathf.Max(0f, 1f - sinceBeat / VignetteBeatSeconds) : 0f;
            return (0.18f + 0.22f * beat) * tension;
        }

        /// <summary>콤보가 식기 직전 가장자리가 물드는 정도. 처음 터뜨리기 전에는 없고, 이어서 터뜨릴수록 진하다.</summary>
        public static float RushAlpha(int stage, float rush) => stage <= 0 ? 0f : rush * (0.4f + 0.18f * Mathf.Min(stage, BrickJarTiming.TopTier));

        /// <summary>
        /// 가장자리 어둠 무늬(0~1) — 화면 비율 자리 <paramref name="viewport"/>에서. 가장 가까운 가장자리에서 띠(<see cref="VignetteBand"/>) 안쪽만 칠하고,
        /// 띠 안쪽은 0이라 글자을 덮지 않는다.
        /// </summary>
        public static float VignetteWeight(Vector2 viewport)
        {
            float d = Mathf.Min(Mathf.Min(viewport.x, 1f - viewport.x), Mathf.Min(viewport.y, 1f - viewport.y));
            if (d >= VignetteBand) return 0f;
            float k = 1f - Mathf.Max(0f, d) / VignetteBand;
            return k * k;
        }

        // ---------------------------------------------------------------- 추월

        public const string OvertakeUpText = "추월!", OvertakeDownText = "추월당함";
        /// <summary>판 시작 뒤 이 초가 지나야 추월을 알린다(시작 직후 등수가 자리 잡는 것은 추월이 아니다).</summary>
        public const float OvertakeGraceSeconds = 1f;
        /// <summary>순위표 내 줄 번쩍임(초).</summary>
        public const float RankFlashSeconds = 0.8f;

        // ---------------------------------------------------------------- 캐릭터 반응

        /// <summary>쳐다보기 길이(초): 판 중 남 완주 1.2초, 끝 3초.</summary>
        public const float LookFinishSeconds = 1.2f, LookFinaleSeconds = 3f;
        /// <summary>고개를 돌리는 최대 각도(라디안).</summary>
        public const float LookMax = 1.3f;

        /// <summary>
        /// 자리 <paramref name="from"/>의 몸이 자리 <paramref name="to"/>의 탑을 보려면 돌릴 각도(라디안, 유니티 y축 — 양수가 위에서 봐 시계 방향).
        /// 몸은 원래 제 탑(원 안쪽)을 본다. ±1.3 안으로 묶는다.
        /// </summary>
        public static float LookYaw(int from, int to, int n)
        {
            if (from == to || n <= 0) return 0f;
            var frame = Quaternion.Inverse(BrickWallLayout.FrameRotation(from, n));
            var body = BrickWallSeats.BodyPos(from, n);
            var d = frame * (BrickWallSeats.TowerPos(to, n) - body);
            //  몸 앞은 틀 -z. 각도 θ만큼 y축으로 돌리면 앞이 (-sinθ, -cosθ)가 된다.
            float yaw = Mathf.Atan2(-d.x, -d.z);
            return Mathf.Clamp(yaw, -LookMax, LookMax);
        }

        /// <summary>쳐다보기 세기(0~1): 0.15초에 돌아보고, 끝나기 0.2초 전부터 되돌린다.</summary>
        public static float LookWeight(float since, float duration)
        {
            if (since <= 0f || since > duration) return 0f;
            return Mathf.Min(1f, since / 0.15f) * Mathf.Min(1f, (duration - since) / 0.2f);
        }

        // ---------------------------------------------------------------- 관중 파도·끝 연출

        /// <summary>파도 빠르기(라디안/초)·폭 지수·높이(m, 시안 0.75의 반)·끝나기 전 잦아드는 시간(초).</summary>
        public const float WaveSpeed = 2.6f, WavePower = 24f, WaveLiftMax = 0.75f * 0.5f, WaveFadeSeconds = 0.6f;
        /// <summary>파도 길이(초): 판 중 완주, 판 끝.</summary>
        public const float WaveFinishSeconds = 2.2f, WaveFinaleSeconds = 5f;

        /// <summary>
        /// 관중 한 자리(각도 <paramref name="spot"/>)의 파도 높이. 파도는 출발 각도 <paramref name="origin"/>에서 양쪽으로 퍼지며 돈다.
        /// </summary>
        public static float WaveLift(float spot, float origin, float since, float duration)
        {
            if (since < 0f || since >= duration) return 0f;
            float head = origin + since * WaveSpeed;
            float d1 = Mathf.Cos(spot - head), d2 = Mathf.Cos(spot - (2f * origin - head));
            float fade = Mathf.Min(1f, (duration - since) / WaveFadeSeconds);
            return WaveLiftMax * fade * (Mathf.Pow(Mathf.Max(0f, d1), WavePower) + Mathf.Pow(Mathf.Max(0f, d2), WavePower));
        }

        /// <summary>끝 카메라가 1등 탑 앞으로 가는 시간(초)·스포트라이트가 켜지는 시간(초). 결과 화면(<see cref="BrickConfig.EndGraceTicks"/>) 전에 끝난다.</summary>
        public const float FinaleCameraSeconds = 0.9f, SpotlightFadeSeconds = 0.35f;
        /// <summary>스포트라이트 원뿔이 위에서 내려오며 다 펼쳐지는 시간(초) — 시안 0.2 + k × 3.</summary>
        public static readonly float SpotlightGrowSeconds = 0.8f / 3f;
        /// <summary>스포트라이트 불투명도(시안 원뿔 0.3, 바닥 원 0.22) — 약하게.</summary>
        public const float SpotlightConeAlpha = 0.3f, SpotlightDiscAlpha = 0.22f;

        /// <summary>끝 연출이 다 끝나는 시간(초): 카메라·스포트라이트 중 늦은 쪽. 파도는 결과 화면에 잘려도 된다.</summary>
        public static float FinaleSettleSeconds => Mathf.Max(FinaleCameraSeconds, Mathf.Max(SpotlightFadeSeconds, SpotlightGrowSeconds));

        /// <summary>1등 자리(순위표와 같은 순서 — <see cref="UI.BrickWallHudViewModel.CompareRank"/>). 선수가 없으면 -1(끝 카메라 없음).</summary>
        public static int FinaleSeat(List<BrickPlayer> players)
        {
            if (players == null || players.Count == 0) return -1;
            BrickPlayer best = null;
            foreach (var p in players)
            {
                if (p == null) continue;
                if (best == null || UI.BrickWallHudViewModel.CompareRank(p, best) < 0) best = p;
            }
            return best != null && best.Seat >= 0 ? best.Seat : -1;
        }

        /// <summary>끝 카메라가 가는 자리와 보는 곳 — 1등 탑 틀에서 화면 오른쪽 위 앞. 받침대 앞에 선 1등의 온몸이 들어온다.</summary>
        public static readonly Vector3 FinaleCameraOffset = new Vector3(BrickWallLayout.LateralX(2.3f), 3.0f, 7.4f);
        /// <summary>남이 1등이면 카메라가 관중석 위에 선다 — 환호하며 솟는 머리 너머로 내려다보는 높이.</summary>
        public const float FinaleOverCrowd = 5.2f;
        public static readonly Vector3 FinaleLookOffset = new Vector3(0f, 1.35f, 1.2f);

        /// <summary>끝 카메라 진행(0~1, 빠르게 출발해 천천히 닿는다).</summary>
        public static float FinaleEase(float since)
        {
            float k = Mathf.Clamp01(since / FinaleCameraSeconds);
            return 1f - (1f - k) * (1f - k);
        }
    }

    /// <summary>
    /// 추월 감지: 내 등수가 실제로 바뀐 순간만 알린다. 처음 본 등수(0→n), 판 시작 1초 안, 판 밖, 내가 이미 끝낸 뒤에는 알리지 않는다.
    /// 등수는 순위표와 같은 순서(<see cref="UI.BrickWallHudViewModel.CompareRank"/>)로 잰 것을 받는다.
    /// </summary>
    public sealed class BrickOvertakeTracker
    {
        private int last;

        /// <summary>+1 추월(등수 오름), -1 추월당함, 0 없음.</summary>
        public int Update(int rank, bool live, double secondsSinceStart, bool meDone)
        {
            int r = 0;
            if (live && !meDone && last > 0 && rank > 0 && rank != last && secondsSinceStart > BrickWallAlive.OvertakeGraceSeconds)
                r = rank < last ? 1 : -1;
            last = rank;
            return r;
        }
    }

    /// <summary>
    /// 막판 긴장 값(0~1)과 심장 박자. 막판이면 1로, 아니면 0으로 부드럽게 따라가고, 막판 동안 남은 수에 맞는 간격으로 박자를 낸다.
    /// </summary>
    public sealed class BrickTension
    {
        private float next;

        public float Value { get; private set; }
        /// <summary>마지막 박자 시각. 없으면 음수 큰 값.</summary>
        public float LastBeat { get; private set; } = -100f;

        /// <summary>한 프레임. 이번에 박자가 났으면 true(심장 소리 자리).</summary>
        public bool Step(bool tense, int remaining, float now, float dt)
        {
            Value += ((tense ? 1f : 0f) - Value) * Mathf.Min(1f, dt * BrickWallAlive.TensionRate);
            if (!tense || now < next) return false;
            LastBeat = now;
            next = now + BrickWallAlive.HeartInterval(remaining);
            return true;
        }

        public float SinceBeat(float now) => now - LastBeat;
    }

    /// <summary>순위표 줄이 바뀐 자리로 미끄러져 간다(시안: 프레임마다 남은 거리의 0.22). 처음 본 줄은 제자리.</summary>
    public sealed class BrickRankSlide
    {
        private readonly Dictionary<string, float> at = new Dictionary<string, float>();

        /// <summary>줄 <paramref name="id"/>가 지금 그릴 자리 − 목표 자리(줄 단위). 0이면 제자리.</summary>
        public float Step(string id, int target, float dt)
        {
            if (!at.TryGetValue(id, out float y)) y = target;
            float k = 1f - Mathf.Pow(1f - 0.22f, Mathf.Max(0f, dt) * 60f);
            y += (target - y) * k;
            if (Mathf.Abs(target - y) < 0.3f / 22f) y = target;
            at[id] = y;
            return y - target;
        }
    }

    /// <summary>내 자리 뒤 위에서 원 가운데 쪽 아래를 보는 카메라 자리.</summary>
    public static class BrickWallCameraPose
    {
        /// <summary>가로 화면의 세로 화각. 세로 화면은 좌우 장독이 다 들어오게 넓힌다.</summary>
        public const float FieldOfView = 36f;
        private const float HalfWidth = 0.40f;
        public const float Back = 7.25f;
        public const float Height = 3.05f;
        public const float LookHeight = 1.80f;
        /// <summary>망치가 다 차면 보는 곳이 이만큼 오르고 화각이 넓어진다. 큰 한 방엔 순간, 큰 장독은 칠수록 당긴다.</summary>
        private const float HypeLookUp = 0.22f, HypeWiden = 2.6f, PunchNarrow = 1.8f, CloseNarrow = 3.4f;
        /// <summary>떨림 폭(옆, 위)과 빠르기, 덜컥 내려앉는 폭(m).</summary>
        private const float ShakeSide = 0.16f, ShakeUp = 0.20f, ShakeSpeed = 31f, KickDown = 0.10f;

        public static float FieldOfViewFor(float aspect, float hype = 0f, float punch = 0f, float close = 0f) =>
            Mathf.Max(FieldOfView, 2f * Mathf.Atan(HalfWidth / Mathf.Max(0.1f, aspect)) * Mathf.Rad2Deg) + HypeWiden * hype - PunchNarrow * punch * punch - CloseNarrow * close;

        /// <summary>한 방의 무게가 만드는 카메라 어긋남(옆, 위 — m). 셀수록 제곱으로 커져 작은 타격엔 거의 안 흔들린다.</summary>
        public static Vector2 ShakeOffset(float shake, float kick, float now)
        {
            float power = shake * shake;
            return new Vector2((Mathf.PerlinNoise(now * ShakeSpeed, 0f) - 0.5f) * ShakeSide * power,
                (Mathf.PerlinNoise(0f, now * ShakeSpeed) - 0.5f) * ShakeUp * power - kick * kick * KickDown);
        }

        /// <summary>
        /// 평소 자리. <paramref name="tension"/>(0~1, 막판 긴장)만큼 살짝 다가간다. <paramref name="hype"/>는 망치가 다 찬 정도.
        /// </summary>
        public static void Place(int seat, int n, Vector2 shake, float tension, float hype, out Vector3 position, out Quaternion rotation)
        {
            PlaceLook(seat, n, shake.x, shake.y, tension, out position, out var look);
            look += Vector3.up * (HypeLookUp * hype);
            rotation = Quaternion.LookRotation(look - position, Vector3.up);
        }

        private static void PlaceLook(int seat, int n, float shakeSideways, float shakeUp, float tension, out Vector3 position, out Vector3 look)
        {
            var radial = BrickWallLayout.RadialOf(seat, n);
            var tower = BrickWallSeats.TowerPos(seat, n);
            var right = Vector3.Cross(Vector3.up, -radial);
            float t = Mathf.Clamp01(tension);
            position = tower + radial * (Back - BrickWallAlive.TenseCameraIn * t)
                + Vector3.up * (Height - BrickWallAlive.TenseCameraDown * t + shakeUp) + right * shakeSideways;
            look = tower + Vector3.up * LookHeight;
        }

        /// <summary>
        /// 끝 카메라(시안 placeCam 끝 갈래): 평소 자리에서 1등 탑 앞 오른쪽 위로 0.9초에 옮겨 가며 1등 받침대 위를 본다.
        /// <paramref name="since"/>가 <see cref="BrickWallAlive.FinaleCameraSeconds"/>를 넘으면 그 자리에 머문다.
        /// </summary>
        public static void PlaceFinale(int mySeat, int firstSeat, int n, float since, out Vector3 position, out Quaternion rotation)
        {
            PlaceLook(mySeat, n, 0f, 0f, 0f, out var p0, out var l0);
            var tower = BrickWallSeats.TowerPos(firstSeat, n);
            var frame = BrickWallLayout.FrameRotation(firstSeat, n);
            var p1 = tower + frame * BrickWallAlive.FinaleCameraOffset;
            bool overCrowd = firstSeat != mySeat;
            if (overCrowd) p1.y = tower.y + BrickWallAlive.FinaleOverCrowd;
            var l1 = tower + frame * BrickWallAlive.FinaleLookOffset;
            float e = BrickWallAlive.FinaleEase(since);
            //  곧게 옮기면 건너편 1등에게 갈 때 가운데 트로피 위를 지나며 바닥을 내려다본다 — 경기장 바깥을 돌아서 간다.
            float a0 = Mathf.Atan2(p0.x, p0.z), a1 = Mathf.Atan2(p1.x, p1.z);
            float a = a0 + Mathf.DeltaAngle(a0 * Mathf.Rad2Deg, a1 * Mathf.Rad2Deg) * Mathf.Deg2Rad * e;
            float r = Mathf.Lerp(new Vector2(p0.x, p0.z).magnitude, new Vector2(p1.x, p1.z).magnitude, e);
            //  관중석에 들어서기 전에 먼저 올라간다.
            float up = overCrowd ? 1f - (1f - e) * (1f - e) * (1f - e) : e;
            position = new Vector3(Mathf.Sin(a) * r, Mathf.Lerp(p0.y, p1.y, up), Mathf.Cos(a) * r);
            rotation = Quaternion.LookRotation(Vector3.Lerp(l0, l1, e) - position, Vector3.up);
        }

        /// <summary>
        /// 입장 카메라(시안 placeCam 입장 갈래): 경기장을 넓게 돌다 천천히 시작해 천천히 멈추며(천천히-빨리-천천히) 내 자리 평소 자세로 내려온다.
        /// 진행 1이면 <see cref="Place"/>(흔들림 0)와 같다.
        /// </summary>
        public static void PlaceIntro(int seat, int n, float progress, out Vector3 position, out Quaternion rotation)
        {
            float k = Mathf.Clamp01(progress);
            float e = k < 0.5f ? 2f * k * k : 1f - (-2f * k + 2f) * (-2f * k + 2f) * 0.5f;
            var radial = BrickWallLayout.RadialOf(seat, n);
            float towerR = BrickWallSeats.TowerRadius(n);
            float a = Mathf.Atan2(radial.x, radial.z) + (1f - e) * BrickWallIntro.OrbitAngle;
            float r = Mathf.Lerp(towerR + BrickWallIntro.OrbitExtraRadius, towerR + Back, e);
            float h = Mathf.Lerp(BrickWallIntro.OrbitHeight, Height, e);
            position = new Vector3(Mathf.Sin(a) * r, h, Mathf.Cos(a) * r);
            var tower = BrickWallSeats.TowerPos(seat, n);
            var look = Vector3.Lerp(Vector3.up * BrickWallIntro.OrbitLookHeight, tower + Vector3.up * LookHeight, e);
            rotation = Quaternion.LookRotation(look - position, Vector3.up);
        }
    }

    /// <summary>그림이 읽는 선수 목록: 내 선수는 예측(Me), 나머지는 서버 상태 그대로.</summary>
    public static class BrickWallViewPlayers
    {
        public static void Collect(BrickWallClientState state, List<BrickPlayer> into)
        {
            into.Clear();
            if (state?.Match == null) return;
            string me = state.MyEntityId;
            var all = state.Match.Players;
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                into.Add(p.EntityId == me && state.Me != null ? state.Me : p);
            }
        }
    }
}
