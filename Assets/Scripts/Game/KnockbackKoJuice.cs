using System;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 장외·판 끝의 소리와 큰 글자(spec §5): 모든 장외에 장외 소리, 내가 날렸거나 떨어졌으면 화음.
    /// 내가 날렸으면 큰 글자 + 카메라 당김. 판이 끝나면(장외로든 시간으로든, 한 번만) 0.35초 뒤 징, 이어 이김/짐 팡파르(나만).
    /// </summary>
    public sealed class KnockbackKoJuice : IStartable, ITickable, IDisposable
    {
        public const float BigWordSeconds = 1.3f;
        public const float GongDelay = 0.35f;
        public const float FanfareDelay = 0.6f;

        public readonly struct Reaction
        {
            public readonly KnockbackSfx Sound;
            public readonly string BigWord;
            public readonly bool Punch;

            public Reaction(KnockbackSfx sound, string bigWord, bool punch)
            {
                Sound = sound;
                BigWord = bigWord;
                Punch = punch;
            }
        }

        public static Reaction ReactTo(in KoAnnouncement a)
        {
            bool mine = a.KillerIsMe || a.VictimIsMe;
            bool iKilled = a.KillerIsMe && a.KillerName != null;
            return new Reaction(mine ? KnockbackSfx.KoMine : KnockbackSfx.Ko,
                                iKilled ? KnockbackKoFeed.Word(a.Chain, a.Streak) : null, iKilled);
        }

        private readonly KnockbackKoBroadcaster broadcaster;
        private readonly KnockbackMatchEnd end;
        private readonly IKnockbackSound sound;
        private readonly KnockbackPopWords words;
        private readonly KnockbackCameraShake shake;
        private readonly KnockbackClientState state;
        private readonly IGameDataStore gameDataStore;
        private float gongAt = -1f, fanfareAt = -1f;
        private bool won;

        public KnockbackKoJuice(KnockbackKoBroadcaster broadcaster, KnockbackMatchEnd end, IKnockbackSound sound, KnockbackPopWords words,
                                KnockbackCameraShake shake, KnockbackClientState state, IGameDataStore gameDataStore)
        {
            this.broadcaster = broadcaster;
            this.end = end;
            this.sound = sound;
            this.words = words;
            this.shake = shake;
            this.state = state;
            this.gameDataStore = gameDataStore;
        }

        public void Start()
        {
            broadcaster.Ko += OnKo;
            end.Ended += OnFinished;
        }

        private void OnKo(KoAnnouncement a)
        {
            var r = ReactTo(a);
            sound.Play(r.Sound);
            if (r.BigWord != null) words.ShowScreen(r.BigWord, BigWordSeconds);
            if (r.Punch) shake.Punch();
        }

        private void OnFinished()
        {
            string me = gameDataStore?.userEntityId, former = gameDataStore?.formerEntityId;
            //  서버 등수와 같은 규칙: 시간이 다 돼 끝나면 살아남은 사람(팀)은 모두 1위(DodgePlacements.Resolve) — 그래서 "살아 있음 = 이김".
            won = state.TeamCount >= 2
                ? state.AliveCountOfTeam(state.MyTeamOf(me, former)) > 0
                : me != null && !state.IsEliminated(me);
            gongAt = Time.unscaledTime + GongDelay;
            fanfareAt = gongAt + FanfareDelay;
        }

        public void Tick()
        {
            float now = Time.unscaledTime;
            if (gongAt >= 0f && now >= gongAt)
            {
                gongAt = -1f;
                sound.Play(KnockbackSfx.Gong);
            }
            if (fanfareAt >= 0f && now >= fanfareAt)
            {
                fanfareAt = -1f;
                sound.Play(won ? KnockbackSfx.FanfareWin : KnockbackSfx.FanfareLose);
            }
        }

        public void Dispose()
        {
            broadcaster.Ko -= OnKo;
            end.Ended -= OnFinished;
        }
    }
}
