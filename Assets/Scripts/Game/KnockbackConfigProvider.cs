namespace LOP
{
    /// <summary>TbKnockbackConfig(id = 맵 id) → 공용 KnockbackConfig. 클·서가 같은 행을 읽어야 바닥과 속도가 같다.</summary>
    public class KnockbackConfigProvider
    {
        private readonly LOP.MasterData.LOPMasterData md;
        private readonly IRoomDataStore roomDataStore;

        public KnockbackConfigProvider(LOP.MasterData.LOPMasterData md, IRoomDataStore roomDataStore)
        {
            this.md = md;
            this.roomDataStore = roomDataStore;
        }

        //  지금 판의 게임 모드 id로 팀 수를 찾는다. 표에 없으면 개인전.
        public KnockbackMatchMode GetMatchMode()
        {
            var rounds = roomDataStore.match?.rounds;
            if (rounds == null || rounds.Length == 0) return KnockbackMatchMode.Solo;
            var round = rounds[MatchSceneResolver.CurrentRoundIndex(rounds.Length)];
            var row = md.Tables.TbKnockbackMode.GetOrDefault(round.gameModeId);
            return row == null ? KnockbackMatchMode.Solo : new KnockbackMatchMode(row.TeamCount);
        }

        //  씬을 고를 때와 같은 출처를 쓴다 - 두 곳이 다른 라운드를 보면 맵과 설정이 어긋난다.
        private int CurrentMapId()
        {
            var rounds = roomDataStore.match?.rounds;
            if (rounds == null || rounds.Length == 0)
            {
                throw new System.InvalidOperationException("매치 라운드가 없어 넉백 맵 설정을 고를 수 없다");
            }
            return rounds[MatchSceneResolver.CurrentRoundIndex(rounds.Length)].mapId;
        }

        /// <summary>이번 맵의 겉모습. 그림 전용 열(theme)이라 서버는 모른다. 모르는 값이면 알리고 기본 그림으로.</summary>
        public KnockbackTheme Theme()
        {
            int mapId = CurrentMapId();
            var r = md.Tables.TbKnockbackConfig.GetOrDefault(mapId);
            if (r == null)
            {
                UnityEngine.Debug.LogError($"TbKnockbackConfig에 맵 {mapId} 행이 없다 — 기본 그림으로 처리한다");
                return KnockbackTheme.Plain();
            }
            return ThemeOrPlain(r.Theme, mapId);
        }

        /// <summary>모르는 테마 번호는 오류를 남기고 기본 그림으로 — 판은 그대로 돌아가게.</summary>
        public static KnockbackTheme ThemeOrPlain(int id, int mapId)
        {
            var theme = KnockbackTheme.For(id);
            if (theme != null) return theme;
            UnityEngine.Debug.LogError($"TbKnockbackConfig theme는 0(기본)·1(용암)·2(오락실)이어야 한다: 맵 {mapId}의 {id} — 기본 그림으로 처리한다");
            return KnockbackTheme.Plain();
        }

        public KnockbackConfig Get()
        {
            //  설정은 맵마다 다르다 - 이번 라운드가 가리키는 맵의 행을 읽는다(씬을 고를 때와 같은 출처).
            int mapId = CurrentMapId();
            var r = md.Tables.TbKnockbackConfig.GetOrDefault(mapId);
            if (r == null)
            {
                throw new System.InvalidOperationException(
                    $"TbKnockbackConfig에 맵 {mapId}의 행이 없다 - 넉백 맵을 추가했으면 설정 행도 같이 넣어야 한다(TableFiles에 tbknockbackconfig가 있나도 확인)");
            }
            // 모르는 값이면 조용히 낭떠러지가 되어 클·서가 갈리지 않도록 소리 내서 알린다.
            int edgeMode = r.EdgeMode;
            if (edgeMode != 0 && edgeMode != 1)
            {
                UnityEngine.Debug.LogError($"TbKnockbackConfig edge_mode는 0(낭떠러지) 또는 1(위험 지대)이어야 한다: {edgeMode} — 낭떠러지로 처리한다");
                edgeMode = 0;
            }
            return new KnockbackConfig(r.MatchDurationSeconds, r.MoveSpeed, r.MoveGain, r.ArenaRadius,
                                       r.TileSize, r.HoleRadius, r.FallDepth, r.SpawnRadius,
                                       r.ShotSpeed, r.ShotRange, r.ShotRadius, r.HitRadius, r.AmmoMax, r.ReloadSeconds, r.FireCooldownSeconds, r.Recoil, r.DamagePerHit, r.KnockbackBase, r.KnockbackScale, r.KnockbackCarry, r.StunBase, r.StunScale, r.StunGain, r.BodyRestitution, r.ZoneFirstRevealSeconds,
                                       ZoneStages(r.ZoneRadiusScale, r.ZoneTimeScale),
                                       new KnockbackPillarLayout(r.PillarCount, r.PillarRingRadius, r.PillarRadius, r.PillarHeight),
                                       edgeMode, r.HazardDamagePerSecond, r.HazardSpeedScale,
                                       r.CrateFirstSeconds, r.CrateIntervalSeconds, r.CrateWarnSeconds, r.CratePickupRadius, r.BlastRadius,
                                       r.CrackEnabled, r.CrackHitsToCollapse, r.CrackCollapseSeconds,
                                       r.ItemsEnabled, r.ZoneRadiusScale, r.CapsuleStartCount, r.CapsuleWaveFirstSeconds, r.CapsuleWaveIntervalSeconds, r.CapsuleWaveLastSeconds, r.CapsuleWaveCount,
                                       r.CapsuleRadius, r.CapsuleEmptyChance, r.ItemWeightSpeed, r.ItemWeightRange, r.ItemWeightAmmo, r.ItemWeightBomb,
                                       r.ItemPickupRadius, r.ItemLifeSeconds, r.SpeedPerLevel, r.RangePerLevel, r.SuperGainHit, r.SuperGainBomb, r.SuperGainHurt,
                                       r.SuperRadius, r.SuperWindupSeconds, r.SuperSpeedScale,
                                       r.ItemWeightSpread, r.ItemWeightShield, r.SpreadAngleDegrees, r.ItemOverflowGauge,
                                       r.CapsuleStartSeconds, r.CapsuleDropWarnSeconds,
                                       r.CapsuleLifeSeconds, r.ItemWeightGlove, r.ItemWeightRapid, r.GloveRadiusPerLevel, r.GloveForcePerLevel, r.RapidSeconds, r.RapidReloadSeconds,
                                       r.DangerLimit, r.SuddenDeathSeconds);
        }

        //  엑셀 줄이 옮겨져도 1단계부터 순서대로 나가도록 id로 정렬한다. 원 밖 피해는 이 모드에 없다(0).
        //  원 단계 표는 모든 맵이 같이 쓴다 - 원판이 큰 맵은 끝 반지름을 배율만큼 키우고, 줄어드는 빠르기는 시간 배율로 맞춘다.
        private System.Collections.Generic.List<MountedArcheryZoneStageConfig> ZoneStages(float radiusScale, float timeScale)
        {
            float time = timeScale > 0f ? timeScale : 1f;
            var stages = new System.Collections.Generic.List<MountedArcheryZoneStageConfig>();
            foreach (var row in System.Linq.Enumerable.OrderBy(md.Tables.TbKnockbackZone.DataList, x => x.Id))
            {
                stages.Add(new MountedArcheryZoneStageConfig(row.RestSeconds * time, row.ShrinkSeconds * time, row.EndRadius * (radiusScale > 0f ? radiusScale : 1f), 0f));
            }
            return stages;
        }
    }
}
