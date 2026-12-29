using GameFramework;
using MessagePipe;

namespace LOP
{
    /// <summary>KnockbackStateToC → KnockbackClientState. 원 단계는 바닥(월드)에도 넣어 칸이 같은 틱에 무너지게 한다.</summary>
    public class KnockbackStateHandler : MessageHandlerBase
    {
        private readonly KnockbackClientState state;
        private readonly KnockbackWorld world;
        private readonly ISubscriber<KnockbackStateToC> subscriber;

        public KnockbackStateHandler(KnockbackClientState state, KnockbackWorld world, ISubscriber<KnockbackStateToC> subscriber)
        {
            this.state = state;
            this.world = world;
            this.subscriber = subscriber;
        }

        protected override void Subscribe() => Track(subscriber.Subscribe(message =>
        {
            if (state.Apply(message))
            {
                world.Floor.SetZoneStages(state.ZoneStages);
                ApplyCracks(world.Floor, state.Cracks);
                ApplyCapsules(world.Capsules, message.Capsules);
            }
        }));

        /// <summary>서버가 알린 캡슐 전체 목록으로 바꾼다. 깨진 틱 -1은 "안 깨짐", 사라지는 틱 0은 "안 사라짐"이다.</summary>
        public static void ApplyCapsules(KnockbackCapsules capsules, System.Collections.Generic.IEnumerable<KnockbackCapsuleWire> wires)
        {
            capsules.Replace(Convert(wires));
        }

        private static System.Collections.Generic.IEnumerable<KnockbackCapsules.Capsule> Convert(
            System.Collections.Generic.IEnumerable<KnockbackCapsuleWire> wires)
        {
            foreach (var w in wires)
            {
                yield return new KnockbackCapsules.Capsule(w.Id, new UnityEngine.Vector2(w.X, w.Z), w.SpawnTick,
                                                           w.BrokenTick < 0 ? KnockbackCapsules.Unbroken : w.BrokenTick,
                                                           w.ExpireTick > 0 ? w.ExpireTick : KnockbackCapsules.Unbroken);
            }
        }

        /// <summary>
        /// 서버가 정한 무너지는 틱을 바닥에 넣는다. 상태는 전체 목록이라 먼저 비운다 —
        /// 안 비우면 서버가 지운 칸이 남는다. 예고(1초)가 왕복보다 길어 내 예측도 같은 틱에 떨어진다.
        /// </summary>
        public static void ApplyCracks(KnockbackFloor floor, System.Collections.Generic.IReadOnlyList<KnockbackCrackInfo> cracks)
        {
            floor.ClearCollapses();
            for (int i = 0; i < cracks.Count; i++)
            {
                var c = cracks[i];
                if (c.CollapseTick < 0 || c.Tile < 0 || c.Tile >= floor.Tiles.Count) continue;
                floor.SetCollapseTick(c.Tile, c.CollapseTick);
            }
        }
    }
}
