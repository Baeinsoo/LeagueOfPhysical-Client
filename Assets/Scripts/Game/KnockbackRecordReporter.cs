using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 넉백 개인 기록을 센다(순수). 장외·연쇄는 서버 상태의 탈락자 중 "날린 사람 = 나"인 수, 쏜 수·맞힌 수는 연출 사건
    /// (<see cref="KnockbackFxSource"/>)에서 내 쏨·내 탄의 맞힘. 폭발에 밀린 것은 맞힘으로 세지 않는다(누가 밀렸는지 사건이 없다).
    /// 명중률은 비율이라 중도 나가기에 굳지 않게 판이 끝났을 때만 낸다(벽 허물기와 같은 이유).
    /// </summary>
    public sealed class KnockbackRecordTracker
    {
        public int Kos { get; private set; }
        public int ChainKos { get; private set; }
        public int Shots { get; private set; }
        public int Hits { get; private set; }
        public int PeakDanger { get; private set; }
        public bool Finished { get; private set; }

        /// <summary>적을 명중률(0~100, 소수 첫째 자리). 안 쐈거나 판이 안 끝났으면 null.</summary>
        public double? Accuracy => Finished && Shots > 0
            ? Math.Round(100d * Math.Min(Hits, Shots) / Shots, 1, MidpointRounding.AwayFromZero) : (double?)null;

        public void ObservePlayers(IReadOnlyList<KoPlayer> players, string me, string formerMe = null)
        {
            int kos = 0, chains = 0;
            foreach (var p in players)
            {
                if (p.EliminatedTick < 0 || string.IsNullOrEmpty(p.KoBy)) continue;
                if (p.KoBy != me && p.KoBy != formerMe) continue;
                kos++;
                if (p.KoChain) chains++;
            }
            //  서버 값은 사람마다 남으니 다시 세면 된다 — 줄어드는 일은 없지만 혹시 몰라 큰 쪽을 둔다.
            Kos = Math.Max(Kos, kos);
            ChainKos = Math.Max(ChainKos, chains);
        }

        public void ObserveFx(in KnockbackFx fx)
        {
            if (!fx.Mine) return;
            if (fx.Kind == KnockbackFxKind.ShotFired) Shots++;
            else if (fx.Kind == KnockbackFxKind.Hit) Hits++;
        }

        public void ObserveDanger(int percent) => PeakDanger = Math.Max(PeakDanger, percent);

        public void MarkFinished() => Finished = true;
    }

    /// <summary>넉백 기록 → 기록지(<see cref="MatchRecordSheet"/>). 결과 화면이 판 끝에 기록지를 확정한다.</summary>
    public sealed class KnockbackRecordReporter : IStartable, ITickable, IDisposable
    {
        private readonly KnockbackClientState state;
        private readonly KnockbackFxSource source;
        private readonly KnockbackKoBroadcaster broadcaster;
        private readonly MatchRecordSheet sheet;
        private readonly IGameDataStore gameDataStore;
        private readonly KnockbackRecordTracker tracker = new KnockbackRecordTracker();
        private bool dirty;

        public KnockbackRecordReporter(KnockbackClientState state, KnockbackFxSource source, KnockbackKoBroadcaster broadcaster,
                                       MatchRecordSheet sheet, IGameDataStore gameDataStore)
        {
            this.state = state;
            this.source = source;
            this.broadcaster = broadcaster;
            this.sheet = sheet;
            this.gameDataStore = gameDataStore;
        }

        public void Start()
        {
            source.Fx += OnFx;
            state.Changed += OnState;
            broadcaster.Finished += OnFinished;
        }

        private void OnFx(KnockbackFx fx)
        {
            tracker.ObserveFx(fx);
            dirty = true;
        }

        private void OnState()
        {
            string me = gameDataStore?.userEntityId, former = gameDataStore?.formerEntityId;
            tracker.ObservePlayers(state.SnapshotKoPlayers(), me, former);
            if (me != null) tracker.ObserveDanger(state.DamageOf(me));
            dirty = true;
        }

        private void OnFinished(Vector3? _)
        {
            tracker.MarkFinished();
            dirty = true;
        }

        public void Tick()
        {
            if (!dirty) return;
            dirty = false;
            sheet.Set(KnockbackRecordMetrics.Kos, tracker.Kos);
            sheet.Set(KnockbackRecordMetrics.ChainKos, tracker.ChainKos);
            if (tracker.PeakDanger > 0) sheet.Set(KnockbackRecordMetrics.PeakDanger, tracker.PeakDanger);
            if (tracker.Accuracy is double a) sheet.Set(KnockbackRecordMetrics.Accuracy, a);
        }

        public void Dispose()
        {
            source.Fx -= OnFx;
            state.Changed -= OnState;
            broadcaster.Finished -= OnFinished;
        }
    }
}
