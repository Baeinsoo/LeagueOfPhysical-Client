using System;
using System.Collections.Generic;
using LOP.TriGrab.Brick;
using UnityEngine;
using VContainer.Unity;
using Part = LOP.FlappySynth.Part;
using Wave = LOP.FlappySynth.Wave;
using Filter = LOP.FlappySynth.Filter;

namespace LOP
{
    public enum BrickWallSfx
    {
        Hit, Crack, Junk, Clang, Boing, ClangFar, Thud, ThudFar, Beep, Go, Fast, Finish,
        Combo0, Combo1, Combo2, Combo3, Combo4, Combo5, Combo6,
        //  생기 연출 — 뒤에 붙여 앞 소리들의 잡음 씨앗(번호)이 바뀌지 않게 한다.
        Heart, RankUp, RankDown, Crowd,
        //  매 타격(시안 v7): 빠름 판정, 번개 연속 알림, 조각이 숫자에 닿는 톡.
        Quick, ZapUp, Tick,
    }

    /// <summary>HUD가 소리 자리를 부르는 창구(콤보 단계·번개·카운트다운은 HUD 값이 알고 있다).</summary>
    public interface IBrickWallSound
    {
        void PlayComboTier(int combo);
        void PlayBolt();
        void PlayCountBeat();
        void PlayGo();
        /// <summary>추월(true)·추월당함(false).</summary>
        void PlayRank(bool up);
        /// <summary>막판 심장 박자.</summary>
        void PlayHeart();
        /// <summary>관중 환호(입장 시작·판 끝).</summary>
        void PlayCrowd();
        /// <summary>깨진 조각이 '남은 벽돌' 숫자에 닿는 톡(콤보만큼 높아진다).</summary>
        void PlayTick(int combo);
    }

    /// <summary>
    /// 벽 허물기 소리(시안 v5 WebAudio 합성을 <see cref="FlappySynth"/>의 같은 발진기·잡음으로 옮김). 맵 24 스코프에서만 만든다.
    /// 내 일은 또렷하게, 남의 일은 일부(틀림 땡·입장 때 남의 탑 쿵)만 작게. 한 프레임에 같은 소리는 한 번, 전체는 <see cref="MaxPerFrame"/>개까지만.
    /// 2D 소리, 기기 음량·음소거(<see cref="AudioListener"/>)를 따른다.
    /// </summary>
    public sealed class BrickWallAudio : IBrickWallSound, IInitializable, IDisposable
    {
        public const int MaxPerFrame = 4;
        public const float FarVolume = 0.35f;

        private static readonly int[] TierCombos = { 3, 5, 10, 15, 20, 30 };

        private readonly BrickWallTowersView view;
        private readonly Dictionary<BrickWallSfx, AudioClip> clips = new Dictionary<BrickWallSfx, AudioClip>();
        //  높이를 올린 타격음·톡(콤보 0~12). 소스 하나로 PlayOneShot을 쓰니 높이는 클립마다 따로 짓는다.
        private readonly Dictionary<int, AudioClip> pitched = new Dictionary<int, AudioClip>();
        private GameObject root;
        private AudioSource source;
        private int frameOfCount = -1, countInFrame;
        private readonly HashSet<BrickWallSfx> playedInFrame = new HashSet<BrickWallSfx>();
        private bool disposed;

        //  시험 이음매.
        internal Action<AudioClip, float> playOneShot;
        internal Func<int> frame = () => Time.frameCount;
        internal Func<bool> isMuted = () => AudioListener.volume <= 0f || AudioListener.pause;

        public BrickWallAudio(BrickWallTowersView view)
        {
            this.view = view;
            playOneShot = (clip, volume) =>
            {
                EnsureSource();
                if (source != null && clip != null) source.PlayOneShot(clip, volume);
            };
            if (view != null) view.Fx += OnFx;
        }

        /// <summary>스코프가 지어질 때 클립을 다 짓는다 — 첫 쿵에서 짓느라 끊기지 않게.</summary>
        public void Initialize()
        {
            foreach (BrickWallSfx sfx in Enum.GetValues(typeof(BrickWallSfx))) ClipOf(sfx);
            for (int c = 1; c <= PitchSteps; c++)
            {
                PitchedClipOf(BrickWallSfx.Hit, c);
                PitchedClipOf(BrickWallSfx.Tick, c);
            }
        }

