using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;
using Part = LOP.FlappySynth.Part;
using Wave = LOP.FlappySynth.Wave;
using Filter = LOP.FlappySynth.Filter;

namespace LOP
{
    public enum KnockbackSfx
    {
        Shot, Empty, Hit, HitBig, Hurt, Bump, Blast, SuperWindup, SuperSlam, CrateWhistle, CrateLand, Pick,
        Sizzle, Ko, KoMine, Reveal, Drum, Gong, FanfareWin, FanfareLose, Block, Spring,
    }

    public interface IKnockbackSound
    {
        void Play(KnockbackSfx sfx, float volume = 1f);
    }

    /// <summary>
    /// 넉백 효과음. 웹 시안의 소리를 그대로 런타임 합성한다 — 오락실은 시안 neon 세트, 용암·기본 맵은 시안 기본 세트.
    /// 시안은 크기 v를 조리법에 곱했지만 여기선 v=1로 지어 두고 재생 크기로 준다(클립 하나로 거리마다 다른 크기).
    /// 한 프레임에 같은 소리는 한 번, 전체는 <see cref="MaxPerFrame"/>개까지만 — 8명 판에서 소리가 뭉개지지 않게.
    /// 프레임 동안 모았다가 끝에(LateTick) 큰 소리부터 낸다 — 먼저 온 먼 남의 소리가 내 소리(크기 1)를 밀어내지 않게.
    /// </summary>
    public sealed class KnockbackAudio : IKnockbackSound, IInitializable, ILateTickable, IDisposable
    {
        public const int MaxPerFrame = 4;

        private readonly KnockbackThemeKind kind;
        private readonly Dictionary<KnockbackSfx, AudioClip> clips = new Dictionary<KnockbackSfx, AudioClip>();
        private readonly Dictionary<KnockbackSfx, float> pending = new Dictionary<KnockbackSfx, float>();
        private readonly List<KeyValuePair<KnockbackSfx, float>> order = new List<KeyValuePair<KnockbackSfx, float>>();
        private int pendingFrame = -1;
        private GameObject root;
        private AudioSource source;
        private bool disposed;

        //  시험 이음매.
        internal Action<AudioClip, float> playOneShot;
        internal Func<int> frame = () => Time.frameCount;
        internal Func<bool> isMuted = () => AudioListener.volume <= 0f || AudioListener.pause;

        public KnockbackAudio(KnockbackTheme theme)
        {
            kind = theme != null ? theme.Kind : KnockbackThemeKind.Plain;
            playOneShot = (clip, volume) =>
            {
                EnsureSource();
                if (source != null && clip != null) source.PlayOneShot(clip, volume);
            };
        }

        /// <summary>시안 <c>near()</c>: 나는 1, 남은 가까울수록 크게(최소 0.12) × 0.6.</summary>
        public static float Near(bool mine, float distance) => mine ? 1f : Mathf.Max(0.12f, 1f - distance / 24f) * 0.6f;

        public void Initialize()
        {
            foreach (KnockbackSfx sfx in Enum.GetValues(typeof(KnockbackSfx))) ClipOf(sfx);
        }

        public void Play(KnockbackSfx sfx, float volume = 1f)
        {
            if (disposed || isMuted() || volume <= 0f) return;
            int f = frame();
            if (f != pendingFrame) LateTick();
            pendingFrame = f;
            volume = Mathf.Clamp01(volume);
            if (!pending.TryGetValue(sfx, out var had) || volume > had) pending[sfx] = volume;
        }

        public void LateTick()
        {
            if (pending.Count == 0) return;
            order.Clear();
            order.AddRange(pending);
            pending.Clear();
            //  크기가 같으면 먼저 정의된 소리(맞음·내 아픔 쪽)부터 — 순서가 프레임마다 흔들리지 않게.
            order.Sort((a, b) => a.Value != b.Value ? b.Value.CompareTo(a.Value) : a.Key.CompareTo(b.Key));
            if (disposed) return;
            for (int i = 0; i < order.Count && i < MaxPerFrame; i++) playOneShot(ClipOf(order[i].Key), order[i].Value);
        }

        internal AudioClip ClipOf(KnockbackSfx sfx)
        {
            if (disposed) return null;
            if (clips.TryGetValue(sfx, out var clip)) return clip;
            float[] data = FlappySynth.Render(Recipe(sfx, kind), 300 + (int)sfx);
            clip = AudioClip.Create("KnockbackSfx_" + sfx, data.Length, 1, FlappySynth.Rate, false);
            clip.SetData(data, 0);
            clips[sfx] = clip;
            return clip;
        }

