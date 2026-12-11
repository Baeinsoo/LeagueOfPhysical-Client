using System;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 공용 경기 화면(RaceHud·RaceFinish)이 부르는 <see cref="IFlappyAudio"/> 자리. 효과음만 플래피 것을 쓰고
    /// 배경음은 아무것도 안 한다 — 스카이다이브는 자기 대기음이 있어 플래피 음악이 겹치면 안 된다.
    /// </summary>
    public class SkydiveRaceAudio : IFlappyAudio, IInitializable, IDisposable
    {
        internal FlappyAudio Inner { get; } = new FlappyAudio(new FlappySoundBankSlot(null));

        public void Initialize() => Inner.Initialize();

        public void Play(FlappySfx sfx) => Inner.Play(sfx);

        public void StartMusic() { }

        public void StopMusic() { }

        public void SetFinalStretch(bool on) { }

        public void DuckMusic() { }

        public void Dispose() => Inner.Dispose();
    }
}
