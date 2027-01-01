using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;
using Filter = LOP.FlappySynth.Filter;
using Part = LOP.FlappySynth.Part;
using Random = UnityEngine.Random;
using Wave = LOP.FlappySynth.Wave;

namespace LOP
{
    public enum BrickWallSfx
    {
        //  도자기: 깨짐 셋, 조각이 바닥에 부딪히는 짤랑 넷.
        Crack0, Crack1, Crack2, Clack0, Clack1, Clack2, Clack3,
        //  한 방: 빨아들임, 쾅, 쿵, 똑, 뿅.
        Suck, Mega, Thud, ThudFar, Knock, Pyong,
        //  충전과 콤보: 띵, 다 참, 식음.
        Tick, Full, Fizz,
        //  틀림: 무쇠, 휙, 머리 띠용, 남의 무쇠.
        Clang, Whoosh, Bonk, ClangFar,
        Beep, Go, Cheer, Finish, Heart, RankUp, RankDown,
        //  콤보를 이은 채 여러 층을 터뜨릴 때 겹치는 반짝임과 낮은 쿵, 식기 직전 똑딱.
        Shine, Boom, Clock,
        //  큰 장독: 칠 때마다 짤랑 셋, 마지막에 와르르.
        Coin0, Coin1, Coin2, Coins,
    }

    /// <summary>HUD와 생기 연출이 소리 자리를 부르는 창구.</summary>
    public interface IBrickWallSound
    {
        void PlayCountBeat();
        void PlayGo();
        /// <summary>추월(true)·추월당함(false).</summary>
        void PlayRank(bool up);
        /// <summary>막판 심장 박자.</summary>
        void PlayHeart();
        /// <summary>관중 환호(입장 시작·판 끝).</summary>
        void PlayCrowd();
    }

    /// <summary>
    /// 장독 와장창 소리. 도자기는 어긋난 높은 울림 여럿 + 짧은 잡음, 큰 한 방은 낮은 쿵을 얹는다(시안 14를 <see cref="FlappySynth"/> 조각으로 옮김).
    /// 무엇을 언제 낼지는 그림(<see cref="BrickJarView.Sounded"/>)이 정한다. 한 프레임에 같은 소리는 한 번, 전체는 <see cref="MaxPerFrame"/>개까지만.
    /// 2D 소리, 기기 음량·음소거(<see cref="AudioListener"/>)를 따른다.
    /// </summary>
    public sealed class BrickWallAudio : IBrickWallSound, IInitializable, IDisposable
    {
        public const int MaxPerFrame = 6;
        public const float FarVolume = 0.35f;
        //  조각 소리는 따로 돌려 써서 큰 소리를 끊지 않는다.
        private const int Voices = 14, ClackVoices = 8;
        private const float ClackGapMin = 0.022f, ClackGapMax = 0.05f, ClackFloor = 0.12f;

        private readonly BrickJarView view;
        private readonly Dictionary<BrickWallSfx, AudioClip> clips = new Dictionary<BrickWallSfx, AudioClip>();
        private readonly HashSet<BrickWallSfx> playedInFrame = new HashSet<BrickWallSfx>();
        private GameObject root;
        private AudioSource[] voices, clackVoices;
        private int nextVoice, nextClack, clacks;
        private float clackAt;
        private int frameOfCount = -1, countInFrame;
        private bool disposed;

        //  시험 이음매.
        internal Action<AudioClip, float, float, bool> play;
        internal Func<int> frame = () => Time.frameCount;
        internal Func<float> clock = () => Time.unscaledTime;
        internal Func<bool> isMuted = () => AudioListener.volume <= 0f || AudioListener.pause;

        public BrickWallAudio(BrickJarView view)
        {
            this.view = view;
            play = PlayOnVoice;
            if (view == null) return;
            view.Sounded += Play;
            view.Clacked += Clack;
        }

