using GameFramework;
using GameFramework.Runner;
using LOP.Event.Entity;
using MessagePipe;
using UnityEngine;

namespace LOP
{
    public class GameEntityMessageHandler : MessageHandlerBase
    {
        private readonly IRunner runner;
        private readonly IPlayerContext playerContext;
        private readonly IGameDataStore gameDataStore;
        private readonly EntitySpawner entitySpawner;
        private readonly ActorRegistry actorRegistry;
        private readonly GameFramework.World.EntityRegistry entityRegistry;
        private readonly GameFramework.World.HealthSystem healthSystem;
        private readonly GameFramework.World.ManaSystem manaSystem;
        private readonly GameFramework.World.LevelSystem levelSystem;
        private readonly GameFramework.World.StatsSystem statsSystem;
        private readonly Reconciler reconciler;
        private readonly AbilityDataProvider abilityDataProvider;
        private readonly RemoteInterpolationClock remoteInterpolationClock;
        private readonly GameFramework.Netcode.SnapshotArrivalStats snapshotArrivalStats;

        private readonly ISubscriber<EntitySnapsToC> snapsSubscriber;
        private readonly ISubscriber<EntitySpawnToC> spawnSubscriber;
        private readonly ISubscriber<EntityDespawnToC> despawnSubscriber;
        private readonly ISubscriber<UserEntitySnapToC> userSnapSubscriber;
        private readonly ISubscriber<StatAllocationToC> statAllocationSubscriber;

        private readonly IPublisher<string, EntityHealthChanged> healthChangedPublisher;
        private readonly IPublisher<string, EntityManaChanged> manaChangedPublisher;
        private readonly IPublisher<string, EntityLevelChanged> levelChangedPublisher;
        private readonly IPublisher<string, EntityStatPointsChanged> statPointsChangedPublisher;
        private readonly IPublisher<string, EntityStatChanged> statChangedPublisher;

        // 스냅이 틱당 여러 메시지로 청킹돼 온다 → 도착 기록을 틱당 1회로 dedupe(간격 기반 추정기 왜곡 방지).
        private long lastRecordedArrivalTick = long.MinValue;

        public GameEntityMessageHandler(
            IRunner runner,
            IPlayerContext playerContext,
            IGameDataStore gameDataStore,
            EntitySpawner entitySpawner,
            ActorRegistry actorRegistry,
            GameFramework.World.EntityRegistry entityRegistry,
            GameFramework.World.HealthSystem healthSystem,
            GameFramework.World.ManaSystem manaSystem,
            GameFramework.World.LevelSystem levelSystem,
            GameFramework.World.StatsSystem statsSystem,
            Reconciler reconciler,
            AbilityDataProvider abilityDataProvider,
            RemoteInterpolationClock remoteInterpolationClock,
            GameFramework.Netcode.SnapshotArrivalStats snapshotArrivalStats,
            ISubscriber<EntitySnapsToC> snapsSubscriber,
            ISubscriber<EntitySpawnToC> spawnSubscriber,
            ISubscriber<EntityDespawnToC> despawnSubscriber,
            ISubscriber<UserEntitySnapToC> userSnapSubscriber,
            ISubscriber<StatAllocationToC> statAllocationSubscriber,
            IPublisher<string, EntityHealthChanged> healthChangedPublisher,
            IPublisher<string, EntityManaChanged> manaChangedPublisher,
            IPublisher<string, EntityLevelChanged> levelChangedPublisher,
            IPublisher<string, EntityStatPointsChanged> statPointsChangedPublisher,
            IPublisher<string, EntityStatChanged> statChangedPublisher)
        {
            this.runner = runner;
            this.playerContext = playerContext;
            this.gameDataStore = gameDataStore;
            this.entitySpawner = entitySpawner;
            this.actorRegistry = actorRegistry;
            this.entityRegistry = entityRegistry;
            this.healthSystem = healthSystem;
            this.manaSystem = manaSystem;
            this.levelSystem = levelSystem;
            this.statsSystem = statsSystem;
            this.reconciler = reconciler;
            this.abilityDataProvider = abilityDataProvider;
            this.remoteInterpolationClock = remoteInterpolationClock;
            this.snapshotArrivalStats = snapshotArrivalStats;
            this.snapsSubscriber = snapsSubscriber;
            this.spawnSubscriber = spawnSubscriber;
            this.despawnSubscriber = despawnSubscriber;
            this.userSnapSubscriber = userSnapSubscriber;
            this.statAllocationSubscriber = statAllocationSubscriber;
            this.healthChangedPublisher = healthChangedPublisher;
            this.manaChangedPublisher = manaChangedPublisher;
            this.levelChangedPublisher = levelChangedPublisher;
            this.statPointsChangedPublisher = statPointsChangedPublisher;
            this.statChangedPublisher = statChangedPublisher;
        }

