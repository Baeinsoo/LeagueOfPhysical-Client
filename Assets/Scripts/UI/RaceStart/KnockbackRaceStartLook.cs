namespace LOP.UI
{
    /// <summary>넉백 카운트다운(시안 L435·L568): 3·2·1 북, 출발에 징 화음과 "결투 시작!".</summary>
    public sealed class KnockbackRaceStartLook : IRaceStartLook
    {
        private readonly IKnockbackSound sound;

        public KnockbackRaceStartLook(IKnockbackSound sound)
        {
            this.sound = sound;
        }

        public bool Animated => true;

        public string GoText => "결투 시작!";

        public void Beat() => sound.Play(KnockbackSfx.Drum);

        public void Go() => sound.Play(KnockbackSfx.Gong);
    }
}