        public const int PitchSteps = 12;

        /// <summary>콤보만큼 높인 타격음·톡. 콤보 0이면 기본 클립.</summary>
        internal AudioClip PitchedClipOf(BrickWallSfx sfx, int combo)
        {
            int step = Mathf.Clamp(combo, 0, PitchSteps);
            if (disposed) return null;
            if (step == 0) return ClipOf(sfx);
            int key = (int)sfx * 100 + step;
            if (pitched.TryGetValue(key, out var clip)) return clip;
            float[] data = FlappySynth.Render(Recipe(sfx, BrickWallHitGrade.PitchRatio(step)), 100 + (int)sfx);
            clip = AudioClip.Create("BrickWallSfx_" + sfx + "_" + step, data.Length, 1, FlappySynth.Rate, false);
            clip.SetData(data, 0);
            pitched[key] = clip;
            return clip;
        }

        internal AudioClip ClipOf(BrickWallSfx sfx)
        {
            if (disposed) return null;
            if (clips.TryGetValue(sfx, out var clip)) return clip;
            float[] data = FlappySynth.Render(Recipe(sfx), 100 + (int)sfx);
            clip = AudioClip.Create("BrickWallSfx_" + sfx, data.Length, 1, FlappySynth.Rate, false);
            clip.SetData(data, 0);
            clips[sfx] = clip;
            return clip;
        }

        /// <summary>콤보 단계(3·5·10·15·20·30)의 번호. 30 넘어 10마다는 6. 단계가 아니면 -1.</summary>
        public static int TierIndex(int combo)
        {
            int i = Array.IndexOf(TierCombos, combo);
            if (i >= 0) return i;
            return combo > 30 && combo % 10 == 0 ? 6 : -1;
        }

        internal static Part[] Recipe(BrickWallSfx sfx) => Recipe(sfx, 1f);