        protected override void Subscribe()
        {
            Track(snapsSubscriber.Subscribe(OnEntitySnapsToC));
            Track(spawnSubscriber.Subscribe(OnEntitySpawnToC));
            Track(despawnSubscriber.Subscribe(OnEntityDespawnToC));
            Track(userSnapSubscriber.Subscribe(OnUserEntitySnapToC));
            Track(statAllocationSubscriber.Subscribe(OnStatAllocationToC));
        }

        private void OnEntitySnapsToC(EntitySnapsToC entitySnapsToC)
        {
            // 실행 중일 때만 처리 — 종료(Deinitialize로 tickUpdater null) 후 늦게 온 스냅도 무시.
            if (runner.tickUpdater == null || runner.gameState < RunnerState.Playing)
            {
                return;
            }

            if (entitySnapsToC.Tick > lastRecordedArrivalTick)
            {
                remoteInterpolationClock.RecordArrival(entitySnapsToC.Tick, UnityEngine.Time.timeAsDouble);
                snapshotArrivalStats.Record(entitySnapsToC.Tick, UnityEngine.Time.timeAsDouble);
                lastRecordedArrivalTick = entitySnapsToC.Tick;
            }

            foreach (var serverEntitySnap in entitySnapsToC.EntitySnaps)
            {
                if (actorRegistry.TryGet(serverEntitySnap.EntityId, out var actor) == false)
                {
                    Debug.LogWarning($"Entity {serverEntitySnap.EntityId} not found");
                    continue;
                }

                EntitySnap entitySnap = MapperConfig.mapper.Map<EntitySnap>(serverEntitySnap);
                entitySnap.tick = entitySnapsToC.Tick;
                entitySnap.timestamp = entitySnapsToC.Tick * gameDataStore.gameInfo.Interval;

                entitySnap.contributions.Clear();
                foreach (var pc in serverEntitySnap.MotionContributions)
                {
                    entitySnap.contributions.Add(new MotionContribution(
                        new System.Numerics.Vector3(pc.Horizontal.X, pc.Horizontal.Y, pc.Horizontal.Z),
                        (MotionContributionMode)pc.Mode, pc.Priority, pc.StartTick, pc.EndTick, pc.DecayPerTick));
                }

                entitySnap.statusEffects.Clear();
                foreach (var pe in serverEntitySnap.StatusEffects)
                {
                    entitySnap.statusEffects.Add(new ActiveEffect(
                        pe.EffectId, pe.ExpireTick, pe.StackCount,
                        sourceEntityId: null, sourceId: StatusEffectSystem.SourceIdFor(pe.EffectId)));
                }

                GameFramework.World.Entity targetEntity = entityRegistry.Get(serverEntitySnap.EntityId);

                ApplyServerOnlyValues(targetEntity, entitySnap);

                // 모드는 엔티티가 생길 때 한 번 정해졌다(EntityBinder) — 그때 붙인 팔로워 컴포넌트가 곧
                // 그 판정 결과다. 여기서 정책에 다시 물으면 그 사이 정책의 답이 바뀐 경우(예: 로컬 id가
                // 늦게 도착) 붙어 있는 팔로워와 어긋난다. 외삽·보간 둘 다 스냅을 받아야 한다(둘 다
                // 서버 권위 상태를 그대로 반영) — 예측만 롤백·재생을 위해 Reconciler로 간다.
                if (actor.TryGetComponent(out ExtrapolatedEntityInterpolator extrapolated))
                {
                    ApplyRemoteSnapState(targetEntity, serverEntitySnap, entitySnap);
                    extrapolated.AddServerEntitySnap(entitySnap);
                }
                else if (actor.TryGetComponent(out SnapshotEntityInterpolator interpolated))
                {
                    ApplyRemoteSnapState(targetEntity, serverEntitySnap, entitySnap);
                    interpolated.AddServerEntitySnap(entitySnap);
                }
                else
                {
                    reconciler.AddServerSnap(entitySnap);
                }
            }
        }

