using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;
using Filter = LOP.FlappySynth.Filter;
using Part = LOP.FlappySynth.Part;
using Wave = LOP.FlappySynth.Wave;

namespace LOP
{
    //  앞에 적힌 것일수록 같은 크기일 때 먼저 난다(내 손맛 → 맞은 소리 → 분위기).
    public enum ArcherySfx
    {
        Splash, Stretch1, Stretch2, Stretch3, Snap, Patter, Whistle, Quack,
        CliffShot, CliffThunk, CliffBull, CliffMiss, CliffTimeUp, CliffWin, Heartbeat,
        Release, Balloon, Melon, Plate, Rocket, Bell, Pinata, Thunk, Crunch, Suction, Wrong,
        Nice, Combo1, Combo2, Combo3, Combo4, Golden,
        Draw, Cue, Pop, Whoops, TaDa, Cheer, CliffRoar, Boo, RoundStart, RoundEnd,
    }

    public interface IArcherySound
    {
        void Play(ArcherySfx sfx, float volume = 1f);
    }

    /// <summary>어떤 일에 어떤 소리를 얼마나 크게 낼지. 화면·기기를 모르는 규칙이라 시험이 직접 묻는다.</summary>
    public static class ArcherySoundRules
    {
        /// <summary>남의 소리 크기. 8명이 쏘아도 내 소리가 또렷하게 들려야 한다.</summary>
        public const float OthersVolume = 0.3f;

        public static float VolumeOf(bool mine) => mine ? 1f : OthersVolume;

        /// <summary>과녁이 맞는 소리. 모르는 과녁은 "퍽"으로 떨어진다.</summary>
        public static ArcherySfx HitOf(string code, bool isTrap)
        {
            if (code == ArcheryAppleMan.BodyCode) { return ArcherySfx.Suction; }
            if (isTrap) { return ArcherySfx.Wrong; }
            switch (code)
            {
                case "WaterBalloon": return ArcherySfx.Balloon;
                case "Watermelon": return ArcherySfx.Melon;
                case "Plate": return ArcherySfx.Plate;
                case "Rocket": return ArcherySfx.Rocket;
                case "GoldenBell": return ArcherySfx.Bell;
                case "Pinata": return ArcherySfx.Pinata;
                case ArcheryAppleMan.AppleCode: return ArcherySfx.Crunch;
                default: return ArcherySfx.Thunk;
            }
        }

        /// <summary>이어 맞힌 소리 — 두 번째부터 한 음씩 올라가고 다섯 번째에서 멈춘다. 처음은 없다.</summary>
        public static ArcherySfx? ComboOf(int streak)
            => streak < 2 ? (ArcherySfx?)null : ArcherySfx.Combo1 + Mathf.Min(streak - 2, 3);

        /// <summary>관중이 환호할 과녁인가 — 대박이거나 사과맨의 사과. 황금 타임에 점수만 커진 과녁은 아니다.</summary>
        public static bool IsBigHit(in ArcheryTarget target) => target.IsJackpot || target.LinkedSlot >= 0;

        /// <summary>맞은 뒤 관중 소리. 대박은 누구든 환호, 쏘면 안 되는 것은 야유. 나머지는 조용하다.</summary>
        public static ArcherySfx? CrowdOf(bool isTrap, bool isJackpot)
            => isTrap ? ArcherySfx.Boo : isJackpot ? ArcherySfx.Cheer : (ArcherySfx?)null;
    }

    /// <summary>
    /// 활쏘기 효과음. 넉백처럼 실행 중에 소리를 지어 쓴다(소리 파일 없음). 한 프레임에 같은 소리는 한 번,
    /// 모두 합쳐 <see cref="MaxPerFrame"/>개까지만 내고 큰 소리부터 낸다 — 여럿이 한꺼번에 맞혀도 뭉개지지 않게.
    /// </summary>
    public sealed class ArcheryAudio : IArcherySound, IInitializable, ILateTickable, IDisposable
    {
        public const int MaxPerFrame = 4;

