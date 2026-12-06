using UnityEngine;

namespace LOP
{
    public enum KnockbackThemeKind
    {
        Plain = 0,
        Lava = 1,
        Arcade = 2,
    }

    /// <summary>원 안내 문구 묶음. 맵마다 말이 다르다(용암이 차오른다 / 바깥 불이 꺼진다).</summary>
    public sealed class KnockbackZoneWords
    {
        public readonly string BeforeFirstReveal;   // {0} = 남은 초
        public readonly string BeforeShrink;        // {0} = 남은 초
        public readonly string Shrinking;
        public readonly string LastAll;
        public readonly string SuddenDeath;

        public KnockbackZoneWords(string beforeFirstReveal, string beforeShrink, string shrinking, string lastAll, string suddenDeath)
        {
            BeforeFirstReveal = beforeFirstReveal;
            BeforeShrink = beforeShrink;
            Shrinking = shrinking;
            LastAll = lastAll;
            SuddenDeath = suddenDeath;
        }

        public static readonly KnockbackZoneWords Plain = new KnockbackZoneWords(
            "원 공개까지 {0}초", "원이 줄어들기까지 {0}초", "원이 줄어듭니다 — 바깥은 위험 지대",
            "마지막 — 전부 위험 지대", "바닥이 무너집니다 — 가운데로!");

        public static readonly KnockbackZoneWords Lava = new KnockbackZoneWords(
            "원 공개까지 {0}초", "용암 상승 {0}초", "용암이 차오른다!",
            "마지막 — 전부 용암이 된다", "바닥이 무너집니다 — 가운데로!");

        public static readonly KnockbackZoneWords Arcade = new KnockbackZoneWords(
            "원 공개까지 {0}초", "불 꺼짐 {0}초", "바깥 불이 꺼진다!",
            "마지막 — 무대 불이 다 꺼진다", "바닥이 무너집니다 — 가운데로!");
    }

    /// <summary>
    /// 넉백 맵의 겉모습 묶음(색·크기·문구). 규칙은 모든 맵이 같고 이것만 맵마다 다르다.
    /// 값은 웹 시안(용암 결투장·무지개 오락실)에서 옮겼다. 그림 클래스는 테마 종류로 분기하지 않고 이 값을 읽는다 —
    /// 모양이 아예 다른 것(기둥·배경·필살기)만 종류로 짓기 함수를 고른다.
    /// </summary>
    public sealed class KnockbackTheme
    {
        public KnockbackThemeKind Kind { get; private set; }

        // 하늘·빛
        public Color Background { get; private set; }
        public float FogStart { get; private set; }
        public float FogEnd { get; private set; }
        public Color SkyLight { get; private set; }
        public Color GroundLight { get; private set; }

        // 바닥
        public float TileThickness { get; private set; }
        public Color TileA { get; private set; }
        public Color TileB { get; private set; }
        public Color Warning { get; private set; }
        public Color HazardA { get; private set; }
        public Color HazardB { get; private set; }
        public Color CollapseWarning { get; private set; }
        /// <summary>안전 칸이 무지개 파도로 흐른다(오락실).</summary>
        public bool RainbowFloor { get; private set; }
        /// <summary>위험 지대 칸이 계속 일렁인다(용암 = 두 색 사이, 오락실 = 어두운 칸 위 네온 물결).</summary>
        public bool AnimatedHazard { get; private set; }

        // 원 선
        public Color CurrentRing { get; private set; }
        public Color NextRing { get; private set; }
        public bool CyclingRing { get; private set; }

        // 탄
        public Color ShotCore { get; private set; }
        public Color ShotShell { get; private set; }
        public Color BombCore { get; private set; }
        public Color BombShell { get; private set; }
        public bool RainbowShots { get; private set; }
        public bool BombRing { get; private set; }
        /// <summary>탄 둘레 테두리 색(알파 0 = 없음). 바닥이 화려하면 탄이 묻혀서 어두운 테두리·그림자·흰 꼬리로 떼어 낸다.</summary>
        public Color ShotOutline { get; private set; }