        /// <summary>
        /// 서버만 아는 표시·기록값 — 내 몸이든 남의 몸이든 같아서 예측·보간 갈래로 나뉘기 전에 <b>모든 스냅</b>에서 적는다.
        /// 되돌리기 대상도 아니다(화살통은 시뮬이 쓰지만, 되돌려져도 다음 스냅이 다시 비운다). 내 몸은 보정이 없는 스냅(예측이 맞은 틱)도 여기는 지난다.
        /// </summary>
        public static void ApplyServerOnlyValues(GameFramework.World.Entity targetEntity, EntitySnap entitySnap)
        {
            //  등수는 서버가 정한 값 하나뿐이다.
            var finishPlacement = targetEntity?.Get<FinishPlacement>();
            if (finishPlacement != null)
            {
                finishPlacement.Value = entitySnap.finishPlacement;
            }

            var serverSave = targetEntity?.Get<SkydiveServerSave>();
            //  스냅은 신뢰 없는 전송이라 순서가 뒤바뀔 수 있다 — 더 옛 틱은 무시한다(같은 틱은 적용).
            if (serverSave != null && entitySnap.tick >= serverSave.LastTick)
            {
                //  와이어는 발판 번호 + 1, 0 = 없음.
                serverSave.PadId = entitySnap.savePadId > 0 ? entitySnap.savePadId - 1 : SkydiveSave.None;
                serverSave.Received = true;
                serverSave.LastTick = entitySnap.tick;
            }

            var archeryScore = targetEntity?.Get<ArcheryScore>();
            if (archeryScore != null)
            {
                //  score는 이미 깎인 합계라, 깎인 만큼 다시 더해야 Gained가 된다(Value = Gained - Lost).
                archeryScore.Gained = entitySnap.score + entitySnap.archeryLost;
                archeryScore.Lost = entitySnap.archeryLost;
            }

            //  경기 도중 돌아오면 화살통을 새로 채우므로, 서버가 다 썼다는 라운드면 비운다. 지난 라운드 소식은 버린다.
            var quiver = targetEntity?.Get<ArcheryQuiver>();
            int spentRound = entitySnap.archerySpentRound - 1;
            if (quiver != null && spentRound >= 0 && spentRound >= quiver.RefilledWave)
            {
                quiver.RefilledWave = spentRound;
                quiver.Remaining = 0;
            }
            //  남의 화살통은 여기서 세지 않으므로 서버 것을 그대로 옮긴다.
            else if (quiver != null && entitySnap.archeryArrowsRound > 0 && targetEntity.Has<GameFramework.World.Simulated>() == false)
            {
                quiver.RefilledWave = entitySnap.archeryArrowsRound - 1;
                quiver.Remaining = entitySnap.archeryArrowsLeft;
            }
            //  같은 라운드인데 서버에 덜 남았으면 나가기 전에 쏜 몫이다. 방금 쏜 화살은 서버가 아직 몰라 더 많이 오므로 적은 쪽을 쓴다.
            //  늦은 입력을 받아 주는 때까지 지났는데도 서버에 더 남았으면 못 받은 화살이다 — 돌려받는다.
            else if (quiver != null && entitySnap.archeryArrowsRound == quiver.RefilledWave + 1)
            {
                bool settled = entitySnap.tick > quiver.LastShotTick + ArcheryAimSystem.LateInputTicks;
                quiver.Remaining = settled ? entitySnap.archeryArrowsLeft : Mathf.Min(quiver.Remaining, entitySnap.archeryArrowsLeft);
            }

            //  카드 러시 "연속 무사 통과 최고" 기록은 서버가 확정한 연속만 센다(예측 최고는 서버가 버린 탭으로 부풀 수 있다).
            CardRushServerStreak.Observe(targetEntity, entitySnap.cardCleanStreak);
        }