        private readonly Dictionary<ArcherySfx, AudioClip> clips = new Dictionary<ArcherySfx, AudioClip>();
        private readonly Dictionary<ArcherySfx, float> pending = new Dictionary<ArcherySfx, float>();
        private readonly List<KeyValuePair<ArcherySfx, float>> order = new List<KeyValuePair<ArcherySfx, float>>();
        private GameObject root;
        private AudioSource source;
        private bool disposed;

        //  시험 이음매.
        internal Action<AudioClip, float> playOneShot;
        internal Func<bool> isMuted = () => AudioListener.volume <= 0f || AudioListener.pause;

        public ArcheryAudio()
        {
            playOneShot = (clip, volume) =>
            {
                EnsureSource();
                if (source != null && clip != null) { source.PlayOneShot(clip, volume); }
            };
        }

        //  첫 화살에서 끊기지 않게 미리 다 지어 둔다.
        public void Initialize()
        {
            foreach (ArcherySfx sfx in Enum.GetValues(typeof(ArcherySfx))) { ClipOf(sfx); }
        }

        public void Play(ArcherySfx sfx, float volume = 1f)
        {
            if (disposed || volume <= 0f || isMuted()) { return; }
            volume = Mathf.Clamp01(volume);
            if (pending.TryGetValue(sfx, out var had) == false || volume > had) { pending[sfx] = volume; }
        }

        public void LateTick()
        {
            if (pending.Count == 0) { return; }
            order.Clear();
            order.AddRange(pending);
            pending.Clear();
            order.Sort((a, b) => a.Value != b.Value ? b.Value.CompareTo(a.Value) : a.Key.CompareTo(b.Key));
            if (disposed) { return; }
            for (int i = 0; i < order.Count && i < MaxPerFrame; i++)
            {
                playOneShot(ClipOf(order[i].Key), order[i].Value);
            }
        }

        internal AudioClip ClipOf(ArcherySfx sfx)
        {
            if (disposed) { return null; }
            if (clips.TryGetValue(sfx, out var clip)) { return clip; }
            float[] data = FlappySynth.Render(Recipe(sfx), 700 + (int)sfx);
            clip = AudioClip.Create("ArcherySfx_" + sfx, data.Length, 1, FlappySynth.Rate, false);
            clip.SetData(data, 0);
            clips[sfx] = clip;
            return clip;
        }

        //  f0에서 f1로 미끄러지는 음.
        private static Part T(float f0, float f1, float d, Wave w, float v, float when = 0f)
            => Part.Tone(f0, d, w, v, when, Mathf.Approximately(f0, f1) ? 0f : f1 / f0);

        private static Part N(float d, float v, Filter type, float f0, float f1, float q = 1f, float when = 0f)
            => Part.Noise(d, v, f0, q, when, type, Mathf.Approximately(f0, f1) ? 0f : f1 / f0);

        private static Part Hiss(float d, float f, float v) => N(d, v, Filter.BandPass, f, f);