        // 필살기·캡슐
        public string SuperName { get; private set; }
        public Color SuperWindup { get; private set; }
        public Color SuperSlam { get; private set; }
        public Color[] CapsuleShells { get; private set; }

        public KnockbackZoneWords Zone { get; private set; }

        /// <summary>무지개 6색(분홍·주황·노랑·초록·하늘·보라). 오락실 탄·기둥·장식이 돌려 쓴다.</summary>
        public static readonly Color[] Rainbow =
        {
            Hex(0xFF5FA2), Hex(0xFFB84A), Hex(0xFFE45A), Hex(0x5FFFB0), Hex(0x5FC8FF), Hex(0xB98CFF),
        };

        /// <summary>테마 번호(마스터데이터 theme 열) → 테마. 모르는 값이면 null(부르는 쪽이 기본으로 바꾸고 알린다).</summary>
        public static KnockbackTheme For(int id)
        {
            switch ((KnockbackThemeKind)id)
            {
                case KnockbackThemeKind.Plain: return Plain();
                case KnockbackThemeKind.Lava: return Lava();
                case KnockbackThemeKind.Arcade: return Arcade();
                default: return null;
            }
        }

        public static KnockbackTheme Plain() => new KnockbackTheme
        {
            Kind = KnockbackThemeKind.Plain,
            Background = Hex(0x7FB6E6), FogStart = 0f, FogEnd = 0f,
            SkyLight = Hex(0xFFFFFF), GroundLight = Hex(0x8A8F98),
            TileThickness = 0.4f, TileA = Hex(0xE9C46A), TileB = Hex(0xD4AE52), Warning = Hex(0xE03A30),
            HazardA = Hex(0xFF5A1F), HazardB = Hex(0xE64A14), CollapseWarning = Hex(0xFFF4E0),
            CurrentRing = new Color(1f, 0.15f, 0.15f), NextRing = Color.white,
            ShotCore = Color.white, ShotShell = Color.white, BombCore = new Color(1f, 0.35f, 0.1f), BombShell = new Color(1f, 0.35f, 0.1f),
            SuperName = "필살기", SuperWindup = new Color(1f, 0.8f, 0.2f, 0.45f), SuperSlam = new Color(1f, 0.95f, 0.6f, 0.8f),
            CapsuleShells = new[] { Hex(0x7FD8FF), Hex(0xFF8FC8), Hex(0xA8F07A), Hex(0xFFE066) },
            Zone = KnockbackZoneWords.Plain,
        };

        public static KnockbackTheme Lava() => new KnockbackTheme
        {
            Kind = KnockbackThemeKind.Lava,
            Background = Hex(0x24170F), FogStart = 32f, FogEnd = 82f,
            SkyLight = Hex(0xFFF0DC), GroundLight = Hex(0xFF7A3A),
            TileThickness = 1.6f, TileA = Hex(0x5C514B), TileB = Hex(0x544943), Warning = Hex(0xA8743C),
            HazardA = Hex(0xFF5512), HazardB = Hex(0xFF9A2E), CollapseWarning = Hex(0xFFF1A8),
            AnimatedHazard = true,
            CurrentRing = Hex(0xFF8A2A), NextRing = Hex(0xFFF1DC),
            ShotCore = Hex(0xFFF1A8), ShotShell = Hex(0xFF7A1A), BombCore = Color.white, BombShell = Hex(0xFF2A10), BombRing = true,
            SuperName = "분화", SuperWindup = new Color(1f, 0.42f, 0.12f, 0.5f), SuperSlam = new Color(1f, 0.85f, 0.4f, 0.9f),
            CapsuleShells = new[] { Hex(0xFFB347), Hex(0xFF6A1F), Hex(0xFFD54A), Hex(0xFF8A5A) },
            Zone = KnockbackZoneWords.Lava,
        };

