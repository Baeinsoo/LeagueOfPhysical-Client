using System.Collections.Generic;
using GameFramework;
using UnityEngine;
using VContainer.Unity;

namespace LOP
{
    /// <summary>
    /// 새마다 "무엇에 부딪혀 몇 초째 당하는 중인가"를 쥔다. 자세(<see cref="FlappyWingMountView"/>)·표정·글자가 같은 답을 읽는다.
    /// 기절에 <b>들어가는 순간</b> 새 둘레의 콜라이더를 보고 종류를 정한다 — 그림만 다르니 서버에 묻지 않는다.
    /// 처음 본 새가 이미 기절 중이면(늦은 로드·재접속) 지난 충돌을 다시 연기하지 않는다.
    /// </summary>
    public class FlappyCrashReactions : ILateTickable
    {
        //  내 새는 시뮬 위치로 재므로 닿은 것이 바로 곁에 있다.
        internal const float MyTouchGap = 0.15f, MyWallGap = 0.12f;
        //  남의 새는 조금 늦은 화면의 자리라, 벽에도 아직 덜 닿았고 움직이는 장애물은 그새 1 m쯤 떠났을 수 있다.
        internal const float TouchGap = 0.35f, WallGap = 0.6f, LeftGap = 1.3f;

        private sealed class Bird
        {
            public bool Stunned;
            public bool Reacting;
            public FlappyCrashKind Kind;
            public FlappyCrashSide Side;
            public float Elapsed;
        }

        private readonly IFlappyBirdLooks looks;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly FlappyConfig config;
        private readonly Dictionary<string, Bird> birds = new Dictionary<string, Bird>();
        private readonly List<FlappyBirdLook> buffer = new List<FlappyBirdLook>();
        private readonly HashSet<string> seen = new HashSet<string>();
        private readonly List<string> gone = new List<string>();
        private readonly Collider[] touching = new Collider[32];

        public FlappyCrashReactions(IFlappyBirdLooks looks, GameFramework.World.EntityRegistry entityRegistry, FlappyConfig config)
        {
            this.looks = looks;
            this.entityRegistry = entityRegistry;
            this.config = config;
        }

        public void LateTick() => LateTick(Time.deltaTime);

        internal void LateTick(float deltaTime)
        {
            looks.Fill(buffer);
            seen.Clear();
            foreach (var look in buffer)
            {
                seen.Add(look.Id);
                if (birds.TryGetValue(look.Id, out var bird) == false)
                {
                    birds[look.Id] = new Bird { Stunned = look.Stunned };
                    continue;
                }
                bool entered = look.Stunned && bird.Stunned == false;
                bool released = look.Stunned == false && bird.Stunned;
                bird.Stunned = look.Stunned;
                if (entered)
                {
                    bird.Reacting = true;
                    bird.Elapsed = 0f;
                    (bird.Kind, bird.Side) = CrashOf(look);
                    continue;
                }
                if (bird.Reacting == false)
                {
                    continue;
                }
                //  서버 교정 등으로 기절이 먼저 풀리면 남은 동작을 건너뛰고 몸을 턴다.
                bird.Elapsed = released ? Mathf.Max(bird.Elapsed, config.StunTime) : bird.Elapsed + deltaTime;
                bird.Reacting = bird.Elapsed < config.StunTime * (1f + FlappyCrashPose.Tail / FlappyCrashPose.DesignStun);
            }

            gone.Clear();
            foreach (var id in birds.Keys)
            {
                if (seen.Contains(id) == false)
                {
                    gone.Add(id);
                }
            }
            foreach (var id in gone)
            {
                birds.Remove(id);
            }
        }

        /// <summary>당하는 중이면 true. <paramref name="elapsed"/>는 부딪힌 뒤 지난 초(기절이 풀린 뒤 몸 터는 동안도 이어진다).</summary>
        public bool TryGet(string id, out FlappyCrashKind kind, out float elapsed) => TryGet(id, out kind, out _, out elapsed);

        public bool TryGet(string id, out FlappyCrashKind kind, out FlappyCrashSide side, out float elapsed)
        {
            if (birds.TryGetValue(id, out var bird) && bird.Reacting)
            {
                kind = bird.Kind;
                side = bird.Side;
                elapsed = bird.Elapsed;
                return true;
            }
            kind = default;
            side = default;
            elapsed = 0f;
            return false;
        }