        /// <summary><paramref name="pitch"/>: 이어서 맞힐수록 높아지는 몫(타격음·톡만 쓴다 — 시안처럼 낮은 쿵은 제곱근만 오른다).</summary>
        internal static Part[] Recipe(BrickWallSfx sfx, float pitch)
        {
            switch (sfx)
            {
                case BrickWallSfx.Hit:
                {
                    float low = 190f * Mathf.Sqrt(pitch);
                    return new[]
                    {
                        Part.Tone(low, 0.14f, Wave.Sine, 0.5f, 0f, 55f / low),
                        Part.Noise(0.09f, 0.35f, 1500f, 0.7f, 0f, Filter.LowPass),
                        Part.Noise(0.05f, 0.1f, 3200f, 1f, 0.01f),
                        Part.Tone(520f * pitch, 0.06f, Wave.Triangle, 0.05f, 0f, 1.5f),
                    };
                }
                case BrickWallSfx.Tick:
                    return new[] { Part.Tone(1500f * pitch, 0.04f, Wave.Sine, 0.03f) };
                case BrickWallSfx.Quick:
                    return new[] { Part.Tone(900f, 0.06f, Wave.Triangle, 0.025f, 0f, 1400f / 900f) };
                case BrickWallSfx.ZapUp:
                {
                    int[] steps = { 0, 7, 12 };
                    var parts = new Part[steps.Length];
                    for (int i = 0; i < steps.Length; i++)
                        parts[i] = Part.Tone(1320f * Mathf.Pow(2f, steps[i] / 12f), 0.07f, Wave.Sine, 0.05f, i * 0.04f);
                    return parts;
                }
                case BrickWallSfx.Crack:
                    return new[] { Part.Noise(0.06f, 0.22f, 2600f, 1f), Part.Tone(900f, 0.05f, Wave.Square, 0.04f, 0f, 380f / 900f) };
                case BrickWallSfx.Junk:
                    return new[] { Part.Tone(150f, 0.1f, Wave.Triangle, 0.35f, 0f, 0.6f), Part.Noise(0.07f, 0.3f, 650f, 2f) };
                case BrickWallSfx.Clang:
                    return new[]
                    {
                        Part.Tone(1900f, 0.35f, Wave.Square, 0.04f),
                        Part.Tone(2870f, 0.3f, Wave.Triangle, 0.06f),
                        Part.Tone(1250f, 0.25f, Wave.Sine, 0.08f),
                    };
                case BrickWallSfx.Boing:
                    //  시안은 떨림(비브라토)을 얹었다 — 올라갔다 내려오는 두 번 미끄러짐으로 "띠용~"을 낸다.
                    return new[] { Part.Tone(220f, 0.18f, Wave.Sine, 0.16f, 0f, 560f / 220f), Part.Tone(560f, 0.3f, Wave.Sine, 0.12f, 0.17f, 180f / 560f) };
                case BrickWallSfx.ClangFar:
                    return new[] { Part.Tone(1700f, 0.12f, Wave.Square, 0.015f) };
                case BrickWallSfx.Thud:
                    return new[] { Part.Tone(110f, 0.32f, Wave.Sine, 0.55f, 0f, 38f / 110f), Part.Noise(0.25f, 0.35f, 500f, 0.7f, 0f, Filter.LowPass) };
                case BrickWallSfx.ThudFar:
                    return new[] { Part.Tone(100f, 0.2f, Wave.Sine, 0.1f, 0f, 0.5f) };
                case BrickWallSfx.Beep:
                    return new[] { Part.Tone(660f, 0.12f, Wave.Square, 0.05f) };
                case BrickWallSfx.Go:
                    return new[]
                    {
                        Part.Tone(990f, 0.25f, Wave.Square, 0.06f),
                        Part.Noise(0.2f, 0.3f, 900f, 0.7f, 0f, Filter.LowPass),
                        Part.Tone(150f, 0.25f, Wave.Sine, 0.45f, 0f, 50f / 150f),
                    };
                case BrickWallSfx.Fast:
                    return new[] { Part.Tone(1500f, 0.07f, Wave.Saw, 0.025f, 0f, 1.8f) };
                case BrickWallSfx.Finish:
                {
                    int[] steps = { 0, 4, 7, 12, 16 };
                    var parts = new Part[steps.Length];
                    for (int i = 0; i < steps.Length; i++)
                        parts[i] = Part.Tone(392f * Mathf.Pow(2f, steps[i] / 12f), 0.24f, Wave.Triangle, 0.1f, i * 0.09f);
                    return parts;
                }
                case BrickWallSfx.Heart:
                    //  쿵-쿵 두 번(낮은 사인 미끄럼) + 짧은 딸깍.
                    return new[]
                    {
                        Part.Tone(72f, 0.11f, Wave.Sine, 0.45f, 0f, 48f / 72f),
                        Part.Tone(66f, 0.13f, Wave.Sine, 0.32f, 0.15f, 44f / 66f),
                        Part.Noise(0.04f, 0.06f, 1900f, 1.5f, 0.02f),
                        Part.Noise(0.04f, 0.05f, 2100f, 1.5f, 0.17f),
                    };
                case BrickWallSfx.RankUp:
                    return new[] { Part.Tone(660f, 0.09f, Wave.Triangle, 0.08f, 0f, 1.5f), Part.Tone(990f, 0.12f, Wave.Triangle, 0.08f, 0.07f, 1320f / 990f) };
                case BrickWallSfx.RankDown:
                    return new[] { Part.Tone(420f, 0.16f, Wave.Triangle, 0.05f, 0f, 300f / 420f) };
                case BrickWallSfx.Crowd:
                    //  시안은 띠 거르기 가운데를 900→1400으로 올린다 — 여기 잡음은 미끄럼이 없어 가운데 값으로 둔다.
                    return new[] { Part.Noise(1.4f, 0.16f, 1100f, 0.7f), Part.Noise(1.1f, 0.06f, 2200f, 1f, 0.1f) };
                default:
                {
                    //  콤보 화음: 단계마다 온음씩 오르는 으뜸음 위에 장화음 + 옥타브를 0.05초씩 굴린다.
                    int tier = sfx - BrickWallSfx.Combo0;
                    float b = 523f * Mathf.Pow(2f, tier * 2f / 12f);
                    int[] steps = { 0, 4, 7, 12 };
                    var parts = new Part[steps.Length];
                    for (int k = 0; k < steps.Length; k++)
                        parts[k] = Part.Tone(b * Mathf.Pow(2f, steps[k] / 12f), 0.12f, Wave.Triangle, 0.08f, k * 0.05f);
                    return parts;
                }
            }
        }

