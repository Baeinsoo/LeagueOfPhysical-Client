namespace LOP.Tests
{
    /// <summary>
    /// <see cref="SkydiveServerCorrectionHandler"/>를 EditMode에서 진짜로 돌리기 위한 조립 도구.
    /// 핸들러가 필요로 하는 건 "그 틱에 뭘 예측했나"(SkydiveWorld) 하나뿐이다 — 실물 월드를 써야
    /// 저장된 예측이 진짜 시뮬 결과가 된다. 틱 간격은 되감기를 구동하는 쪽이 넘기는 값이라
    /// 테스트가 <see cref="TickInterval"/>을 직접 준다. (선례: FlappyCorrectionFixture)
    /// </summary>
    internal static class SkydiveCorrectionFixture
    {
        public const float TickInterval = 0.02f;

        //  스냅이 말하는 틱(서버가 그 사진을 찍은 틱). 핸들러는 클라의 현재 틱을 받지 않으므로
        //  기준 틱을 잘못 고르는 실수 자체가 구조적으로 불가능하다 — Flappy 쪽 기록과 같은 이유.
        public const long SnapTick = 100;

        public static SkydiveConfig Config()
            => new SkydiveConfig(
                spreadFallSpeed: 60f, diveFallSpeed: 90f, glideFallSpeed: 6f,
                spreadMoveSpeed: 12f, diveMoveSpeed: 9f, glideMoveSpeed: 14f,
                spreadTurnAccel: 22f, diveTurnAccel: 6f, glideTurnAccel: 18f,
                fallApproach: 29f, postureRate: 4f,
                bodyRadius: 0.4f, bodyHeight: 1.8f, groundY: 0f,
                staminaMax: 100f, glideDrain: 20f, groundRecover: 40f,
                groundMoveSpeed: 4f, groundAccel: 100f, jumpPower: 11f, poseClearance: 5f, fallBrake: 150f,
                glideWindLag: 0.2f, spreadWindLag: 2.06f, diveWindLag: 3.1f,
                landingLethalSpeed: 15f,
                restitution: 0.35f, downedSeconds: 1f,
                landingStumbleSpeed: 18f, stumbleSeconds: 0.5f);

        /// <summary>물리 바디가 없는 EditMode 테스트라 아무 일도 하지 않는 빈 구현.</summary>
        private class NoopMotionBridge : GameFramework.World.IMotionBridge
        {
            public void SyncTransforms() { }
            public System.Numerics.Vector3 Depenetrate(GameFramework.World.Entity entity)
                => System.Numerics.Vector3.Zero;
            public void Separate(GameFramework.World.Entity entity) { }
            public void PushMotion(GameFramework.World.Entity entity) { }
        }

        /// <summary>다이버 한 명이 든 월드 + 그 월드를 보는 핸들러.</summary>
        public static SkydiveServerCorrectionHandler Handler(
            out SkydiveWorld world, out GameFramework.World.Entity diver)
            => Handler(out world, out diver, out _);

        /// <summary>다이버 둘(나·남)이 든 월드 + 핸들러. 되감기 문(Reconciler)이 남의 몸을 보는지 잴 때 쓴다.</summary>
        public static SkydiveServerCorrectionHandler Handler(
            out SkydiveWorld world, out GameFramework.World.Entity diver, out GameFramework.World.Entity other)
        {
            var registry = new GameFramework.World.EntityRegistry();
            diver = Diver("diver-1");
            registry.Add(diver);
            other = Diver("diver-2");
            registry.Add(other);
            world = new SkydiveWorld(registry, new GameFramework.World.WorldEventBuffer(),
                new SkydiveMoveSystem(), new StaminaSystem(), new WindDriftSystem(),
                //  이 파일은 보정만 본다 — 결승 판정은 관심사가 아니라 스코프와 같은 축·방향으로만 맞춘다.
                new FinishSystem(new FinishLineBounds(FinishAxis.Y, Config().GroundY),
                                 FinishAxis.Y, increasing: false),
                new WindField(), new DoorField(),
                new BodyCollisionSystem(0.4f, 1.8f, 0.35f, UnityEngine.Vector3.one), Config(),
                new EmptySky(), new NoopMotionBridge(), layerMask: ~0);
            world.GameplayStartTick = 0;   // 출발 게이트는 이 파일의 관심사가 아니다
            return new SkydiveServerCorrectionHandler(world);
        }

        public static EntitySnap Snap(string entityId, long tick, float postureAxis = 0f,
            bool gliding = false, float stamina = 0f, bool staminaExhausted = false,
            SkydiveMotionState motion = SkydiveMotionState.Falling)   // 픽스처 다이버는 공중에서 시작 — 첫 틱 뒤 낙하
            => new EntitySnap
            {
                motionState = (int)motion + 1,   // 와이어는 값+1(0 = 서버가 안 보냄)
                entityId = entityId,
                tick = tick,
                postureAxis = postureAxis,
                gliding = gliding,
                stamina = stamina,
                staminaExhausted = staminaExhausted,
            };

        private static GameFramework.World.Entity Diver(string id)
        {
            var entity = new GameFramework.World.Entity(id);
            entity.Add(new GameFramework.World.Transform());
            entity.Add(new GameFramework.World.Velocity());
            entity.Add(new EntityKind(EntityType.Character));
            entity.Add(new Posture());
            entity.Add(new MotionState());
            entity.Add(new Stamina { Current = 100f });
            entity.Add(new InputBuffer());
            entity.Add(new WindDrift());
            entity.Add(new StormState());
            entity.Add(new GameFramework.World.Simulated());   // 이게 있어야 SaveState가 이 다이버를 담는다
            return entity;
        }

        //  이 파일이 재는 것은 자세·스태미나 보정뿐이라 맵이 필요 없다. 아무것도 없는 하늘로 두면
        //  다이버가 그냥 떨어지고, 지형 때문에 예측이 흔들리는 일이 생기지 않는다.
        private sealed class EmptySky : GameFramework.Physics.ICollisionQuery
        {
            public GameFramework.Physics.CollisionHit CapsuleCast(UnityEngine.Vector3 point1,
                UnityEngine.Vector3 point2, float radius, UnityEngine.Vector3 direction,
                float distance, int layerMask)
                => GameFramework.Physics.CollisionHit.None;

            public GameFramework.Physics.CollisionHit Raycast(UnityEngine.Vector3 origin,
                UnityEngine.Vector3 direction, float distance, int layerMask)
                => GameFramework.Physics.CollisionHit.None;

            public GameFramework.Physics.CollisionHit[] OverlapSphere(UnityEngine.Vector3 center,
                float radius, int layerMask)
                => System.Array.Empty<GameFramework.Physics.CollisionHit>();
        }
    }
}