        public static KnockbackTheme Arcade() => new KnockbackTheme
        {
            Kind = KnockbackThemeKind.Arcade,
            Background = Hex(0x2A1A5E), FogStart = 50f, FogEnd = 130f,
            SkyLight = Hex(0xFFFFFF), GroundLight = Hex(0x6A4AB0),
            TileThickness = 1.6f, TileA = Hex(0xF2B8D8), TileB = Hex(0xB8E0F2), Warning = Hex(0x7D72A8),
            HazardA = Hex(0x1B1240), HazardB = Hex(0x6FF3FF), CollapseWarning = Hex(0xFFFFFF),
            RainbowFloor = true, AnimatedHazard = true,
            CurrentRing = Hex(0x6FF3FF), NextRing = Hex(0xFFF1DC), CyclingRing = true,
            ShotCore = Color.white, ShotShell = Hex(0xFF5FA2), BombCore = Color.white, BombShell = Color.white,
            RainbowShots = true, BombRing = true, ShotOutline = Hex(0x1B1240),
            SuperName = "뿅망치", SuperWindup = new Color(1f, 0.37f, 0.64f, 0.45f), SuperSlam = new Color(1f, 1f, 1f, 0.9f),
            CapsuleShells = Rainbow,
            Zone = KnockbackZoneWords.Arcade,
        };

        // 바닥은 처음 시안 그대로 화려하게 둔다(사용자 12-06: 차분하게 바꿔 보니 처음 느낌이 더 좋다).
        // 탄은 바닥을 누르지 않고 탄 쪽을 키워서 떼어 낸다 — 남색 테두리·바닥 그림자·흰 꼬리.
        public const float RainbowSaturation = 0.9f;
        public const float RainbowLightEven = 0.70f, RainbowLightOdd = 0.76f;
        // 위험 지대 네온 물결은 채도를 낮춘다 — 그대로면 가운데 바닥보다 바깥이 더 화려해 시선이 판 밖으로 간다(사용자 12-06).
        public const float ArcadeHazardSaturation = 0.55f;

        /// <summary>밝기는 두고 회색 쪽으로 당겨 채도만 낮춘다(keep 1 = 그대로, 0 = 회색).</summary>
        public static Color Desaturate(Color c, float keep)
        {
            float gray = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
            return new Color(Mathf.Lerp(gray, c.r, keep), Mathf.Lerp(gray, c.g, keep), Mathf.Lerp(gray, c.b, keep), c.a);
        }

        /// <summary>오락실 안전 칸 색: 대각선으로 흐르는 무지개 파도, 체크 무늬는 밝기로만 가른다.</summary>
        public static float RainbowHue(int x, int z, float seconds) => Mathf.Repeat((x - z) * 0.035f + seconds * 0.07f, 1f);

        public static Color RainbowTile(int x, int z, float seconds)
        {
            float hue = RainbowHue(x, z, seconds);
            float light = ((x + z) & 1) == 0 ? RainbowLightEven : RainbowLightOdd;
            return FromHsl(hue, RainbowSaturation, light);
        }

        /// <summary>위험 지대 칸 일렁임 0~1. 가운데에서 바깥으로 물결이 지나간다(distance = 칸 중심까지 거리 m).</summary>
        public static float HazardWave(float distance, float seconds)
            => Mathf.Pow(Mathf.Abs(Mathf.Sin(distance * 0.9f - seconds * 6f)), 14f);

        /// <summary>오락실 기둥 종류(0~4). 판 씨앗으로 시작 종류를 돌린다 — 같은 판이면 모두가 같은 기둥을 본다.</summary>
        public static int ArcadePillarKind(int pillarIndex, ulong matchSeed)
            => (int)((pillarIndex + (long)(matchSeed % 5UL)) % 5);

        public static Color FromHsl(float h, float s, float l)
        {
            float q = l < 0.5f ? l * (1f + s) : l + s - l * s;
            float p = 2f * l - q;
            return new Color(HueToRgb(p, q, h + 1f / 3f), HueToRgb(p, q, h), HueToRgb(p, q, h - 1f / 3f));
        }

        private static float HueToRgb(float p, float q, float t)
        {
            t = Mathf.Repeat(t, 1f);
            if (t < 1f / 6f) return p + (q - p) * 6f * t;
            if (t < 0.5f) return q;
            if (t < 2f / 3f) return p + (q - p) * (2f / 3f - t) * 6f;
            return p;
        }

        public static Color Hex(uint rgb)
            => new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
    }
}