        // 외삽·보간 둘 다 "서버 권위 상태를 그대로 반영"은 동일하다(굴리지 않으니 예측이 틀릴 일도 없다) —
        // 위치/회전만 각자 다른 방식으로 잇는다. HP·접지·어빌리티·상태이상은 이 공통 부분.
        private void ApplyRemoteSnapState(
            GameFramework.World.Entity targetEntity, global::EntitySnap serverEntitySnap, EntitySnap entitySnap)
        {
            GameFramework.World.Health health = targetEntity?.Get<GameFramework.World.Health>();
            if (health != null)
            {
                int prevCurrent = health.Current;
                int prevMax = health.Max;
                healthSystem.ApplyAuthoritativeState(health, serverEntitySnap.MaxHP, serverEntitySnap.CurrentHP);
                if (health.Current != prevCurrent || health.Max != prevMax)
                {
                    healthChangedPublisher.Publish(serverEntitySnap.EntityId, new EntityHealthChanged(health.Current, health.Max));
                }
            }

            GameFramework.World.GroundState groundState = targetEntity?.Get<GameFramework.World.GroundState>();
            if (groundState != null)
            {
                groundState.IsGrounded = serverEntitySnap.Grounded;
            }

            KnockbackServerCorrectionHandler.ApplyRemote(targetEntity, entitySnap);

            //  남의 카드 러시 상태도 스냅에서 온다 — 남의 몸은 굴리지 않으니 이게 화면(카드·몸개그)이 읽는 값이다.
            var cardRunner = targetEntity?.Get<CardRushRunner>();
            if (cardRunner != null)
            {
                CardRushServerCorrectionHandler.ApplyCardState(ref cardRunner.State, entitySnap);
            }

            Abilities remoteAbilities = targetEntity?.Get<Abilities>();
            if (remoteAbilities != null)
            {
                if (serverEntitySnap.ActiveAbilityId == 0)
                {
                    remoteAbilities.Activation = null;
                }
                else if (abilityDataProvider.TryGet(serverEntitySnap.ActiveAbilityId, out AbilityData abilityData))
                {
                    // 종료 틱 하나에서 경계를 역산 — 클·서가 같은 마스터데이터를 보므로 값이 일치한다.
                    long recoveryEnd = serverEntitySnap.AbilityEndTick;
                    long activeEnd = recoveryEnd - abilityData.RecoveryTicks;
                    long startupEnd = activeEnd - abilityData.ActiveTicks;
                    remoteAbilities.Activation = AbilityActivation.ForPresentation(
                        serverEntitySnap.ActiveAbilityId, startupEnd, activeEnd, recoveryEnd);
                }
            }

            StatusEffects remoteEffects = targetEntity?.Get<StatusEffects>();
            if (remoteEffects != null)
            {
                // 스냅샷이 전량 권위 — 통째로 교체한다(HP와 같은 규칙).
                remoteEffects.Effects.Clear();
                remoteEffects.Effects.AddRange(entitySnap.statusEffects);
            }

            FlappyDash remoteDash = targetEntity?.Get<FlappyDash>();
            if (remoteDash != null)
            {
                // 화면 전용 값(FlappyDashFx가 모든 새의 꼬리를 이걸로 그린다) — 이 새는 안 굴리니 시뮬 상태가 아니다.
                FlappyServerCorrectionHandler.ApplyRemoteDash(remoteDash, entitySnap, (float)runner.tickUpdater.interval);
            }
        }

