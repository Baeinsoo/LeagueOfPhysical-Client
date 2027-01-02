using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;
using Part = LOP.FlappySynth.Part;
using Wave = LOP.FlappySynth.Wave;

namespace LOP
{
    public enum PalmSfx { Clap, Pinch, Miss, LongMiss, Finish, Count, Go }

    /// <summary>
    /// 손바닥 수련 소리(웹 시안의 합성을 <see cref="FlappySynth"/>로 옮김). 내 일만 낸다 — 남의 짝 소리까지 내면 내 박자가 묻힌다.
    /// 2D 소리, 기기 음량·음소거(<see cref="AudioListener"/>)를 따른다.
    /// </summary>
    public sealed class PalmAudio : IInitializable, IDisposable
    {
        /// <summary>손뼉은 이어서 맞힐수록 이만큼까지 높아진다.</summary>
        public const int PitchSteps = 14;

        private readonly PalmStage stage;
        private readonly Dictionary<int, AudioClip> clips = new Dictionary<int, AudioClip>();
        private GameObject root;
        private AudioSource source;
        private bool disposed;

        public PalmAudio(PalmStage stage)
        {
            this.stage = stage;
            if (stage != null) stage.Fx += OnFx;
        }

        /// <summary>판에 들어올 때 다 지어 둔다 — 첫 손뼉에서 짓느라 끊기지 않게.</summary>
        public void Initialize()
        {
            foreach (PalmSfx sfx in Enum.GetValues(typeof(PalmSfx))) ClipOf(sfx, 0);
            for (int i = 1; i <= PitchSteps; i++) ClipOf(PalmSfx.Clap, i);
        }

        private void OnFx(PalmFxEvent e)
        {
            if (!e.Mine) return;
            switch (e.Kind)
            {
                case PalmFxKind.Clap: Play(PalmSfx.Clap, e.Streak); break;
                case PalmFxKind.Pinch: Play(PalmSfx.Pinch); break;
                case PalmFxKind.Miss: Play(PalmSfx.Miss); break;
                case PalmFxKind.LongMiss: Play(PalmSfx.LongMiss); break;
                case PalmFxKind.Finish: Play(PalmSfx.Finish); break;
            }
        }

        public void Play(PalmSfx sfx, int streak = 0)
        {
            if (disposed || AudioListener.volume <= 0f || AudioListener.pause) return;
            if (root == null)
            {
                root = new GameObject("PalmAudio");
                source = root.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
            }
            source.PlayOneShot(ClipOf(sfx, streak));
        }

        private AudioClip ClipOf(PalmSfx sfx, int streak)
        {
            int step = sfx == PalmSfx.Clap ? Mathf.Clamp(streak, 0, PitchSteps) : 0;
            int key = (int)sfx * 100 + step;
            if (clips.TryGetValue(key, out var clip) && clip != null) return clip;
            float[] data = FlappySynth.Render(Recipe(sfx, step), 300 + (int)sfx);
            clip = AudioClip.Create("Palm_" + sfx + step, data.Length, 1, FlappySynth.Rate, false);
            clip.SetData(data, 0);
            clips[key] = clip;
            return clip;
        }

        internal static Part[] Recipe(PalmSfx sfx, int streak)
        {
            var parts = new List<Part>();
            switch (sfx)
            {
                case PalmSfx.Clap:
                    float u = 1f + streak * 0.045f;
                    Slap(parts, 0.8f, 0f);
                    parts.Add(Part.Noise(0.18f, 0.15f, 1600f, 0.4f, 0.02f));
                    parts.Add(Part.Tone(420f * u, 0.07f, Wave.Triangle, 0.09f, 0f, 640f / 420f));
                    break;
                case PalmSfx.Pinch:
                    parts.Add(Part.Tone(280f, 0.18f, Wave.Triangle, 0.15f, 0f, 720f / 280f));
                    parts.Add(Part.Tone(900f, 0.2f, Wave.Sine, 0.2f, PalmMotion.PinchHold, 260f / 900f));
                    break;
                //  내가 잡힌 소리는 낮게 — 내가 제자를 꼬집은 소리(높다)와 귀로 갈린다.
                case PalmSfx.Miss:
                    parts.Add(Part.Tone(170f, PalmMotion.MissHold, Wave.Triangle, 0.24f, 0f, 1.7f));
                    Snap(parts, 0.7f, PalmMotion.MissHold);
                    break;
                case PalmSfx.LongMiss:
                    for (int i = 0; i < 3; i++)
                        parts.Add(Part.Tone(150f * (1f + i * 0.3f), (i < 2 ? PalmMotion.TugEvery : PalmMotion.LongMissHold - 2f * PalmMotion.TugEvery) - 0.04f, Wave.Triangle, 0.24f, i * PalmMotion.TugEvery, 1.7f));
                    Snap(parts, 1f, PalmMotion.LongMissHold);
                    break;
                case PalmSfx.Finish:
                    var notes = new[] { 523f, 659f, 784f, 1047f };
                    for (int i = 0; i < notes.Length; i++) parts.Add(Part.Tone(notes[i], 0.22f, Wave.Triangle, 0.15f, i * 0.09f));
                    break;
                case PalmSfx.Count: parts.Add(Part.Tone(440f, 0.12f, Wave.Triangle, 0.15f)); break;
                case PalmSfx.Go: parts.Add(Part.Tone(880f, 0.3f, Wave.Triangle, 0.17f)); break;
            }
            return parts.ToArray();
        }

        //  당긴 볼을 놓는 "뽀용".
        private static void Snap(List<Part> parts, float v, float when)
        {
            parts.Add(Part.Noise(0.04f, 0.3f * v, 900f, 0.8f, when));
            parts.Add(Part.Tone(520f, 0.24f, Wave.Sine, 0.32f * v, when, 130f / 520f));
        }

        private static void Slap(List<Part> parts, float v, float when)
        {
            parts.Add(Part.Noise(0.09f, 0.55f * v, 2400f, 0.6f, when));
            parts.Add(Part.Noise(0.05f, 0.4f * v, 900f, 0.8f, when));
            parts.Add(Part.Tone(210f, 0.09f, Wave.Triangle, 0.25f * v, when, 90f / 210f));
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (stage != null) stage.Fx -= OnFx;
            if (root != null) BrickWallLook.Kill(root);
            foreach (var clip in clips.Values) if (clip != null) BrickWallLook.Kill(clip);
            clips.Clear();
        }
    }
}