        private (FlappyCrashKind, FlappyCrashSide) CrashOf(in FlappyBirdLook look)
        {
            var entity = entityRegistry.Get(look.Id);
            var simulated = entity != null && entity.Has<GameFramework.World.Simulated>() ? entity.Get<GameFramework.World.Transform>() : null;
            var up = Vector3.up * config.BodyRadius;
            if (simulated != null)
            {
                return CrashAt(simulated.Position.ToUnity() + up, MyTouchGap, MyWallGap);
            }
            var (kind, side) = CrashAt(look.Visual.position + up, TouchGap, WallGap);
            //  남의 새를 친 바위는 벌써 몸 옆이나 발밑까지 내려가 있다. 지금 자리로 정하지 않는다 — 바위는 위에서 떨어진다.
            return (kind, kind == FlappyCrashKind.Rock ? FlappyCrashSide.Above : side);
        }

        private (FlappyCrashKind, FlappyCrashSide) CrashAt(Vector3 center, float touchGap, float touchedWallGap)
        {
            float radius = config.BodyRadius;
            int count = Physics.OverlapSphereNonAlloc(center, radius + LeftGap, touching,
                LayerMask.GetMask("Default", FlappyHologram.LayerName), QueryTriggerInteraction.Ignore);
            float wallGap = float.MaxValue, moverGap = float.MaxValue;
            var mover = FlappyCrashKind.Wall;
            FlappyCrashSide wallSide = FlappyCrashSide.Ahead, moverSide = FlappyCrashSide.Ahead;
            for (int i = 0; i < count; i++)
            {
                var collider = touching[i];
                //  오목한 메시는 가장 가까운 점을 못 묻는다 — 상자로 어림한다.
                bool concave = collider is MeshCollider mesh && mesh.convex == false;
                var nearest = concave ? collider.bounds.ClosestPoint(center) : collider.ClosestPoint(center);
                float gap = Vector3.Distance(nearest, center) - radius;
                var kind = KindOf(collider);
                if (kind == FlappyCrashKind.Wall)
                {
                    if (gap < wallGap)
                    {
                        wallGap = gap;
                        wallSide = SideOf(nearest, collider, center);
                    }
                }
                else if (gap < moverGap)
                {
                    moverGap = gap;
                    mover = kind;
                    moverSide = SideOf(nearest, collider, center);
                }
            }
            if (moverGap <= touchGap)
            {
                return (mover, moverSide);
            }
            if (wallGap <= touchedWallGap)
            {
                return (FlappyCrashKind.Wall, wallSide);
            }
            return (mover, moverSide);
        }

        private static FlappyCrashSide SideOf(Vector3 nearest, Collider collider, Vector3 center)
        {
            Vector2 toward = nearest - center;
            if (toward.sqrMagnitude < 1e-6f)
            {
                //  몸 가운데까지 파고들었으면 가장 가까운 점이 몸 가운데 그대로다.
                toward = collider.bounds.center - center;
            }
            if (Mathf.Abs(toward.x) >= Mathf.Abs(toward.y))
            {
                return FlappyCrashSide.Ahead;
            }
            return toward.y > 0f ? FlappyCrashSide.Above : FlappyCrashSide.Below;
        }

        internal static FlappyCrashKind KindOf(Collider collider)
        {
            if (collider.GetComponentInParent<FlappyRockfall>() != null) return FlappyCrashKind.Rock;
            if (collider.GetComponentInParent<FlappyPathMover>() != null) return FlappyCrashKind.Cart;
            if (collider.GetComponentInParent<FlappyPendulum>() != null) return FlappyCrashKind.Cart;
            if (collider.GetComponentInParent<FlappyWindmill>() != null) return FlappyCrashKind.Drill;
            var cycle = collider.GetComponentInParent<FlappyCycleMover>();
            if (cycle != null)
            {
                //  도는 날이 있으면 굴착기, 없으면 오르내리는 승강기·발판.
                return cycle.Wheels != null && cycle.Wheels.Length > 0 ? FlappyCrashKind.Drill : FlappyCrashKind.Lift;
            }
            if (collider.GetComponentInParent<FlappyLift>() != null) return FlappyCrashKind.Lift;
            return collider.GetComponentInParent<FlappyShutter>() != null ? FlappyCrashKind.Lift : FlappyCrashKind.Wall;
        }
    }
}