        private void OnEntitySpawnToC(EntitySpawnToC entitySpawnToC)
        {
            switch (entitySpawnToC.EntityCreationData.CreationDataCase)
            {
                case EntityCreationData.CreationDataOneofCase.CharacterCreationData:
                    string entityId = entitySpawnToC.EntityCreationData.CharacterCreationData.BaseEntityCreationData.EntityId;

                    if (entityRegistry.Contains(entityId))
                    {
                        Debug.LogWarning($"Entity {entityId} already exists");
                        return;
                    }

                    entitySpawner.Spawn(new CharacterCreationData
                    {
                        entityId = entityId,
                        position = MapperConfig.mapper.Map<Vector3>(entitySpawnToC.EntityCreationData.CharacterCreationData.BaseEntityCreationData.Position),
                        rotation = MapperConfig.mapper.Map<Vector3>(entitySpawnToC.EntityCreationData.CharacterCreationData.BaseEntityCreationData.Rotation),
                        velocity = MapperConfig.mapper.Map<Vector3>(entitySpawnToC.EntityCreationData.CharacterCreationData.BaseEntityCreationData.Velocity),
                        characterCode = entitySpawnToC.EntityCreationData.CharacterCreationData.CharacterCode,
                        visualId = entitySpawnToC.EntityCreationData.CharacterCreationData.VisualId,

                        maxHP = entitySpawnToC.EntityCreationData.CharacterCreationData.MaxHP,
                        currentHP = entitySpawnToC.EntityCreationData.CharacterCreationData.CurrentHP,
                        maxMP = entitySpawnToC.EntityCreationData.CharacterCreationData.MaxMP,
                        currentMP = entitySpawnToC.EntityCreationData.CharacterCreationData.CurrentMP,
                        level = entitySpawnToC.EntityCreationData.CharacterCreationData.Level,
                        currentExp = entitySpawnToC.EntityCreationData.CharacterCreationData.CurrentExp,
                        strength = entitySpawnToC.EntityCreationData.CharacterCreationData.Strength,
                        dexterity = entitySpawnToC.EntityCreationData.CharacterCreationData.Dexterity,
                        intelligence = entitySpawnToC.EntityCreationData.CharacterCreationData.Intelligence,
                        vitality = entitySpawnToC.EntityCreationData.CharacterCreationData.Vitality,
                        look = PlayerLookFromProto.Convert(entitySpawnToC.EntityCreationData.CharacterCreationData),
                    });
                    break;

                case EntityCreationData.CreationDataOneofCase.ItemCreationData:
                    string itemEntityId = entitySpawnToC.EntityCreationData.ItemCreationData.BaseEntityCreationData.EntityId;

                    if (entityRegistry.Contains(itemEntityId))
                    {
                        Debug.LogWarning($"Entity {itemEntityId} already exists");
                        return;
                    }

                    entitySpawner.Spawn(new ItemCreationData
                    {
                        entityId = itemEntityId,
                        position = MapperConfig.mapper.Map<Vector3>(entitySpawnToC.EntityCreationData.ItemCreationData.BaseEntityCreationData.Position),
                        rotation = MapperConfig.mapper.Map<Vector3>(entitySpawnToC.EntityCreationData.ItemCreationData.BaseEntityCreationData.Rotation),
                        velocity = MapperConfig.mapper.Map<Vector3>(entitySpawnToC.EntityCreationData.ItemCreationData.BaseEntityCreationData.Velocity),
                        itemCode = entitySpawnToC.EntityCreationData.ItemCreationData.ItemCode,
                        visualId = entitySpawnToC.EntityCreationData.ItemCreationData.VisualId,
                    });
                    break;

                case EntityCreationData.CreationDataOneofCase.CoinCreationData:
                    string coinEntityId = entitySpawnToC.EntityCreationData.CoinCreationData.BaseEntityCreationData.EntityId;

                    if (entityRegistry.Contains(coinEntityId))
                    {
                        Debug.LogWarning($"Entity {coinEntityId} already exists");
                        return;
                    }

                    entitySpawner.Spawn(new CoinCreationData
                    {
                        entityId = coinEntityId,
                        position = MapperConfig.mapper.Map<Vector3>(entitySpawnToC.EntityCreationData.CoinCreationData.BaseEntityCreationData.Position),
                        rotation = MapperConfig.mapper.Map<Vector3>(entitySpawnToC.EntityCreationData.CoinCreationData.BaseEntityCreationData.Rotation),
                        velocity = MapperConfig.mapper.Map<Vector3>(entitySpawnToC.EntityCreationData.CoinCreationData.BaseEntityCreationData.Velocity),
                        visualId = entitySpawnToC.EntityCreationData.CoinCreationData.VisualId,
                    });
                    break;
            }
        }

        private void OnEntityDespawnToC(EntityDespawnToC entityDespawnToC)
        {
            if (entityRegistry.Contains(entityDespawnToC.EntityId))
            {
                entitySpawner.Despawn(entityDespawnToC.EntityId);
            }
            else
            {
                Debug.LogWarning($"Entity {entityDespawnToC.EntityId} not found for despawn");
            }
        }