        internal static Part[] Recipe(ArcherySfx sfx)
        {
            switch (sfx)
            {
                //  고무 다리가 "쭈욱" 늘어난다. 칸을 잃을수록 높아진다.
                case ArcherySfx.Stretch1: return Stretch(1);
                case ArcherySfx.Stretch2: return Stretch(2);
                case ArcherySfx.Stretch3: return Stretch(3);
                //  발판이 "툭" 꺾인다.
                case ArcherySfx.Snap: return new[] { N(0.12f, 0.5f, Filter.BandPass, 500, 500, 1f), T(180, 90, 0.12f, Wave.Square, 0.2f) };
                case ArcherySfx.Patter: return Patter();
                case ArcherySfx.Whistle: return new[] { T(1250, 260, 0.62f, Wave.Sine, 0.3f) };
                case ArcherySfx.Quack: return new[] { T(480, 330, 0.09f, Wave.Saw, 0.2f), T(440, 280, 0.12f, Wave.Saw, 0.2f, 0.13f) };
                case ArcherySfx.Splash: return new[] { T(300, 80, 0.16f, Wave.Sine, 0.4f), N(0.6f, 0.42f, Filter.LowPass, 3200, 500), T(420, 900, 0.07f, Wave.Sine, 0.12f, 0.32f), T(520, 1100, 0.06f, Wave.Sine, 0.1f, 0.44f) };
                //  절벽 양궁의 활 — 낮은 "둥"은 폰 스피커로 안 들려서 한 옥타브 위를 조금 섞는다.
                case ArcherySfx.CliffShot: return new[] { T(210, 90, 0.14f, Wave.Triangle, 0.18f), T(420, 180, 0.1f, Wave.Triangle, 0.1f), Hiss(0.12f, 2600, 0.15f), T(95, 60, 0.1f, Wave.Sine, 0.3f) };
                case ArcherySfx.CliffThunk: return new[] { Hiss(0.05f, 1900, 0.55f), Hiss(0.14f, 240, 0.88f), T(150, 55, 0.16f, Wave.Sine, 0.38f), T(300, 140, 0.09f, Wave.Triangle, 0.2f) };
                //  10점에 겹치는 종소리 셋.
                case ArcherySfx.CliffBull: return new[] { T(1046, 1046, 0.5f, Wave.Sine, 0.13f, 0.04f), T(1568, 1568, 0.5f, Wave.Sine, 0.13f, 0.095f), T(2093, 2093, 0.5f, Wave.Sine, 0.13f, 0.15f) };
                //  두근. 낮은 음만으로는 폰 스피커에서 안 들려 한 옥타브 위를 섞는다.
                case ArcherySfx.Heartbeat: return new[] { T(95, 55, 0.13f, Wave.Sine, 0.6f), T(190, 110, 0.09f, Wave.Triangle, 0.22f), T(80, 48, 0.15f, Wave.Sine, 0.45f, 0.2f), T(160, 95, 0.1f, Wave.Triangle, 0.16f, 0.2f) };
                case ArcherySfx.CliffMiss: return new[] { Hiss(0.1f, 700, 0.2f) };
                case ArcherySfx.CliffTimeUp: return new[] { T(170, 90, 0.45f, Wave.Square, 0.08f) };
                case ArcherySfx.CliffWin: return new[] { Hiss(0.4f, 700, 0.9f), T(659, 659, 0.25f, Wave.Square, 0.05f), T(880, 880, 0.25f, Wave.Square, 0.05f, 0.07f), T(1175, 1175, 0.25f, Wave.Square, 0.05f, 0.14f) };
                case ArcherySfx.CliffRoar: return new[] { Hiss(1.1f, 800, 0.2f), Hiss(1.4f, 1500, 0.12f) };
                //  시위 "팅" + 화살이 떠나는 바람.
                case ArcherySfx.Release: return new[] { T(330, 165, 0.16f, Wave.Triangle, 0.38f), T(660, 330, 0.07f, Wave.Square, 0.05f), N(0.2f, 0.26f, Filter.BandPass, 1400, 5200, 1.2f, 0.01f) };
                //  활대가 휘는 삐걱임 — 조준을 방해하지 않게 작게.
                case ArcherySfx.Draw: return new[] { T(95, 150, 0.32f, Wave.Saw, 0.05f), N(0.3f, 0.06f, Filter.BandPass, 500, 1100, 3f) };
                case ArcherySfx.Balloon: return new[] { T(900, 160, 0.07f, Wave.Sine, 0.4f), N(0.05f, 0.35f, Filter.HighPass, 2500, 2500), N(0.32f, 0.24f, Filter.BandPass, 1600, 500, 1.2f, 0.04f) };
                case ArcherySfx.Melon: return new[] { T(170, 62, 0.16f, Wave.Sine, 0.6f), N(0.22f, 0.4f, Filter.LowPass, 1500, 260), N(0.12f, 0.16f, Filter.BandPass, 2600, 1200, 2f, 0.03f) };
                case ArcherySfx.Plate: return new[] { N(0.05f, 0.3f, Filter.HighPass, 4200, 4200), T(2350, 2200, 0.2f, Wave.Triangle, 0.15f), T(3120, 2950, 0.16f, Wave.Triangle, 0.11f, 0.03f), T(1780, 1700, 0.18f, Wave.Triangle, 0.1f, 0.06f) };
                case ArcherySfx.Rocket: return new[] { T(420, 1500, 0.34f, Wave.Sine, 0.12f), T(90, 34, 0.5f, Wave.Sine, 0.6f, 0.35f), N(0.55f, 0.4f, Filter.LowPass, 2400, 160, 0.7f, 0.35f), N(0.4f, 0.12f, Filter.HighPass, 5200, 3600, 1f, 0.5f) };
                case ArcherySfx.Bell: return new[] { T(1175, 1175, 1.3f, Wave.Sine, 0.32f), T(2350, 2350, 0.8f, Wave.Sine, 0.14f), T(3130, 3130, 0.5f, Wave.Sine, 0.09f), N(0.03f, 0.2f, Filter.BandPass, 4000, 4000, 2f) };
                case ArcherySfx.Pinata: return new[] { N(0.12f, 0.4f, Filter.LowPass, 1800, 400), T(523, 523, 0.12f, Wave.Triangle, 0.24f, 0.05f), T(659, 659, 0.12f, Wave.Triangle, 0.24f, 0.12f), T(784, 784, 0.12f, Wave.Triangle, 0.24f, 0.19f), T(1046, 1046, 0.3f, Wave.Triangle, 0.26f, 0.26f) };
                case ArcherySfx.Thunk: return new[] { T(210, 95, 0.12f, Wave.Triangle, 0.5f), N(0.05f, 0.25f, Filter.BandPass, 1300, 700, 1.5f) };
                case ArcherySfx.Crunch: return new[] { N(0.06f, 0.45f, Filter.BandPass, 3200, 1400, 1.5f), N(0.09f, 0.3f, Filter.BandPass, 1800, 800, 1.5f, 0.05f), T(300, 120, 0.12f, Wave.Triangle, 0.3f), T(784, 784, 0.12f, Wave.Triangle, 0.2f, 0.14f), T(1175, 1175, 0.28f, Wave.Triangle, 0.22f, 0.24f) };
                //  흡착판이 "뽁".
                case ArcherySfx.Suction: return new[] { T(180, 620, 0.07f, Wave.Sine, 0.6f), T(620, 240, 0.05f, Wave.Sine, 0.35f, 0.07f), T(196, 130, 0.35f, Wave.Saw, 0.12f, 0.18f) };
                case ArcherySfx.Nice: return new[] { T(1046, 1046, 0.09f, Wave.Triangle, 0.26f), T(1318, 1318, 0.09f, Wave.Triangle, 0.26f, 0.08f), T(1568, 1568, 0.3f, Wave.Triangle, 0.3f, 0.16f) };
                case ArcherySfx.Combo1: return Combo(659);
                case ArcherySfx.Combo2: return Combo(784);
                case ArcherySfx.Combo3: return Combo(880);
                case ArcherySfx.Combo4: return Combo(1046);
                case ArcherySfx.Golden: return new[] { T(523, 523, 0.12f, Wave.Square, 0.12f), T(659, 659, 0.12f, Wave.Square, 0.12f, 0.11f), T(784, 784, 0.12f, Wave.Square, 0.12f, 0.22f), T(1046, 1046, 0.5f, Wave.Square, 0.14f, 0.33f), T(1318, 1318, 0.5f, Wave.Triangle, 0.2f, 0.33f), N(0.5f, 0.08f, Filter.HighPass, 6000, 8000, 1f, 0.33f) };
                case ArcherySfx.Whoops: return new[] { T(500, 900, 0.12f, Wave.Sine, 0.22f), T(900, 420, 0.16f, Wave.Sine, 0.18f, 0.12f) };
                case ArcherySfx.TaDa: return new[] { T(587, 587, 0.1f, Wave.Square, 0.08f), T(784, 784, 0.35f, Wave.Square, 0.09f, 0.12f), T(988, 988, 0.35f, Wave.Triangle, 0.16f, 0.12f) };
                //  "뿌우~" — 틀렸다는 걸 웃기게.
                case ArcherySfx.Wrong: return new[] { T(233, 220, 0.2f, Wave.Saw, 0.16f), T(196, 130, 0.42f, Wave.Saw, 0.18f, 0.2f) };
                case ArcherySfx.Cue: return new[] { T(700, 700, 0.06f, Wave.Triangle, 0.14f), T(700, 700, 0.06f, Wave.Triangle, 0.14f, 0.16f) };
                case ArcherySfx.Pop: return new[] { T(300, 980, 0.09f, Wave.Sine, 0.32f), N(0.12f, 0.12f, Filter.HighPass, 4000, 6000, 1f, 0.03f) };
                case ArcherySfx.Cheer: return new[] { N(0.9f, 0.2f, Filter.BandPass, 900, 1500, 0.8f), N(0.7f, 0.14f, Filter.BandPass, 2100, 1700, 1f, 0.15f), T(1500, 2300, 0.2f, Wave.Sine, 0.05f, 0.2f) };
                case ArcherySfx.Boo: return new[] { T(185, 150, 0.7f, Wave.Triangle, 0.14f), T(220, 175, 0.7f, Wave.Triangle, 0.12f), N(0.6f, 0.12f, Filter.LowPass, 700, 350) };
                case ArcherySfx.RoundStart: return new[] { T(392, 392, 0.14f, Wave.Triangle, 0.24f), T(587, 587, 0.14f, Wave.Triangle, 0.24f, 0.13f), T(784, 784, 0.32f, Wave.Triangle, 0.26f, 0.26f) };
                case ArcherySfx.RoundEnd: return new[] { T(784, 784, 0.12f, Wave.Triangle, 0.22f), T(659, 659, 0.12f, Wave.Triangle, 0.22f, 0.12f), T(988, 988, 0.4f, Wave.Triangle, 0.24f, 0.24f) };
            }
            throw new ArgumentOutOfRangeException(nameof(sfx), sfx, null);
        }