        /// <summary>스코프가 지어질 때 클립을 다 짓는다 — 첫 쿵에서 짓느라 끊기지 않게.</summary>
        public void Initialize()
        {
            foreach (BrickWallSfx sfx in Enum.GetValues(typeof(BrickWallSfx))) ClipOf(sfx);
        }

        internal AudioClip ClipOf(BrickWallSfx sfx)
        {
            if (disposed) return null;
            if (clips.TryGetValue(sfx, out var clip)) return clip;
            float[] data = FlappySynth.Render(Recipe(sfx), 100 + (int)sfx);
            //  여러 겹이 겹쳐 넘치는 곳을 둥글게 누른다.
            for (int i = 0; i < data.Length; i++) data[i] = (float)Math.Tanh(data[i]);
            clip = AudioClip.Create("BrickWallSfx_" + sfx, data.Length, 1, FlappySynth.Rate, false);
            clip.SetData(data, 0);
            clips[sfx] = clip;
            return clip;
        }

        // ── 조리법 ────────────────────────────────────────

        internal static Part[] Recipe(BrickWallSfx sfx)
        {
            var mix = new List<Part>();
            var random = new System.Random(5 + (int)sfx);
            switch (sfx)
            {
                case BrickWallSfx.Crack0:
                case BrickWallSfx.Crack1:
                case BrickWallSfx.Crack2:
                    Clay(mix, random, 0f, 0.55f, 1f + (sfx - BrickWallSfx.Crack0) * 0.07f, 0.10f);
                    Sweep(mix, 0f, 210f, 60f, 0.12f, 0.55f);
                    mix.Add(Part.Noise(0.06f, 0.5f, 4200f, 0.6f));
                    Bits(mix, random, 0.05f, 0.22f, 6, 0.14f);
                    break;
                case BrickWallSfx.Clack0:
                case BrickWallSfx.Clack1:
                case BrickWallSfx.Clack2:
                case BrickWallSfx.Clack3:
                {
                    int k = sfx - BrickWallSfx.Clack0;
                    Clay(mix, random, 0f, 0.55f, 1.9f + k * 0.28f, 0.035f);
                    mix.Add(Part.Noise(0.02f, 0.45f, 6000f, 0.6f));
                    if (k % 2 == 1) Clay(mix, random, 0.035f, 0.22f, 2.3f + k * 0.2f, 0.02f);
                    break;
                }
                case BrickWallSfx.Suck:
                    //  갈수록 커지는 바람 — 짧은 잡음을 점점 크게 이어 붙인다.
                    for (int i = 0; i < 5; i++) mix.Add(Part.Noise(0.05f, 0.02f + 0.035f * i, 1200f + 500f * i, 0.7f, i * 0.028f));
                    break;
                case BrickWallSfx.Mega:
                    Sweep(mix, 0f, 120f, 26f, 0.75f, 1.0f);
                    Sweep(mix, 0f, 300f, 50f, 0.14f, 0.5f);
                    for (int k = 0; k < 4; k++) Clay(mix, random, k * 0.004f, 0.5f, 0.74f + k * 0.16f, 0.22f);
                    mix.Add(Part.Noise(0.22f, 0.75f, 900f, 0.5f, 0f, Filter.LowPass));
                    mix.Add(Part.Noise(0.8f, 0.28f, 3800f, 0.5f, 0.01f));
                    Bits(mix, random, 0.16f, 1.1f, 46, 0.17f);
                    break;
                case BrickWallSfx.Thud:
                    Sweep(mix, 0f, 95f, 30f, 0.34f, 0.95f);
                    mix.Add(Part.Noise(0.25f, 0.4f, 420f, 0.7f, 0f, Filter.LowPass));
                    break;
                case BrickWallSfx.ThudFar:
                    mix.Add(Part.Tone(100f, 0.2f, Wave.Sine, 0.1f, 0f, 0.5f));
                    break;
                case BrickWallSfx.Knock:
                    Clay(mix, random, 0f, 0.4f, 0.55f, 0.07f);
                    Sweep(mix, 0f, 170f, 70f, 0.1f, 0.6f);
                    mix.Add(Part.Noise(0.035f, 0.3f, 2200f, 0.6f));
                    break;
                case BrickWallSfx.Pyong:
                    //  위로 튀었다가 내려오는 뿅.
                    mix.Add(Part.Tone(620f, 0.09f, Wave.Triangle, 0.5f, 0f, 2.07f));
                    mix.Add(Part.Tone(1285f, 0.24f, Wave.Sine, 0.34f, 0.065f, 0.5f));
                    mix.Add(Part.Tone(2570f, 0.16f, Wave.Sine, 0.10f, 0.065f, 0.5f));
                    break;
                case BrickWallSfx.Tick:
                    mix.Add(Part.Tone(700f, 0.17f, Wave.Sine, 0.35f));
                    mix.Add(Part.Tone(1400f, 0.10f, Wave.Sine, 0.12f));
                    break;
                case BrickWallSfx.Full:
                    for (int i = 0; i < 4; i++) mix.Add(Part.Tone(523f * Chord[i], 0.8f, Wave.Sine, 0.2f, i * 0.045f));
                    Sweep(mix, 0f, 90f, 420f, 0.4f, 0.22f);
                    break;
                case BrickWallSfx.Fizz:
                    mix.Add(Part.Noise(0.6f, 0.3f, 5200f, 0.5f));
                    Sweep(mix, 0f, 420f, 120f, 0.35f, 0.16f);
                    break;
                case BrickWallSfx.Clang:
                    foreach (float f in new[] { 640f, 1012f, 1530f, 2210f }) mix.Add(Part.Tone(f, 0.75f, Wave.Sine, 0.14f));
                    mix.Add(Part.Noise(0.03f, 0.4f, 5000f, 0.6f));
                    break;
                case BrickWallSfx.ClangFar:
                    mix.Add(Part.Tone(1012f, 0.2f, Wave.Sine, 0.08f));
                    mix.Add(Part.Tone(1530f, 0.16f, Wave.Sine, 0.05f));
                    break;
                case BrickWallSfx.Whoosh:
                    mix.Add(Part.Noise(0.10f, 0.10f, 700f, 0.7f));
                    mix.Add(Part.Noise(0.16f, 0.26f, 1500f, 0.7f, 0.06f));
                    break;
                case BrickWallSfx.Bonk:
                    //  머리를 맞는 "띠요용" — 오르내리는 짧은 음을 이어 떨림을 낸다.
                    for (int i = 0; i < 5; i++)
                        mix.Add(Part.Tone(i % 2 == 0 ? 300f : 430f, 0.13f, Wave.Sine, 0.38f * Mathf.Pow(0.68f, i), i * 0.072f, i % 2 == 0 ? 1.45f : 0.62f));
                    break;
                case BrickWallSfx.Beep:
                    mix.Add(Part.Tone(660f, 0.2f, Wave.Sine, 0.3f));
                    break;
                case BrickWallSfx.Go:
                    mix.Add(Part.Tone(990f, 0.5f, Wave.Sine, 0.3f));
                    mix.Add(Part.Tone(1320f, 0.5f, Wave.Sine, 0.2f));
                    Sweep(mix, 0f, 160f, 50f, 0.25f, 0.7f);
                    break;
                case BrickWallSfx.Cheer:
                    //  함성은 부풀었다 사그라든다 — 겹친 잡음 넷을 조금씩 늦게 얹는다.
                    mix.Add(Part.Noise(1.0f, 0.10f, 900f, 0.7f));
                    mix.Add(Part.Noise(1.5f, 0.16f, 1300f, 0.7f, 0.12f));
                    mix.Add(Part.Noise(1.7f, 0.12f, 1800f, 0.8f, 0.3f));
                    mix.Add(Part.Noise(1.6f, 0.05f, 2600f, 1f, 0.45f));
                    break;
                case BrickWallSfx.Finish:
                    for (int i = 0; i < Chord.Length; i++) mix.Add(Part.Tone(392f * Chord[i], 1.2f, Wave.Sine, 0.2f, i * 0.1f));
                    break;
                case BrickWallSfx.Heart:
                    //  쿵-쿵 두 번(낮은 사인 미끄럼) + 짧은 딸깍.
                    mix.Add(Part.Tone(72f, 0.11f, Wave.Sine, 0.45f, 0f, 48f / 72f));
                    mix.Add(Part.Tone(66f, 0.13f, Wave.Sine, 0.32f, 0.15f, 44f / 66f));
                    mix.Add(Part.Noise(0.04f, 0.06f, 1900f, 1.5f, 0.02f));
                    mix.Add(Part.Noise(0.04f, 0.05f, 2100f, 1.5f, 0.17f));
                    break;
                case BrickWallSfx.RankUp:
                    mix.Add(Part.Tone(660f, 0.09f, Wave.Triangle, 0.08f, 0f, 1.5f));
                    mix.Add(Part.Tone(990f, 0.12f, Wave.Triangle, 0.08f, 0.07f, 1320f / 990f));
                    break;
                case BrickWallSfx.RankDown:
                    mix.Add(Part.Tone(420f, 0.16f, Wave.Triangle, 0.05f, 0f, 300f / 420f));
                    break;
                case BrickWallSfx.Shine:
                    //  위로 쏟아져 오르는 종소리. 폰 스피커에서도 또렷한 높이.
                    for (int i = 0; i < 9; i++)
                    {
                        float f = 784f * Chord[i % 5] * (i < 5 ? 1f : 2f);
                        mix.Add(Part.Tone(f, 0.5f, Wave.Sine, 0.17f, i * 0.035f));
                        mix.Add(Part.Tone(f * 2.76f, 0.16f, Wave.Sine, 0.05f, i * 0.035f));
                    }
                    Bits(mix, random, 0.25f, 0.6f, 14, 0.07f);
                    break;
                case BrickWallSfx.Boom:
                    Sweep(mix, 0f, 150f, 34f, 0.7f, 1f);
                    Sweep(mix, 0f, 420f, 90f, 0.12f, 0.5f);
                    mix.Add(Part.Noise(0.5f, 0.55f, 320f, 0.6f, 0f, Filter.LowPass));
                    break;
                case BrickWallSfx.Clock:
                    mix.Add(Part.Tone(1500f, 0.035f, Wave.Triangle, 0.5f, 0f, 0.7f));
                    mix.Add(Part.Noise(0.012f, 0.35f, 3200f, 1f));
                    break;
                case BrickWallSfx.Coin0:
                case BrickWallSfx.Coin1:
                case BrickWallSfx.Coin2:
                {
                    int k = sfx - BrickWallSfx.Coin0;
                    for (int i = 0; i < 3; i++)
                    {
                        float at = i * (0.035f + 0.01f * k);
                        mix.Add(Part.Tone(2500f + k * 330f + i * 190f, 0.22f, Wave.Sine, 0.16f, at));
                        mix.Add(Part.Tone(4100f + k * 470f, 0.14f, Wave.Sine, 0.10f, at));
                    }
                    break;
                }
                case BrickWallSfx.Coins:
                    for (int i = 0; i < 46; i++)
                    {
                        float at = Mathf.Pow((float)random.NextDouble(), 1.3f) * 1.2f;
                        mix.Add(Part.Tone(2300f + (float)random.NextDouble() * 2300f, 0.16f, Wave.Sine, 0.13f * (1.4f - at), at));
                    }
                    break;
            }
            return mix.ToArray();
        }

