using UnityEngine;

namespace LOP
{
    public enum KnockbackFxKind
    {
        ShotFired, Hit, Blast, SuperWindup, SuperSlam, CrateLanded, CratePicked, CapsuleBroken,
        ItemDropped, ItemPicked, ZoneRevealed,
        /// <summary>새 상자가 떨어지기 시작함(휘파람).</summary>
        CrateAnnounced,
        /// <summary>날아가던 몸이 기둥·몸에 부딪힘(그려진 몸에서 — <see cref="KnockbackBumpFx"/>).</summary>
        Bump,
        /// <summary>서버가 받아 준 내 쏨(그림·소리 없음 — 기록용. 예측 쏨은 되감기로 지워질 수 있다).</summary>
        ShotConfirmed,
        /// <summary>방패가 밀림 하나를 막음(서버 사건 또는 내 몸 예측 — 같은 탄이면 한 번). ActorId = 쏜 사람, TargetId = 막은 몸.</summary>
        ShieldBlocked,
        /// <summary>장착하지 못한 아이템을 주워 필살기 게이지로 바뀜.</summary>
        ItemToGauge,
    }

    /// <summary>연출 하나를 낼 사건. 소리·불꽃·글자·흔들림이 모두 이것만 본다(spec §5.2).</summary>
    public readonly struct KnockbackFx
    {
        public readonly KnockbackFxKind Kind;
        public readonly Vector3 Position;
        public readonly string ActorId;
        public readonly string TargetId;
        /// <summary>내가 한 일(내가 쏨·내 탄이 맞힘·내가 주움).</summary>
        public readonly bool Mine;
        /// <summary>내가 당한 일(내가 맞음).</summary>
        public readonly bool AboutMe;
        /// <summary>맞음: 맞은 몸 위험도 72 이상 + 내 탄(시안 "크게 날아간다").</summary>
        public readonly bool Big;
        public readonly int ItemKind;
        public readonly bool LastZone;
        /// <summary>쏨: 폭탄 탄.</summary>
        public readonly bool Bomb;
        public readonly Vector2 Direction;
        /// <summary>쏨·맞음의 탄 발사 틱(없으면 -1). 폭탄 하나가 여럿을 맞혀도 같은 탄이다.</summary>
        public readonly long FireTick;
        /// <summary>게이지 줍기: 게이지가 실제로 오른 양(100에서 멈추면 0). 맞음: 오른 위험도.</summary>
        public readonly int Amount;
        /// <summary>줍기: 주운 아이템 번호(없으면 -1).</summary>
        public readonly int ItemId;

        public KnockbackFx(KnockbackFxKind kind, Vector3 position, string actorId = null, string targetId = null, bool mine = false,
                           bool aboutMe = false, bool big = false, int itemKind = 0, bool lastZone = false, bool bomb = false,
                           Vector2 direction = default, long fireTick = -1, int amount = 0, int itemId = -1)
        {
            ItemId = itemId;
            Amount = amount;
            FireTick = fireTick;
            Kind = kind;
            Position = position;
            ActorId = actorId;
            TargetId = targetId;
            Mine = mine;
            AboutMe = aboutMe;
            Big = big;
            ItemKind = itemKind;
            LastZone = lastZone;
            Bomb = bomb;
            Direction = direction;
        }
    }
}