        private static Part[] Stretch(int n) => new[]
        {
            T(300 + n * 120, 620 + n * 170, 0.2f, Wave.Sine, 0.3f),
            T(560 + n * 150, 330 + n * 100, 0.16f, Wave.Triangle, 0.2f, 0.19f),
            N(0.05f, 0.12f, Filter.BandPass, 900, 900, 1f),
        };

        //  허공을 달리는 "다다다" — 발이 여덟 번 구른다.
        private static Part[] Patter()
        {
            var steps = new Part[8];
            for (int i = 0; i < steps.Length; i++)
            {
                float f = i % 2 == 0 ? 620f : 520f;
                steps[i] = T(f, f * 0.8f, 0.035f, Wave.Square, 0.16f, i * 0.058f);
            }
            return steps;
        }

        private static Part[] Combo(float f) => new[] { T(f, f, 0.08f, Wave.Triangle, 0.24f), T(f * 2f, f * 2f, 0.14f, Wave.Sine, 0.14f, 0.04f) };

        private void EnsureSource()
        {
            if (root != null || disposed) { return; }
            root = new GameObject("ArcheryAudio");
            source = root.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
        }

        public void Dispose()
        {
            if (disposed) { return; }
            disposed = true;
            foreach (var clip in clips.Values) { DestroyObject(clip); }
            clips.Clear();
            DestroyObject(root);
        }

        private static void DestroyObject(UnityEngine.Object o)
        {
            if (o == null) { return; }
            if (UnityEngine.Application.isPlaying) { UnityEngine.Object.Destroy(o); }
            else { UnityEngine.Object.DestroyImmediate(o); }
        }
    }
}
