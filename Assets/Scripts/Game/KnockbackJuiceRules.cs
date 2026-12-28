using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    public readonly struct BurstSpec
    {
        public readonly Vector3 At;
        public readonly int Count;
        public readonly Color[] Colors;
        public readonly float Speed, Up, Size, Gravity, Life;
        public readonly Vector2? Dir;
        public readonly Color? FadeTo;

        public BurstSpec(Vector3 at, int count, Color[] colors, float speed, float up, float size, float gravity, float life,
                         Vector2? dir = null, Color? fadeTo = null)
        {
            At = at; Count = count; Colors = colors; Speed = speed; Up = up; Size = size; Gravity = gravity; Life = life;
            Dir = dir; FadeTo = fadeTo;
        }
    }

    public readonly struct RingSpec
    {
        public readonly Vector3 At;
        public readonly float R0, R1, Seconds, Opacity;
        public readonly Color Color;

        public RingSpec(Vector3 at, float r0, float r1, float seconds, Color color, float opacity)
        {
            At = at; R0 = r0; R1 = r1; Seconds = seconds; Color = color; Opacity = opacity;
        }
    }

    public readonly struct PopSpec
    {
        public readonly Vector3 At;
        public readonly string Text;
        public readonly KnockbackPopStyle Style;
        public readonly float Seconds;

        public PopSpec(Vector3 at, string text, KnockbackPopStyle style, float seconds)
        {
            At = at; Text = text; Style = style; Seconds = seconds;
        }
    }

    /// <summary>사건 하나가 낼 연출 전부. 비어 있으면 아무것도 안 한다.</summary>
    public sealed class KnockbackCues
    {
        public readonly List<(KnockbackSfx sfx, float volume)> Sounds = new List<(KnockbackSfx, float)>();
        public readonly List<BurstSpec> Bursts = new List<BurstSpec>();
        public readonly List<RingSpec> Rings = new List<RingSpec>();
        public readonly List<PopSpec> Pops = new List<PopSpec>();
        public float Shake;
        public bool HurtGlow;
        public bool Punch;
        /// <summary>몸 반짝(시안 flash) — 누구를, 몇 초.</summary>
        public string FlashId;
        public float FlashSeconds;

        public bool HasSound(KnockbackSfx s) => Sounds.Exists(x => x.sfx == s);
        public bool HasPop(string text) => Pops.Exists(p => p.Text == text);
    }

    /// <summary>테마별 연출 색·글자(시안 THEMES). Plain은 흰·회색, 위험 지대 글자 없음(spec §5.3).</summary>
    public sealed class KnockbackJuiceLook
    {
        public string[] HitWords;
        public string HotWord;
        public string CrateWord;
        public string BombPickWord;
        public string SuperWord;
        public Color[] Shot, Hit, Blast, Hazard, Capsule;
        public Color Smoke, BlastSmoke, HitRing, BombShell;
        /// <summary>용암만: 폭탄·상자의 갈색 파편.</summary>
        public Color[] Debris;

        private static readonly Color[] Rainbow = Hexes(0xFF5FA2, 0xFFB84A, 0xFFE45A, 0x5FFFB0, 0x5FC8FF, 0xB98CFF);
        private static readonly Color[] Fire = Hexes(0xFFF1A8, 0xFFB347, 0xFF6A1F);

        public static readonly KnockbackJuiceLook Arcade = new KnockbackJuiceLook
        {
            HitWords = new[] { "뿅!", "팡!", "빵!" }, HotWord = "찌릿!", CrateWord = "선물 상자!", BombPickWord = "무지개탄 장전!", SuperWord = "뿅!!",
            Shot = Hexes(0xFF5FA2, 0xFFE45A, 0x5FFFB0, 0x5FC8FF, 0xB98CFF), Hit = Hexes(0xFFFFFF, 0xFF5FA2, 0xFFE45A, 0x5FC8FF),
            Blast = Rainbow, Hazard = Hexes(0xFFFFFF, 0x6FF3FF, 0xB466FF, 0xFF5FD0), Capsule = Rainbow,
            Smoke = KnockbackTheme.Hex(0xE6DCFF), BlastSmoke = KnockbackTheme.Hex(0xF2E8FF), HitRing = Color.white, BombShell = Color.white,
        };

        public static readonly KnockbackJuiceLook Lava = new KnockbackJuiceLook
        {
            HitWords = new[] { "퍽!", "쾅!", "빡!" }, HotWord = "앗뜨!", CrateWord = "보급 상자!", BombPickWord = "용암탄 장전!", SuperWord = "콰광!!",
            Shot = Fire, Hit = Fire, Blast = Fire, Hazard = Hexes(0x8A7A70, 0xFFB347), Capsule = Fire,
            Smoke = KnockbackTheme.Hex(0x4A3A33), BlastSmoke = KnockbackTheme.Hex(0x4A3A33), HitRing = KnockbackTheme.Hex(0xFFC94A),
            BombShell = KnockbackTheme.Hex(0xFF6A1F), Debris = Hexes(0x5E4A40, 0x3A2C27),
        };

        public static readonly KnockbackJuiceLook Plain = new KnockbackJuiceLook
        {
            HitWords = new[] { "퍽!" }, HotWord = null, CrateWord = "보급 상자!", BombPickWord = "폭탄 장전!", SuperWord = "쾅!!",
            Shot = Hexes(0xFFFFFF, 0xD6D6D6), Hit = Hexes(0xFFFFFF, 0xD6D6D6, 0xA8A8A8), Blast = Hexes(0xFFFFFF, 0xD6D6D6, 0xA8A8A8),
            Hazard = Hexes(0xFFFFFF, 0xBDBDBD), Capsule = Hexes(0xFFFFFF, 0xD6D6D6),
            Smoke = KnockbackTheme.Hex(0x8A8A8A), BlastSmoke = KnockbackTheme.Hex(0x9A9A9A), HitRing = Color.white, BombShell = KnockbackTheme.Hex(0xBDBDBD),
        };

        public static KnockbackJuiceLook For(KnockbackThemeKind kind)
            => kind == KnockbackThemeKind.Arcade ? Arcade : kind == KnockbackThemeKind.Lava ? Lava : Plain;

        internal static Color[] Hexes(params uint[] rgb)
        {
            var c = new Color[rgb.Length];
            for (int i = 0; i < rgb.Length; i++) c[i] = KnockbackTheme.Hex(rgb[i]);
            return c;
        }
    }

    /// <summary>
    /// 사건 → 연출(spec §5 표). 순수 — Unity 오브젝트를 만들지 않는다. 숫자는 시안 줄 그대로(burst·ring·pop·shake 인자).
    /// <paramref name="distanceToMe"/>는 사건 자리와 내 몸 사이 수평 거리(내 몸이 없으면 큰 값).
    /// </summary>
    public static class KnockbackJuiceRules
    {
        public const float BlastNear = 9f;
        public const float SuperNear = 10f;
        public const float CrateShakeNear = 8f;
        public const float CrateHearNear = 16f;
        private static readonly Color Gold = KnockbackTheme.Hex(0xFFC94A);
        private static readonly Color Pink = KnockbackTheme.Hex(0xFF5FA2);
        private static readonly Color ShieldBlue = new Color(0.35f, 0.75f, 1f);

        public static string ItemWord(int kind, KnockbackJuiceLook look)
        {
            switch ((KnockbackItemKind)kind)
            {
                case KnockbackItemKind.Speed: return "속도 UP!";
                case KnockbackItemKind.Range: return "사거리 UP!";
                case KnockbackItemKind.Ammo: return "탄 +1!";
                case KnockbackItemKind.Spread: return "산탄 획득!";
                case KnockbackItemKind.Shield: return "방패 획득!";
                case KnockbackItemKind.Glove: return "왕주먹!";
                case KnockbackItemKind.Rapid: return "속사 획득!";
                case KnockbackItemKind.Bomb: return look.BombPickWord;
                default: return null;
            }
        }

        public static Color ItemColor(int kind)
        {
            switch ((KnockbackItemKind)kind)
            {
                case KnockbackItemKind.Speed: return KnockbackTheme.Hex(0x5FFFB0);
                case KnockbackItemKind.Range: return KnockbackTheme.Hex(0x5FC8FF);
                case KnockbackItemKind.Ammo: return KnockbackTheme.Hex(0xFFB84A);
                case KnockbackItemKind.Bomb: return KnockbackTheme.Hex(0xFF5FA2);
                case KnockbackItemKind.Glove: return KnockbackTheme.Hex(0xFF6B5E);
                case KnockbackItemKind.Rapid: return KnockbackTheme.Hex(0xFFEE4D);
                default: return Color.white;
            }
        }

        /// <param name="pick">맞음 글자 고르기용 아무 정수(시안 Math.random).</param>
        public static KnockbackCues CuesFor(in KnockbackFx fx, KnockbackThemeKind theme, float distanceToMe, int pick = 0)
        {
            var c = new KnockbackCues();
            var look = KnockbackJuiceLook.For(theme);
            bool lava = theme == KnockbackThemeKind.Lava;
            var p = fx.Position;
            float near = KnockbackAudio.Near(fx.Mine || fx.AboutMe, distanceToMe);
            switch (fx.Kind)
            {
                case KnockbackFxKind.ShotFired:
                    c.Sounds.Add((KnockbackSfx.Shot, near));
                    c.Bursts.Add(new BurstSpec(Up(p, 0.75f), fx.Mine ? 8 : 4, look.Shot, 1.8f, 1.2f, lava ? 0.11f : 0.1f, 0f, lava ? 0.22f : 0.2f,
                                               fx.Direction, lava ? look.Smoke : (Color?)null));
                    break;

                case KnockbackFxKind.Hit:
                    c.Sounds.Add((KnockbackSfx.Hit, near));
                    if (fx.Big) c.Sounds.Add((KnockbackSfx.HitBig, near));
                    c.Bursts.Add(new BurstSpec(Up(p, 0.9f), fx.Mine || fx.AboutMe ? 16 : 7, look.Hit, 5f, 4f, 0.13f, 12f, 0.45f,
                                               fx.Direction * 0.7f, lava ? look.Smoke : (Color?)null));
                    c.Rings.Add(new RingSpec(p, 0.4f, fx.Mine ? 2.6f : 1.8f, 0.35f, look.HitRing, 0.85f));
                    c.Pops.Add(new PopSpec(p + new Vector3(0.7f, 1.4f, 0f), "+" + fx.Amount + "%", KnockbackPopStyle.Small, 0.7f));
                    if (fx.Mine)
                    {
                        var words = look.HitWords;
                        c.Pops.Add(new PopSpec(Up(p, 2.4f), words[Mathf.Abs(pick) % words.Length], KnockbackPopStyle.Hit, 0.8f));
                        if (fx.Big) c.Pops.Add(new PopSpec(Up(p, 2.9f), "크게 날아간다!", KnockbackPopStyle.Small, 0.9f));
                    }
                    if (fx.AboutMe)
                    {
                        c.Sounds.Add((KnockbackSfx.Hurt, 1f));
                        c.Shake = 0.4f;
                        c.HurtGlow = true;
                        c.FlashId = fx.TargetId;
                        c.FlashSeconds = 0.12f;
                    }
                    break;

                case KnockbackFxKind.Bump:
                    c.Sounds.Add((KnockbackSfx.Bump, near));
                    c.Bursts.Add(new BurstSpec(Up(p, 0.9f), 8, new[] { Color.white, look.HitRing }, 3f, 2f, 0.1f, 10f, 0.35f));
                    break;

                case KnockbackFxKind.Blast:
                    c.Sounds.Add((KnockbackSfx.Blast, 1f));
                    c.Shake = distanceToMe < BlastNear ? 0.5f : 0.12f;
                    c.Bursts.Add(new BurstSpec(Up(p, 0.4f), 60, look.Blast, 7f, 6f, 0.2f, 6f, 0.9f, null, look.BlastSmoke));
                    if (look.Debris != null) c.Bursts.Add(new BurstSpec(Up(p, 0.3f), 20, look.Debris, 5f, 9f, 0.15f, 22f, 0.9f));
                    //  시안의 첫 고리(.5→2.5)는 실제 폭발 반경 고리(KnockbackBlastView)가 대신한다.
                    c.Rings.Add(new RingSpec(p, 0.4f, 3.2f, 0.7f, look.BombShell, 0.8f));
                    if (distanceToMe < BlastNear) c.Pops.Add(new PopSpec(Up(p, 2.4f), "대폭발!", KnockbackPopStyle.Hit, 0.8f));
                    break;

                case KnockbackFxKind.SuperWindup:
                    c.Sounds.Add((KnockbackSfx.SuperWindup, near));
                    break;

                case KnockbackFxKind.SuperSlam:
                    c.Sounds.Add((KnockbackSfx.SuperSlam, near));
                    c.Shake = distanceToMe < SuperNear ? 0.6f : 0.15f;
                    c.Bursts.Add(new BurstSpec(Up(p, 0.3f), 50, theme == KnockbackThemeKind.Arcade ? KnockbackJuiceLook.Arcade.Blast : look.Blast,
                                               8f, 5f, 0.18f, 10f, 0.7f));
                    c.Rings.Add(new RingSpec(p, 0.5f, 3.2f, 0.35f, Color.white, 1f));
                    c.Rings.Add(new RingSpec(p, 0.4f, 4f, 0.6f, lava ? look.BombShell : theme == KnockbackThemeKind.Arcade ? Pink : look.BombShell, 0.8f));
                    if (fx.Mine) c.Pops.Add(new PopSpec(Up(p, 2.6f), look.SuperWord, KnockbackPopStyle.Hit, 0.8f));
                    break;

                case KnockbackFxKind.CrateAnnounced:
                    if (distanceToMe < CrateHearNear) c.Sounds.Add((KnockbackSfx.CrateWhistle, 1f));
                    break;

                case KnockbackFxKind.CrateLanded:
                    c.Sounds.Add((KnockbackSfx.CrateLand, KnockbackAudio.Near(false, distanceToMe)));
                    c.Bursts.Add(new BurstSpec(Up(p, 0.2f), 22, look.Debris ?? new[] { Color.white, look.Smoke }, 5f, 3f, 0.16f, 12f, 0.6f));
                    if (lava) c.Bursts.Add(new BurstSpec(Up(p, 0.4f), 14, look.Shot, 3f, 4f, 0.1f, 10f, 0.5f));
                    c.Rings.Add(new RingSpec(p, 0.4f, 2.4f, 0.5f, Gold, 0.9f));
                    if (distanceToMe < CrateShakeNear) c.Shake = 0.2f;
                    if (distanceToMe < CrateHearNear) c.Pops.Add(new PopSpec(Up(p, 1.9f), look.CrateWord, KnockbackPopStyle.Small, 1.1f));
                    break;

                case KnockbackFxKind.CratePicked:
                    c.Bursts.Add(new BurstSpec(Up(p, 1f), 16, new[] { Gold, Color.white }, 3f, 4f, 0.1f, 8f, 0.5f));
                    if (fx.Mine)
                    {
                        c.Sounds.Add((KnockbackSfx.Pick, 1f));
                        c.Pops.Add(new PopSpec(Up(p, 2.4f), look.BombPickWord, KnockbackPopStyle.Hit, 0.8f));
                    }
                    break;

                case KnockbackFxKind.CapsuleBroken:
                    c.Sounds.Add((KnockbackSfx.Bump, near));
                    c.Bursts.Add(new BurstSpec(Up(p, 0.6f), 22, look.Capsule, 4f, 4f, 0.13f, 12f, 0.5f));
                    c.Rings.Add(new RingSpec(p, 0.3f, 1.8f, 0.35f, Color.white, 0.9f));
                    break;

                case KnockbackFxKind.ItemPicked:
                    c.Bursts.Add(new BurstSpec(Up(p, 1f), 14, new[] { ItemColor(fx.ItemKind), Color.white }, 3f, 4f, 0.1f, 8f, 0.5f));
                    if (fx.Mine)
                    {
                        c.Sounds.Add((KnockbackSfx.Pick, 1f));
                        string w = ItemWord(fx.ItemKind, look);
                        if (w != null) c.Pops.Add(new PopSpec(Up(p, 2.4f), w, KnockbackPopStyle.Hit, 0.8f));
                    }
                    break;

                case KnockbackFxKind.ShieldBlocked:
                    c.Sounds.Add((KnockbackSfx.Block, near));
                    c.Bursts.Add(new BurstSpec(Up(p, 0.9f), 10, new[] { ShieldBlue, Color.white }, 3.5f, 2f, 0.11f, 8f, 0.4f));
                    c.Rings.Add(new RingSpec(p, 0.6f, 1.8f, 0.3f, ShieldBlue, 0.9f));
                    if (fx.Mine || fx.AboutMe) c.Pops.Add(new PopSpec(Up(p, AboveHeadLabel), "막음!", KnockbackPopStyle.Hit, 0.8f));
                    break;

                case KnockbackFxKind.ItemToGauge:
                    //  필살기 게이지로 바뀜 — 필살기 색(분홍) 반짝이와 실제로 오른 양. 이미 가득이면 "가득!".
                    c.Bursts.Add(new BurstSpec(Up(p, 1f), 10, new[] { Pink, Color.white }, 2.5f, 3f, 0.09f, 8f, 0.45f));
                    if (fx.Mine)
                    {
                        c.Sounds.Add((KnockbackSfx.Pick, 0.7f));
                        c.Pops.Add(new PopSpec(Up(p, AboveHeadLabel), fx.Amount > 0 ? "+" + fx.Amount : "가득!", KnockbackPopStyle.Hit, 0.7f));
                    }
                    break;

                case KnockbackFxKind.ZoneRevealed:
                    c.Sounds.Add((KnockbackSfx.Reveal, 1f));
                    break;
            }
            return c;
        }

        //  머리 위 위험도 숫자(몸 위 2.7 m) 바로 위 — 그 숫자와 겹치지 않게.
        private const float AboveHeadLabel = 3.3f;

        private static Vector3 Up(Vector3 p, float y) => new Vector3(p.x, p.y + y, p.z);
    }
}
