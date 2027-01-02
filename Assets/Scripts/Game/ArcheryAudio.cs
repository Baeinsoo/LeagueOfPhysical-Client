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
        //  번호가 소리의 씨앗이라(ClipOf) 바꾸면 소리도 바뀐다 — 지운 번호는 비워 둔다.
        Splash = 0, Stretch1 = 1, Stretch2 = 2, Stretch3 = 3, Snap = 4, Patter = 5, Whistle = 6, Quack = 7,
        CliffShot = 8, CliffThunk = 9, CliffBull = 10, CliffMiss = 11, CliffTimeUp = 12, CliffWin = 13, Heartbeat = 14,
        Release = 15, Thunk = 22, Wrong = 25, Nice = 26, Draw = 32, TaDa = 36, CliffRoar = 38, Boo = 39,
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
                case ArcherySfx.Thunk: return new[] { T(210, 95, 0.12f, Wave.Triangle, 0.5f), N(0.05f, 0.25f, Filter.BandPass, 1300, 700, 1.5f) };
                case ArcherySfx.Nice: return new[] { T(1046, 1046, 0.09f, Wave.Triangle, 0.26f), T(1318, 1318, 0.09f, Wave.Triangle, 0.26f, 0.08f), T(1568, 1568, 0.3f, Wave.Triangle, 0.3f, 0.16f) };
                case ArcherySfx.TaDa: return new[] { T(587, 587, 0.1f, Wave.Square, 0.08f), T(784, 784, 0.35f, Wave.Square, 0.09f, 0.12f), T(988, 988, 0.35f, Wave.Triangle, 0.16f, 0.12f) };
                //  "뿌우~" — 틀렸다는 걸 웃기게.
                case ArcherySfx.Wrong: return new[] { T(233, 220, 0.2f, Wave.Saw, 0.16f), T(196, 130, 0.42f, Wave.Saw, 0.18f, 0.2f) };
                case ArcherySfx.Boo: return new[] { T(185, 150, 0.7f, Wave.Triangle, 0.14f), T(220, 175, 0.7f, Wave.Triangle, 0.12f), N(0.6f, 0.12f, Filter.LowPass, 700, 350) };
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