        private static readonly float[] Chord = { 1f, 1.26f, 1.5f, 2f, 2.52f };

        //  도자기 울림: 서로 어긋난 높은 음 다섯.
        private static void Clay(List<Part> mix, System.Random random, float at, float volume, float pitch, float seconds)
        {
            foreach (float f in new[] { 1180f, 1930f, 2740f, 3890f, 5230f })
                mix.Add(Part.Tone(f * pitch * (1f + (float)random.NextDouble() * 0.05f), seconds * (1.3f - f / 6500f) * 1.7f, Wave.Sine, volume * 0.34f, at));
        }

        //  잔 조각이 흩어져 구르는 소리.
        private static void Bits(List<Part> mix, System.Random random, float at, float span, int count, float volume)
        {
            for (int i = 0; i < count; i++)
            {
                float k = Mathf.Pow((float)random.NextDouble(), 1.4f);
                mix.Add(Part.Tone(2200f + (float)random.NextDouble() * 3800f, 0.085f, Wave.Sine, volume * (1f - k * 0.7f), at + k * span));
            }
        }

        private static void Sweep(List<Part> mix, float at, float from, float to, float seconds, float volume) =>
            mix.Add(Part.Tone(from, seconds * 1.8f, Wave.Sine, volume, at, to / from));