        public void Play(BrickWallSfx sfx, float volume = 1f) => Play(sfx, volume, 0);

        /// <summary><paramref name="combo"/>만큼 높인 클립으로(타격음·톡). 같은 프레임 같은 소리는 높이와 상관없이 한 번.</summary>
        public void Play(BrickWallSfx sfx, float volume, int combo)
        {
            if (disposed || isMuted()) return;
            int f = frame();
            if (f != frameOfCount)
            {
                frameOfCount = f;
                countInFrame = 0;
                playedInFrame.Clear();
            }
            if (countInFrame >= MaxPerFrame || !playedInFrame.Add(sfx)) return;
            countInFrame++;
            playOneShot(combo > 0 ? PitchedClipOf(sfx, combo) : ClipOf(sfx), volume);
        }

        internal void OnFx(BrickWallFxEvent e)
        {
            if (e.Mine)
            {
                switch (e.Kind)
                {
                    case BrickWallFxKind.Hit:
                        if (e.Junk) Play(BrickWallSfx.Junk);
                        else Play(BrickWallSfx.Hit, 1f, e.Combo);
                        break;
                    case BrickWallFxKind.Break:
                        if (e.Grade == BrickWallHitGrade.Bolt) Play(BrickWallSfx.Fast);
                        else if (e.Grade == BrickWallHitGrade.Quick) Play(BrickWallSfx.Quick);
                        if (e.Grade == BrickWallHitGrade.Bolt && BrickWallHitGrade.AnnounceZap(e.Zap)) Play(BrickWallSfx.ZapUp);
                        break;
                    case BrickWallFxKind.Crack: Play(BrickWallSfx.Crack); break;
                    case BrickWallFxKind.Miss: Play(BrickWallSfx.Clang); break;
                    case BrickWallFxKind.Stun: Play(BrickWallSfx.Boing); break;
                    case BrickWallFxKind.Finish: Play(BrickWallSfx.Finish); break;
                    case BrickWallFxKind.TowerLand: Play(BrickWallSfx.Thud); break;
                }
                return;
            }
            //  남의 일은 일부만, 작게. 남의 탑 쿵은 소리 자체가 작아(시안 thudFar) 그대로 낸다.
            switch (e.Kind)
            {
                case BrickWallFxKind.Miss: Play(BrickWallSfx.ClangFar, FarVolume); break;
                case BrickWallFxKind.TowerLand: Play(BrickWallSfx.ThudFar); break;
            }
        }

        public void PlayComboTier(int combo)
        {
            int tier = TierIndex(combo);
            if (tier >= 0) Play(BrickWallSfx.Combo0 + tier);
        }

        public void PlayBolt() => Play(BrickWallSfx.Fast);
        public void PlayCountBeat() => Play(BrickWallSfx.Beep);
        public void PlayGo() => Play(BrickWallSfx.Go);
        public void PlayRank(bool up) => Play(up ? BrickWallSfx.RankUp : BrickWallSfx.RankDown);
        public void PlayHeart() => Play(BrickWallSfx.Heart);
        public void PlayCrowd() => Play(BrickWallSfx.Crowd);
        public void PlayTick(int combo) => Play(BrickWallSfx.Tick, 1f, combo);

        private void EnsureSource()
        {
            if (root != null || disposed) return;
            root = new GameObject("BrickWallAudio");
            source = root.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (view != null) view.Fx -= OnFx;
            DestroyObject(root);
            root = null;
            source = null;
            
            foreach (var clip in clips.Values) DestroyObject(clip);
            clips.Clear();
            foreach (var clip in pitched.Values) DestroyObject(clip);
            pitched.Clear();
        }

        internal bool HasSource => root != null;

        private static void DestroyObject(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }
    }
}