        //  시안 tone(f0, f1, d, type, v, delay) — 주파수 미끄럼은 f1/f0 비율.
        private static Part T(float f0, float f1, float d, Wave w, float v, float when = 0f)
            => Part.Tone(f0, d, w, v, when, Mathf.Approximately(f0, f1) ? 0f : f1 / f0);

        //  시안 noise(d, v, type, f0, f1, q, delay).
        private static Part N(float d, float v, Filter type, float f0, float f1, float q = 1f, float when = 0f)
            => Part.Noise(d, v, f0, q, when, type, Mathf.Approximately(f0, f1) ? 0f : f1 / f0);

        private static Part[] Notes(float[] freqs, float d, Wave w, float v, float step, float start = 0f)
        {
            var parts = new Part[freqs.Length];
            for (int k = 0; k < freqs.Length; k++) parts[k] = T(freqs[k], freqs[k], d, w, v, start + k * step);
            return parts;
        }

        /// <summary>조리법. 오락실 = 아이템 시안 L429-438(덮지 않은 것은 기본 세트), 용암·기본 = 용암 시안 L237-253.</summary>
        internal static Part[] Recipe(KnockbackSfx sfx, KnockbackThemeKind theme)
        {
            if (theme == KnockbackThemeKind.Arcade)
            {
                switch (sfx)
                {
                    case KnockbackSfx.Shot: return new[] { T(520, 1560, 0.08f, Wave.Square, 0.08f), T(1040, 2600, 0.06f, Wave.Triangle, 0.08f, 0.03f) };
                    case KnockbackSfx.Hit: return new[] { T(880, 220, 0.12f, Wave.Square, 0.14f), T(330, 110, 0.14f, Wave.Triangle, 0.3f), N(0.08f, 0.2f, Filter.BandPass, 3000, 1200, 2f) };
                    case KnockbackSfx.HitBig: return new[] { T(1320, 1760, 0.08f, Wave.Square, 0.08f, 0.08f), T(120, 50, 0.25f, Wave.Sine, 0.35f) };
                    case KnockbackSfx.Sizzle: return new[] { T(70, 72, 0.14f, Wave.Saw, 0.14f), N(0.14f, 0.14f, Filter.HighPass, 6500, 3800, 0.8f) };
                    case KnockbackSfx.Ko: return new[] { T(900, 80, 0.7f, Wave.Square, 0.13f), N(0.25f, 0.2f, Filter.BandPass, 2500, 500, 2f) };
                    case KnockbackSfx.KoMine: return Notes(new[] { 988f, 1319f, 1568f, 1976f }, 0.12f, Wave.Square, 0.1f, 0.07f, 0.15f);
                    case KnockbackSfx.Blast: return new[] { T(120, 30, 0.7f, Wave.Saw, 0.4f), N(0.6f, 0.45f, Filter.BandPass, 4000, 300, 1f), T(60, 30, 0.6f, Wave.Sine, 0.6f) };
                    case KnockbackSfx.Gong: return Notes(new[] { 523f, 659f, 784f, 1046f, 1319f }, 0.25f, Wave.Square, 0.07f, 0.06f);
                    case KnockbackSfx.Drum: return new[] { T(784, 784, 0.08f, Wave.Square, 0.1f), T(1568, 1568, 0.05f, Wave.Triangle, 0.06f, 0.02f) };
                    case KnockbackSfx.Pick: return Notes(new[] { 784f, 988f, 1175f, 1568f }, 0.1f, Wave.Square, 0.09f, 0.05f);
                    case KnockbackSfx.Bump: return new[] { T(300, 120, 0.08f, Wave.Square, 0.12f) };
                }
            }
            switch (sfx)
            {
                case KnockbackSfx.Shot: return new[] { N(0.18f, 0.35f, Filter.BandPass, 380, 1400, 1.2f), T(240, 110, 0.14f, Wave.Sine, 0.2f) };
                case KnockbackSfx.Hit: return new[] { T(140, 55, 0.2f, Wave.Sine, 0.6f), N(0.12f, 0.4f, Filter.LowPass, 2400, 300, 0.8f) };
                case KnockbackSfx.HitBig: return new[] { N(0.25f, 0.3f, Filter.BandPass, 700, 2600, 1.5f, 0.02f), T(70, 40, 0.3f, Wave.Sine, 0.4f) };
                case KnockbackSfx.Hurt: return new[] { T(110, 45, 0.3f, Wave.Sine, 0.7f), N(0.2f, 0.45f, Filter.LowPass, 900, 150, 0.7f) };
                case KnockbackSfx.Bump: return new[] { T(200, 90, 0.1f, Wave.Sine, 0.25f), N(0.06f, 0.15f, Filter.LowPass, 1500, 400) };
                case KnockbackSfx.Ko: return new[] { N(1.1f, 0.5f, Filter.HighPass, 3200, 1100, 0.7f), T(120, 45, 0.45f, Wave.Sine, 0.55f), N(0.4f, 0.35f, Filter.LowPass, 900, 120, 0.6f, 0.05f) };
                case KnockbackSfx.KoMine: return new[] { T(196, 196, 0.5f, Wave.Triangle, 0.25f, 0.25f), T(294, 294, 0.5f, Wave.Triangle, 0.22f, 0.25f), T(392, 392, 0.6f, Wave.Triangle, 0.2f, 0.33f) };
                case KnockbackSfx.Sizzle: return new[] { N(0.2f, 0.14f, Filter.HighPass, 4800, 3200, 0.8f) };
                case KnockbackSfx.Blast: return new[] { T(85, 32, 0.8f, Wave.Sine, 0.75f), N(0.9f, 0.55f, Filter.LowPass, 1800, 90, 0.6f), N(0.3f, 0.3f, Filter.HighPass, 2000, 6000, 1f, 0.02f) };
                case KnockbackSfx.CrateWhistle: return new[] { T(1500, 380, 1.4f, Wave.Sine, 0.07f) };
                case KnockbackSfx.CrateLand: return new[] { T(90, 40, 0.3f, Wave.Sine, 0.6f), N(0.3f, 0.3f, Filter.LowPass, 700, 100) };
                case KnockbackSfx.Pick: return new[] { T(523, 1046, 0.12f, Wave.Triangle, 0.25f), T(784, 1568, 0.16f, Wave.Triangle, 0.22f, 0.09f) };
                case KnockbackSfx.Drum: return new[] { T(100, 48, 0.25f, Wave.Sine, 0.65f), N(0.08f, 0.25f, Filter.LowPass, 1200, 300) };
                case KnockbackSfx.Gong:
                {
                    float[] f = { 196f, 392f, 588f, 233f };
                    float[] v = { 0.25f, 0.12f, 0.06f, 0.05f };
                    var parts = new Part[5];
                    for (int k = 0; k < 4; k++) parts[k] = T(f[k], f[k] * 0.99f, 1.6f, Wave.Triangle, v[k]);
                    parts[4] = N(0.12f, 0.2f, Filter.BandPass, 2000, 1500, 2f);
                    return parts;
                }
                case KnockbackSfx.Reveal: return new[] { T(330, 330, 0.18f, Wave.Triangle, 0.18f), T(247, 247, 0.3f, Wave.Triangle, 0.18f, 0.18f) };
                case KnockbackSfx.Empty: return new[] { T(180, 140, 0.06f, Wave.Square, 0.06f) };
                //  방패가 막음 — 쇠붙이를 치는 "탱".
                case KnockbackSfx.Block: return new[] { T(1250, 1100, 0.14f, Wave.Triangle, 0.2f), T(620, 600, 0.22f, Wave.Triangle, 0.12f, 0.02f), N(0.05f, 0.12f, Filter.BandPass, 3500, 3000, 2f) };
                // 필살기는 아이템 시안 L500·L506(두 테마 같음).
                case KnockbackSfx.SuperWindup: return new[] { T(300, 900, 0.25f, Wave.Square, 0.08f) };
                case KnockbackSfx.SuperSlam: return new[] { T(140, 40, 0.4f, Wave.Square, 0.3f), N(0.3f, 0.35f, Filter.LowPass, 2500, 200, 0.8f) };
                case KnockbackSfx.Spring: return new[] { T(150, 900, 0.16f, Wave.Triangle, 0.4f), T(620, 480, 0.12f, Wave.Triangle, 0.2f, 0.16f), T(560, 430, 0.14f, Wave.Triangle, 0.12f, 0.28f) };
                case KnockbackSfx.FanfareWin: return Notes(new[] { 392f, 523f, 659f, 784f, 1046f }, 0.28f, Wave.Triangle, 0.26f, 0.13f);
                case KnockbackSfx.FanfareLose: return Notes(new[] { 392f, 349f, 311f, 262f }, 0.28f, Wave.Triangle, 0.26f, 0.13f);
            }
            throw new ArgumentOutOfRangeException(nameof(sfx), sfx, null);
        }

        private void EnsureSource()
        {
            if (root != null || disposed) return;
            root = new GameObject("KnockbackAudio");
            source = root.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (var c in clips.Values) DestroyObject(c);
            clips.Clear();
            DestroyObject(root);
        }

        private static void DestroyObject(UnityEngine.Object o)
        {
            if (o == null) return;
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