        // ── 내기 ──────────────────────────────────────────

        public void Play(BrickWallSfx sfx, float volume = 1f, float pitch = 1f)
        {
            if (disposed || isMuted()) return;
            int now = frame();
            if (now != frameOfCount)
            {
                frameOfCount = now;
                countInFrame = 0;
                playedInFrame.Clear();
            }
            if (countInFrame >= MaxPerFrame || !playedInFrame.Add(sfx)) return;
            countInFrame++;
            play(ClipOf(sfx), volume, pitch, false);
        }

        /// <summary>조각이 바닥에 부딪힘. 아주 촘촘하게는 내지 않는다.</summary>
        internal void Clack(bool small, float power)
        {
            if (disposed || isMuted() || power < ClackFloor || clock() < clackAt) return;
            clackAt = clock() + Random.Range(ClackGapMin, ClackGapMax);
            float volume = (0.10f + 0.30f * power) * (small ? 0.6f : 1f);
            play(ClipOf(BrickWallSfx.Clack0 + clacks++ % 4), volume, Random.Range(0.8f, 1.25f) * (small ? 1.35f : 1f), true);
        }

        public void PlayCountBeat() => Play(BrickWallSfx.Beep, 0.5f);
        public void PlayGo() => Play(BrickWallSfx.Go, 0.8f);
        public void PlayRank(bool up) => Play(up ? BrickWallSfx.RankUp : BrickWallSfx.RankDown);
        public void PlayHeart() => Play(BrickWallSfx.Heart);
        public void PlayCrowd() => Play(BrickWallSfx.Cheer);

        private void PlayOnVoice(AudioClip clip, float volume, float pitch, bool clack)
        {
            EnsureVoices();
            if (clip == null || voices == null) return;
            var source = clack ? clackVoices[nextClack++ % ClackVoices] : voices[nextVoice++ % Voices];
            source.clip = clip;
            source.volume = volume;
            source.pitch = pitch;
            source.Play();
        }

        private void EnsureVoices()
        {
            if (root != null || disposed) return;
            root = new GameObject("BrickWallAudio");
            voices = MakeVoices(Voices);
            clackVoices = MakeVoices(ClackVoices);
        }

        private AudioSource[] MakeVoices(int count)
        {
            var made = new AudioSource[count];
            for (int i = 0; i < count; i++)
            {
                made[i] = root.AddComponent<AudioSource>();
                made[i].playOnAwake = false;
                made[i].spatialBlend = 0f;
            }
            return made;
        }

        internal bool HasSource => root != null;

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (view != null)
            {
                view.Sounded -= Play;
                view.Clacked -= Clack;
            }
            BrickWallLook.Kill(root);
            root = null;
            voices = clackVoices = null;
            foreach (var clip in clips.Values) BrickWallLook.Kill(clip);
            clips.Clear();
        }
    }
}