        private void OnUserEntitySnapToC(UserEntitySnapToC userEntitySnapToC)
        {
            if (playerContext.entityId == null)
            {
                return;
            }

            GameFramework.World.Entity worldEntity = entityRegistry.Get(playerContext.entityId);

            //  스냅이 매 틱 오는 자리라 "없다"를 그냥 찍으면 콘솔이 그 경고로만 채워진다.
            //  마스터데이터로 스탯을 받는 몸만 이 값들을 갖는다 — Flappy의 새는 체력·마나 개념이
            //  없어서 없는 게 정상이고, 그건 알릴 일이 아니다.
            bool expectsStats = worldEntity?.Has<MasterDataRef>() ?? false;

            GameFramework.World.Health health = worldEntity?.Get<GameFramework.World.Health>();
            if (health != null)
            {
                int prevCurrent = health.Current;
                int prevMax = health.Max;
                healthSystem.ApplyAuthoritativeState(health, userEntitySnapToC.MaxHP, userEntitySnapToC.CurrentHP);
                if (health.Current != prevCurrent || health.Max != prevMax)
                {
                    healthChangedPublisher.Publish(playerContext.entityId, new EntityHealthChanged(health.Current, health.Max));
                }
            }
            else if (expectsStats)
            {
                Debug.LogWarning($"[World] UserEntitySnap: Health not found for entity {playerContext.entityId}");
            }
            GameFramework.World.Mana mana = worldEntity?.Get<GameFramework.World.Mana>();
            if (mana != null)
            {
                int prevCurrent = mana.Current;
                int prevMax = mana.Max;
                manaSystem.ApplyAuthoritativeState(mana, userEntitySnapToC.MaxMP, userEntitySnapToC.CurrentMP);
                if (mana.Current != prevCurrent || mana.Max != prevMax)
                {
                    manaChangedPublisher.Publish(playerContext.entityId, new EntityManaChanged(mana.Current, mana.Max));
                }
            }
            else if (expectsStats)
            {
                Debug.LogWarning($"[World] UserEntitySnap: Mana not found for entity {playerContext.entityId}");
            }
            GameFramework.World.Level level = worldEntity?.Get<GameFramework.World.Level>();
            if (level != null)
            {
                int prevValue = level.Value;
                long prevExp = level.Exp;
                levelSystem.ApplyAuthoritativeState(level, userEntitySnapToC.Level, userEntitySnapToC.CurrentExp);
                if (level.Value != prevValue || level.Exp != prevExp)
                {
                    levelChangedPublisher.Publish(playerContext.entityId, new EntityLevelChanged(level.Value, level.Exp, level.ExpToNext));
                }
            }
            else if (expectsStats)
            {
                Debug.LogWarning($"[World] UserEntitySnap: Level not found for entity {playerContext.entityId}");
            }
            GameFramework.World.Stats stats = worldEntity?.Get<GameFramework.World.Stats>();
            if (stats != null)
            {
                int prevUnspent = stats.UnspentPoints;
                statsSystem.SetUnspent(stats, userEntitySnapToC.StatPoints);
                if (stats.UnspentPoints != prevUnspent)
                {
                    statPointsChangedPublisher.Publish(playerContext.entityId, new EntityStatPointsChanged(stats.UnspentPoints));
                }
            }
            else if (expectsStats)
            {
                Debug.LogWarning($"[World] UserEntitySnap: Stats not found for entity {playerContext.entityId}");
            }
        }

        private void OnStatAllocationToC(StatAllocationToC statAllocationToC)
        {
            if (playerContext.entityId == null)
            {
                return;
            }

            GameFramework.World.Stats stats = entityRegistry.Get(playerContext.entityId)?.Get<GameFramework.World.Stats>();
            if (stats == null)
            {
                Debug.LogWarning($"[World] StatAllocation: Stats not found for entity {playerContext.entityId}");
                return;
            }

            int statType;
            // wire stat 문자열은 소문자 필드명("strength" 등) — 서버 Slice 3 계약과 일치.
            switch (statAllocationToC.Stat)
            {
                case "strength": statType = (int)GameFramework.World.EntityStatType.Strength; break;
                case "dexterity": statType = (int)GameFramework.World.EntityStatType.Dexterity; break;
                case "intelligence": statType = (int)GameFramework.World.EntityStatType.Intelligence; break;
                case "vitality": statType = (int)GameFramework.World.EntityStatType.Vitality; break;
                default: return;
            }

            statsSystem.SetBase(stats, statType, statAllocationToC.StatValue);
            int effectiveValue = Mathf.RoundToInt(statsSystem.GetValue(stats, statType));
            statChangedPublisher.Publish(playerContext.entityId, new EntityStatChanged(statType, effectiveValue));
        }
    }
}
