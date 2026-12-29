using System;
using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>바닥에 예고됐거나 떨어져 있는 보급 상자 하나. Position은 바닥 (x, z).</summary>
    public readonly struct KnockbackCrateInfo
    {
        public readonly int Id;
        public readonly long LandTick;
        public readonly Vector2 Position;

        public KnockbackCrateInfo(int id, long landTick, Vector2 position)
        {
            Id = id;
            LandTick = landTick;
            Position = position;
        }
    }

    /// <summary>바닥에 떨어져 있는 아이템 하나. ExpireTick에 사라지고 마지막 3초는 깜박인다.</summary>
    public readonly struct KnockbackItemInfo
    {
        public readonly int Id;
        public readonly KnockbackItemKind Kind;
        public readonly Vector2 Position;
        public readonly long DropTick;
        public readonly long ExpireTick;

        public KnockbackItemInfo(int id, KnockbackItemKind kind, Vector2 position, long dropTick, long expireTick)
        {
            Id = id;
            Kind = kind;
            Position = position;
            DropTick = dropTick;
            ExpireTick = expireTick;
        }
    }

    /// <summary>필살기 한 번. 든 틱부터 터지는 틱까지가 "드는 중"이다.</summary>
    public readonly struct KnockbackSuperInfo
    {
        public readonly string UserId;
        public readonly long StartTick;
        public readonly long SlamTick;
        public readonly Vector2 Position;

        public KnockbackSuperInfo(string userId, long startTick, long slamTick, Vector2 position)
        {
            UserId = userId;
            StartTick = startTick;
            SlamTick = slamTick;
            Position = position;
        }
    }

    /// <summary>금이 간 칸 하나. CollapseTick이 -1이면 아직 무너질 때가 안 정해졌다.</summary>
    public readonly struct KnockbackCrackInfo
    {
        public readonly int Tile;
        public readonly int Cracks;
        public readonly long CollapseTick;

        public KnockbackCrackInfo(int tile, int cracks, long collapseTick)
        {
            Tile = tile;
            Cracks = cracks;
            CollapseTick = collapseTick;
        }
    }

    /// <summary>
    /// 서버가 보낸 넉백 판 상태(클라). 누가 탈락했는지·피해 %·공개된 원 단계는 여기서만 읽는다 —
    /// 클라는 맞음이나 탈락을 스스로 판단하지 않는다.
    /// </summary>
    public class KnockbackClientState
    {
        private readonly Dictionary<string, (long eliminatedTick, int damagePercent, int team, string koBy, bool koChain)> players =
            new Dictionary<string, (long, int, int, string, bool)>();
        private readonly HashSet<string> limitOuts = new HashSet<string>();
        private readonly List<ZoneStage> zoneStages = new List<ZoneStage>();
        private readonly List<KnockbackCrackInfo> cracks = new List<KnockbackCrackInfo>();
        private readonly Dictionary<int, int> crackCountByTile = new Dictionary<int, int>();

        private readonly List<KnockbackItemInfo> items = new List<KnockbackItemInfo>();
        private readonly Dictionary<string, KnockbackSuperInfo> supers = new Dictionary<string, KnockbackSuperInfo>();
        private readonly List<string> scratchIds = new List<string>();

        public int Version { get; private set; }

        /// <summary>바닥에 떨어진 아이템(전체 목록).</summary>
        public IReadOnlyList<KnockbackItemInfo> Items => items;

        /// <summary>필살기 사건을 받는다. 취소면 그 사람의 기록을 지워 그림이 안 남게 한다. 같은 사건이 또 와도 덮어쓸 뿐이다.</summary>
        public void OnSuper(KnockbackSuperToC message)
        {
            if (message.Cancelled)
            {
                supers.Remove(message.UserId);
                return;
            }
            supers[message.UserId] = new KnockbackSuperInfo(message.UserId, message.StartTick, message.SlamTick, new Vector2(message.X, message.Z));
        }

        /// <summary>
        /// 내가 필살기를 누른 순간 내 화면에 먼저 그릴 기록을 넣는다. 서버 사건은 왕복만큼 늦어 예고(0.3초)를 놓치기 때문이다.
        /// 이미 기록이 있으면(서버가 먼저 알렸거나 아직 터짐 연출 중) 덮지 않는다. 서버가 취소하면 <see cref="OnSuper"/>가 지운다.
        /// </summary>
        public void PredictOwnSuper(string userId, long startTick, long windupTicks, Vector2 position)
        {
            if (string.IsNullOrEmpty(userId) || supers.ContainsKey(userId))
            {
                return;
            }
            supers[userId] = new KnockbackSuperInfo(userId, startTick, startTick + windupTicks, position);
        }

        public bool TryGetSuper(string userId, out KnockbackSuperInfo info) => supers.TryGetValue(userId, out info);

        /// <summary>터진 지 <paramref name="keepTicks"/>틱이 지난 기록을 치운다.</summary>
        public void PruneSupers(long tick, long keepTicks)
        {
            scratchIds.Clear();
            foreach (var kv in supers)
            {
                if (tick > kv.Value.SlamTick + keepTicks) scratchIds.Add(kv.Key);
            }
            for (int i = 0; i < scratchIds.Count; i++) supers.Remove(scratchIds[i]);
        }

        public IReadOnlyDictionary<string, KnockbackSuperInfo> Supers => supers;

        /// <summary>지금 있는 상자. 없으면 null(아직 안 나왔거나 주워졌다).</summary>
        public KnockbackCrateInfo? Crate { get; private set; }

        /// <summary>서버가 공개한 원 단계(순서대로). 비어 있으면 아직 원이 줄기 전이다.</summary>
        public IReadOnlyList<ZoneStage> ZoneStages => zoneStages;

        /// <summary>금 간 칸 목록(번호는 바닥 칸 목록 순서).</summary>
        public IReadOnlyList<KnockbackCrackInfo> Cracks => cracks;

        /// <summary>그 칸의 금 수(없으면 0).</summary>
        public int CrackCountOf(int tileIndex) => crackCountByTile.TryGetValue(tileIndex, out var n) ? n : 0;

        /// <summary>적용될 때마다 한 번.</summary>
        public event Action Changed;

        /// <summary>이미 공개된 가장 최근 단계의 다음 원. 아직 공개 전이면 false.</summary>
        public bool TryGetNextCircle(long tick, out (Vector2 center, float radius) circle)
        {
            for (int i = zoneStages.Count - 1; i >= 0; i--)
            {
                if (zoneStages[i].revealTick <= tick)
                {
                    circle = (zoneStages[i].toCenter, zoneStages[i].toRadius);
                    return true;
                }
            }
            circle = default;
            return false;
        }

        public int PlayerCount => players.Count;

        /// <summary>떨어진 게 아니라 위험도가 한계에 닿아 탈락한 몸들.</summary>
        public IReadOnlyCollection<string> LimitOuts => limitOuts;

        public bool IsLimitOut(string entityId) => entityId != null && limitOuts.Contains(entityId);

        /// <summary>중계 자막·피니시 판단용 사람별 기록.</summary>
        public List<KoPlayer> SnapshotKoPlayers()
        {
            var list = new List<KoPlayer>(players.Count);
            foreach (var kv in players)
            {
                list.Add(new KoPlayer(kv.Key, kv.Value.eliminatedTick, kv.Value.koBy, kv.Value.koChain, kv.Value.team, limitOuts.Contains(kv.Key)));
            }
            return list;
        }

        /// <summary>상태에 실린 사람 중 탈락 틱이 없는 수.</summary>
        public int AliveCount
        {
            get
            {
                int n = 0;
                foreach (var p in players.Values)
                {
                    if (p.eliminatedTick < 0) n++;
                }
                return n;
            }
        }

        public bool IsEliminated(string entityId)
            => entityId != null && players.TryGetValue(entityId, out var p) && p.eliminatedTick >= 0;

        public int DamageOf(string entityId)
            => entityId != null && players.TryGetValue(entityId, out var p) ? p.damagePercent : 0;

        /// <summary>그 몸의 팀(0 = 개인전·모르는 몸).</summary>
        public int TeamOf(string entityId)
            => entityId != null && players.TryGetValue(entityId, out var p) ? p.team : 0;

        private int myTeam;

        /// <summary>
        /// 내 팀. 한 번 알면 기억한다 — 탈락해 내 몸이 사라진 뒤에도 관전 중 "우리 팀"은 내 팀이다.
        /// 탈락 뒤 재접속하면 내 몸 id가 비므로, 그땐 서버가 알려 준 옛 몸 id로 찾는다. 모르면 0.
        /// </summary>
        public int MyTeamOf(string myEntityId, string formerEntityId = null)
        {
            if (myTeam == 0) myTeam = TeamOf(myEntityId);
            if (myTeam == 0) myTeam = TeamOf(formerEntityId);
            return myTeam;
        }

        /// <summary>그 팀(1·2…)의 살아 있는 수.</summary>
        public int AliveCountOfTeam(int team)
        {
            int n = 0;
            foreach (var p in players.Values)
            {
                if (p.eliminatedTick < 0 && p.team == team) n++;
            }
            return n;
        }

        /// <summary>내 팀이 아닌 팀(팀 번호 0 제외)의 살아 있는 수.</summary>
        public int AliveCountOfOtherTeams(int team)
        {
            int n = 0;
            foreach (var p in players.Values)
            {
                if (p.eliminatedTick < 0 && p.team != 0 && p.team != team) n++;
            }
            return n;
        }

        /// <summary>팀 수(0 = 개인전, 첫 상태를 받기 전에도 0).</summary>
        public int TeamCount { get; private set; }

        /// <summary>판본이 지금보다 낮거나 같으면 버린다(늦게 온 옛 상태가 새 상태를 덮지 않게).</summary>
        public bool Apply(KnockbackStateToC message)
        {
            if (message.Version <= Version)
            {
                return false;
            }
            Version = message.Version;

            players.Clear();
            limitOuts.Clear();
            foreach (var w in message.Players)
            {
                players[w.EntityId] = (w.EliminatedTick, w.DamagePercent, w.Team, w.KoBy, w.KoChain);
                if (w.LimitOut) limitOuts.Add(w.EntityId);
            }
            TeamCount = message.TeamCount;
            Crate = message.Crate == null
                ? (KnockbackCrateInfo?)null
                : new KnockbackCrateInfo(message.Crate.Id, message.Crate.LandTick, new Vector2(message.Crate.X, message.Crate.Z));

            zoneStages.Clear();
            foreach (var z in message.ZoneStages)
            {
                zoneStages.Add(new ZoneStage(z.Index, z.RevealTick, z.ShrinkStartTick, z.ShrinkEndTick,
                    new Vector2(z.FromX, z.FromZ), z.FromRadius, new Vector2(z.ToX, z.ToZ), z.ToRadius, z.DamagePerSecond));
            }

            items.Clear();
            foreach (var w in message.Items)
            {
                items.Add(new KnockbackItemInfo(w.Id, (KnockbackItemKind)w.Kind, new Vector2(w.X, w.Z), w.DropTick, w.ExpireTick));
            }

            cracks.Clear();
            crackCountByTile.Clear();
            foreach (var c in message.Cracks)
            {
                cracks.Add(new KnockbackCrackInfo(c.Tile, c.Cracks, c.CollapseTick));
                crackCountByTile[c.Tile] = c.Cracks;
            }

            Changed?.Invoke();
            return true;
        }
    }
}
