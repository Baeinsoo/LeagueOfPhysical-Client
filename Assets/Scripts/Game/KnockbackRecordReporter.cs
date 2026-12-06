using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 넉백 개인 기록을 센다(순수). 장외·연쇄는 서버 상태의 탈락자 중 "날린 사람 = 나"인 수, 쏜 수·맞힌 수는 연출 사건
    /// (<see cref="KnockbackFxSource"/>)에서 내 쏨·내 탄의 맞힘. 맞힘은 탄(발사 틱)마다 한 번 — 서버는 폭탄에 날아간 사람마다 맞음 사건을 보낸다.
    /// 쏜 수는 서버가 받아 준 내 쏨(<see cref="KnockbackFxKind.ShotConfirmed"/>)만 센다 — 예측 쏨은 되감기로 지워질 수 있다.
    /// 명중률은 비율이라 기록지의 "끝까지 간 판만" 칸(<see cref="MatchRecordSheet.SetIfCompleted"/>)에 적는다.
    /// </summary>
    public sealed class KnockbackRecordTracker
    {
        public int Kos { get; private set; }
        public int ChainKos { get; private set; }
        private readonly HashSet<long> confirmedShots = new HashSet<long>();
        public int Shots => confirmedShots.Count;
        private readonly HashSet<long> hitShots = new HashSet<long>();
        /// <summary>무언가를 맞힌 내 탄 수(폭탄 하나가 여럿을 날려도 한 발).</summary>
        public int Hits => hitShots.Count;
        public int PeakDanger { get; private set; }
        /// <summary>적을 명중률(0~100, 소수 첫째 자리). 안 쐈으면 null.</summary>
        public double? Accuracy => Shots > 0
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
            if (fx.Kind == KnockbackFxKind.ShotConfirmed) confirmedShots.Add(fx.FireTick);
            else if (fx.Kind == KnockbackFxKind.Hit) hitShots.Add(fx.FireTick);
        }

        public void ObserveDanger(int percent) => PeakDanger = Math.Max(PeakDanger, percent);
    }

    /// <summary>넉백 기록 → 기록지(<see cref="MatchRecordSheet"/>). 결과 화면이 판 끝에 기록지를 확정한다.</summary>
    public sealed class KnockbackRecordReporter : IStartable, ITickable, IDisposable
    {
        private readonly KnockbackClientState state;
        private readonly KnockbackFxSource source;
        private readonly MatchRecordSheet sheet;
        private readonly KnockbackMatchEnd end;
        private readonly IGameDataStore gameDataStore;
        private readonly KnockbackRecordTracker tracker = new KnockbackRecordTracker();
        private bool dirty;

        public KnockbackRecordReporter(KnockbackClientState state, KnockbackFxSource source, KnockbackMatchEnd end,
                                       MatchRecordSheet sheet, IGameDataStore gameDataStore)
        {
            this.end = end;
            this.state = state;
            this.source = source;
            this.sheet = sheet;
            this.gameDataStore = gameDataStore;
        }

        public void Start()
        {
            source.Fx += OnFx;
            state.Changed += OnState;
            //  판 끝 방송을 봤으면 판 끝 통보(백엔드 보고 뒤라 몇 초 늦을 수 있다) 전에 나가도 명중률을 남긴다.
            end.Ended += sheet.MarkCompleted;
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

        public void Tick()
        {
            if (!dirty) return;
            dirty = false;
            sheet.Set(KnockbackRecordMetrics.Kos, tracker.Kos);
            sheet.Set(KnockbackRecordMetrics.ChainKos, tracker.ChainKos);
            if (tracker.PeakDanger > 0) sheet.Set(KnockbackRecordMetrics.PeakDanger, tracker.PeakDanger);
            if (tracker.Accuracy is double a) sheet.SetIfCompleted(KnockbackRecordMetrics.Accuracy, a);
        }

        public void Dispose()
        {
            source.Fx -= OnFx;
            state.Changed -= OnState;
            end.Ended -= sheet.MarkCompleted;
        }
    }
}
