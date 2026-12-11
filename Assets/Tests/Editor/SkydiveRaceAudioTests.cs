using NUnit.Framework;

namespace LOP.Tests
{
    public class SkydiveRaceAudioTests
    {
        [Test]
        public void Music_IsSilent()
        {
            var audio = new SkydiveRaceAudio();

            audio.StartMusic();
            audio.SetFinalStretch(true);
            audio.DuckMusic();

            Assert.IsFalse(audio.Inner.MusicPlaying, "스카이다이브엔 플래피 음악이 나오면 안 된다");
        }
    }
}
