using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>물풍선 양궁의 소리와 진동 — 철컥, 삐걱, 펑, 풍덩. 내 것은 크게, 남의 것은 작게.</summary>
    public sealed class ArcheryNeedleSound : IStartable, ITickable, System.IDisposable
    {
        private const float CreakEvery = 3.2f;

        private readonly ArcheryCourse course;
        private readonly ArcheryNeedleBoard board;
        private readonly IArcherySound sound;
        private readonly IHaptics haptics;
        private readonly IGameDataStore gameDataStore;

        private bool listening;
        private bool touching;
        private bool scored;
        private float nextCreak;

        public ArcheryNeedleSound(ArcheryCourse course, ArcheryNeedleBoard board, IArcherySound sound, IHaptics haptics,
                                  IGameDataStore gameDataStore)
        {
            this.course = course; this.board = board; this.sound = sound; this.haptics = haptics; this.gameDataStore = gameDataStore;
        }

        public void Start()
        {
            if (course.IsShootOff == false)
            {
                return;
            }
            listening = true;
            board.Clunked += OnClunked;
            board.Popped += OnPopped;
            board.Splashed += OnSplashed;
            board.Decided += OnDecided;
        }

        public void Dispose()
        {
            if (listening == false)
            {
                return;
            }
            board.Clunked -= OnClunked;
            board.Popped -= OnPopped;
            board.Splashed -= OnSplashed;
            board.Decided -= OnDecided;
        }

        public void Tick()
        {
            if (listening == false)
            {
                return;
            }
            board.Refresh(Time.time);
            bool now = false;
            foreach (var id in board.Ids)
            {
                now |= board.TryGet(id, out var line) && line.Touching;
            }
            if (now && touching == false)
            {
                sound.Play(ArcherySfx.Creak);
            }
            touching = now;

            //  내 바늘이 코앞이면 조용한 틈에 가끔 삐걱인다.
            if (board.Showing == false && board.IsDecided == false && Time.time >= nextCreak
                && board.TryGet(gameDataStore.userEntityId, out var mine) && mine.Danger)
            {
                nextCreak = Time.time + CreakEvery;
                sound.Play(ArcherySfx.Creak, 0.45f);
            }
            bool showsScore = board.Showing && board.ShowTime >= ArcheryNeedleShow.ScoreAt;
            if (showsScore && scored == false)
            {
                sound.Play(ArcherySfx.Pop, 0.7f);
            }
            scored = showsScore;
        }

        private void OnClunked(int index)
        {
            sound.Play(ArcherySfx.Clunk);
            if (board.TryGet(gameDataStore.userEntityId, out var mine) && mine.InShow && mine.Loss > index)
            {
                haptics.Play(HapticPulse.Light);
            }
        }

        private void OnPopped(string id)
        {
            sound.Play(ArcherySfx.Burst);
            if (id == gameDataStore.userEntityId)
            {
                haptics.Play(HapticPulse.DoubleTap);
            }
        }

        private void OnSplashed(string id) => sound.Play(ArcherySfx.Splash);

        private void OnDecided(string champion) => sound.Play(champion != null ? ArcherySfx.TaDa : ArcherySfx.Boo);
    }
}
